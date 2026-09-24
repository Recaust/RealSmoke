using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using RealSmoke.Config;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public struct SphereParticleSpawn
{
    public Vec3d Position;
    public Vec3f Velocity;
    public Vec3f RollReferenceAxis;
    public float RollMultiplier;
    public float Radius;
    public float GrowthRate;
    public float PeakOpacity;
    public float Buoyancy;
    public float Bounciness;
    public float LifeLength;
    public byte ColorRed;
    public byte ColorGreen;
    public byte ColorBlue;
    public byte ColorAlpha;
    public int VertexFlags;
}

public class SphereParticleSystem : Vintagestory.API.Common.ModSystem, IRenderer
{
    public const string ShaderName = "particlessphere";
    public const string AssetDomain = "realsmoke";

    private const int PuffSubdivisions = 0;
    private const int UpdateBufferCount = 5;
    private const int SimulationSleepMilliseconds = 10;
    private const float SimulationTickTime = 1f / 64f;
    private const float SimulationStepSeconds = 0.01f;
    private const float MaximumCatchUpSeconds = 1f;
    private const float SoftDepthRangeBlocks = 0.6f;
    private const int DepthTextureUnit = 0;
    private const int LiquidDepthTextureUnit = 1;
    private const float MillisecondsPerSecond = 1000f;
    private const int MaximumQueuedSpawns = 2048;

    private const int InspectionRingSize = 24;
    private const float InspectionRingRadius = 3f;
    private const float InspectionRingHeight = 1.5f;
    private const float InspectionSphereRadius = 0.4f;
    private const float InspectionRollMultiplier = 1.5f;
    private const float InspectionLifeSeconds = 60f;

    private ICoreClientAPI capi;
    private IShaderProgram sphereShader;
    private ParticlePhysics particlePhysics;
    private MeshRef sphereModel;

    private MeshData[] updateBuffers;
    private float[] drawnInstanceFloats;
    private Vec3d[] bufferCameraPositions;
    private float[] bufferTickTimes;
    private float[][] bufferVelocities;
    private int writePosition = 1;
    private int readPosition;
    private readonly object advanceCountLock = new object();
    private int advanceCount;

    private readonly ConcurrentQueue<SphereParticleSpawn> pendingSpawns = new ConcurrentQueue<SphereParticleSpawn>();
    private readonly Stack<SphereParticle> recycledParticles = new Stack<SphereParticle>();
    private readonly BlockPos spawnPathBlockPosition = new BlockPos(0);
    private SphereParticle firstAlive;
    private SphereParticle lastAlive;
    private int quantityAlive;
    private int quantityDrawn;
    private int livePoolLimit;

    private long spawnOrdinal;
    private long droppedSpawnCount;
    private long distanceCulledParcelCount;
    private Thread simulationThread;
    private bool isShuttingDown;
    private float accumulatedFrameTime;

    public double RenderOrder => 1.0;
    public int RenderRange => RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer;
    public int QuantityAlive => quantityAlive;
    public int LivePoolLimit => livePoolLimit;
    public long DroppedSpawnCount => Interlocked.Read(ref droppedSpawnCount);
    public long DistanceCulledParcelCount => Interlocked.Read(ref distanceCulledParcelCount);

    public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        capi = api;

        particlePhysics = new ParticlePhysics(api.World.GetLockFreeBlockAccessor());
        particlePhysics.PhysicsTickTime = SimulationTickTime;

        ApplyParticleLevel();
        api.Settings.AddWatcher<int>(SphereParticleBudget.ParticleLevelSetting, _ => ApplyParticleLevel());

        BuildMeshes();

        api.Event.ReloadShader += LoadShader;
        LoadShader();

        api.Event.RegisterRenderer(this, EnumRenderStage.OIT, "realsmoke-spheres");
        api.Event.LeaveWorld += () => isShuttingDown = true;

        simulationThread = TyronThreadPool.CreateDedicatedThread(RunSimulation, "realsmoke-spheresim");
        simulationThread.Start();

        RegisterInspectionCommand(api);
    }

    public bool Spawn(SphereParticleSpawn request)
    {
        if (pendingSpawns.Count >= MaximumQueuedSpawns)
        {
            Interlocked.Increment(ref droppedSpawnCount);
            return false;
        }
        pendingSpawns.Enqueue(request);
        return true;
    }

    public bool TryPlaceSpawn(ref SphereParticleSpawn request, Vec3d parcelPosition, Random random)
    {
        float radius = request.Radius;
        if (!SphereSmokeParticles.TryFindSpawnPosition(parcelPosition, request.Position, random,
                candidate => IsSpawnPathClear(parcelPosition, candidate, radius), out Vec3d spawnPosition))
        {
            return false;
        }

        request.Position = spawnPosition;
        return true;
    }

    private bool IsSpawnPathClear(Vec3d parcelPosition, Vec3d candidate, float radius)
    {
        IBlockAccessor blockAccessor = particlePhysics.BlockAccess;
        BlockPos blockPosition = spawnPathBlockPosition;
        int minX = (int)Math.Floor(Math.Min(parcelPosition.X, candidate.X - radius));
        int minY = (int)Math.Floor(Math.Min(parcelPosition.Y, candidate.Y - radius));
        int minZ = (int)Math.Floor(Math.Min(parcelPosition.Z, candidate.Z - radius));
        int maxX = (int)Math.Floor(Math.Max(parcelPosition.X, candidate.X + radius));
        int maxY = (int)Math.Floor(Math.Max(parcelPosition.Y, candidate.Y + radius));
        int maxZ = (int)Math.Floor(Math.Max(parcelPosition.Z, candidate.Z + radius));

        for (int x = minX; x <= maxX; x++)
        for (int y = minY; y <= maxY; y++)
        for (int z = minZ; z <= maxZ; z++)
        {
            blockPosition.Set(x, y, z);
            Block block = blockAccessor.GetBlock(blockPosition, BlockLayersAccess.MostSolid);
            Cuboidf[] collisionBoxes = block?.GetParticleCollisionBoxes(blockAccessor, blockPosition);
            if (collisionBoxes == null) continue;

            foreach (Cuboidf collisionBox in collisionBoxes)
            {
                if (collisionBox == null) continue;
                if (SphereParticleOcclusion.BlocksSpawnPath(collisionBox, x, y, z, parcelPosition, candidate, radius))
                    return false;
            }
        }

        return true;
    }

    public void RecordDistanceCulls(int parcelCount)
    {
        if (parcelCount > 0) Interlocked.Add(ref distanceCulledParcelCount, parcelCount);
    }

    public bool LoadShader()
    {
        IShaderProgram program = capi.Shader.NewShaderProgram();
        program.AssetDomain = AssetDomain;
        program.VertexShader = capi.Shader.NewShader(EnumShaderType.VertexShader);
        program.FragmentShader = capi.Shader.NewShader(EnumShaderType.FragmentShader);

        capi.Shader.RegisterFileShaderProgram(ShaderName, program);

        // Using a program that never linked makes every frame raise a GL error far from the cause,
        // which buries the compile error the log already carries. Drawing no smoke at all points
        // straight at it instead.
        bool compiled = program.Compile();
        sphereShader = compiled ? program : null;
        return compiled;
    }

    public void OnRenderFrame(float dt, EnumRenderStage stage)
    {
        Vec3d cameraPos = capi.World.Player?.Entity?.CameraPos;
        if (sphereShader == null || sphereModel == null || cameraPos == null) return;

        HandOffLatestSimulation(dt, cameraPos);
        if (quantityDrawn == 0) return;

        FrameBufferRef primary = capi.Render.FrameBuffers[(int)EnumFrameBuffer.Primary];

        // The OIT stage gives each of its six draw buffers its own blend function: the two
        // revealage buffers multiply, the three accumulation bins add. Any call that sets a
        // blend mode sets it for all of them at once, which collapses the whole stack back to
        // one alpha-blended layer, so the blend state here is the engine's to own, not ours.
        // The transparent pass leaves depth state to whoever draws in it: the engine only restores
        // it after the whole OIT stage has run. Testing has to be on or a puff draws straight
        // through the wall behind it, and writing has to be off or the puff writes its own depth
        // into the very texture the soft edge samples, reads it back as the scene behind itself,
        // and fades itself to nothing.
        capi.Render.GLEnableDepthTest();
        capi.Render.GLDepthMask(false);
        capi.Render.GlEnableCullFace();
        capi.Render.GlPushMatrix();
        capi.Render.GlLoadMatrix(capi.Render.CameraMatrixOrigin);

        sphereShader.Use();

        sphereShader.Uniform("rgbaFogIn", capi.Ambient.BlendedFogColor);
        sphereShader.Uniform("rgbaAmbientIn", capi.Ambient.BlendedAmbientColor);
        sphereShader.Uniform("fogMinIn", capi.Ambient.BlendedFogMin);
        sphereShader.Uniform("fogDensityIn", capi.Ambient.BlendedFogDensity);
        sphereShader.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
        sphereShader.UniformMatrix("modelViewMatrix", capi.Render.CurrentModelviewMatrix);
        sphereShader.Uniform("frameSize", new Vec2f(primary.Width, primary.Height));
        sphereShader.Uniform("softDepthRange", SoftDepthRangeBlocks);
        sphereShader.Uniform("noiseTime", (float)(capi.ElapsedMilliseconds / MillisecondsPerSecond));
        // Instance positions are measured from the camera, which sits at no particular place inside
        // its block, so the shader cannot find a block boundary by rounding one. Every instance
        // shares the same origin, so the fraction it lost travels as a uniform rather than per puff.
        sphereShader.Uniform("renderOriginInBlock", new Vec3f(
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.X),
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.Y),
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.Z)));
        BindImmersionBudget();
        BindSceneDepth(primary);

        capi.Render.RenderMeshInstanced(sphereModel, quantityDrawn);

        sphereShader.Stop();
        capi.Render.GlPopMatrix();
        capi.Render.GLDepthMask(true);
        capi.Render.GlDisableCullFace();
    }

    // Every puff the camera is inside covers the whole screen in particlessphere.fsh, so a frame
    // spent in a plume is only affordable if a few of them stand in for the rest.
    private void BindImmersionBudget()
    {
        SphereParticleImmersion.Crowd crowd = SphereParticleImmersion.Measure(
            drawnInstanceFloats,
            quantityDrawn,
            SphereParticleImmersion.CameraPosition(capi.Render.CurrentModelviewMatrix));

        sphereShader.Uniform("immersionCutoffRatio", crowd.CutoffRatio);
        sphereShader.Uniform("immersionCrowding", crowd.Crowding);
    }

    // fogandlight.fsh only defaults zNear and zFar, and the player can retune the far plane at
    // runtime, so the fade would be measured in the wrong units unless the real planes are sent.
    // The underwater uniforms come along because the same include samples liquidDepth unasked, and
    // an unbound sampler would otherwise read whatever texture happens to be on its unit.
    private void BindSceneDepth(FrameBufferRef primary)
    {
        float[] projection = capi.Render.CurrentProjectionMatrix;
        sphereShader.Uniform("zNear", SphereParticleDepth.NearPlane(projection));
        sphereShader.Uniform("zFar", SphereParticleDepth.FarPlane(projection));

        sphereShader.BindTexture2D("depthTex", primary.DepthTextureId, DepthTextureUnit);

        FrameBufferRef liquidDepth = capi.Render.FrameBuffers[(int)EnumFrameBuffer.LiquidDepth];
        sphereShader.BindTexture2D("liquidDepth", liquidDepth.DepthTextureId, LiquidDepthTextureUnit);
        sphereShader.Uniform("cameraUnderwater", capi.Render.ShaderUniforms.CameraUnderwater);
        sphereShader.Uniform("waterMurkColor", capi.Render.ShaderUniforms.WaterMurkColor);
    }

    public override void Dispose()
    {
        isShuttingDown = true;
        sphereModel?.Dispose();
        base.Dispose();
    }

    private void RegisterInspectionCommand(ICoreClientAPI api)
    {
        api.ChatCommands.Create("realsmokespheres")
            .WithDescription("Spawns a ring of sphere particles around you to check orientation, spin, "
                             + "blending and the depth fade against nearby geometry.")
            .WithArgs(api.ChatCommands.Parsers.OptionalInt("quantity", InspectionRingSize))
            .HandleWith(args =>
            {
                int quantity = Math.Clamp(args[0] as int? ?? InspectionRingSize, 1, MaximumQueuedSpawns);
                SpawnInspectionRing(api.World.Player.Entity.Pos.XYZ, quantity);
                return TextCommandResult.Success(
                    $"Spawned {quantity} spheres. Live pool limit is {livePoolLimit}; dropped spawn requests: {DroppedSpawnCount}; distance-culled parcels: {DistanceCulledParcelCount}.");
            });
    }

    private void SpawnInspectionRing(Vec3d centre, int quantity)
    {
        Random random = capi.World.Rand;

        for (int sphere = 0; sphere < quantity; sphere++)
        {
            float angle = MathF.Tau * sphere / quantity;

            Spawn(new SphereParticleSpawn
            {
                Position = centre.AddCopy(
                    MathF.Cos(angle) * InspectionRingRadius,
                    InspectionRingHeight,
                    MathF.Sin(angle) * InspectionRingRadius),
                Velocity = new Vec3f(),
                RollReferenceAxis = new Vec3f(
                    (float)random.NextDouble() - 0.5f,
                    (float)random.NextDouble() - 0.5f,
                    (float)random.NextDouble() - 0.5f),
                RollMultiplier = InspectionRollMultiplier,
                Radius = InspectionSphereRadius,
                PeakOpacity = SphereParticleMotion.MaximumOpacity,
                LifeLength = InspectionLifeSeconds,
                ColorRed = 200,
                ColorGreen = 200,
                ColorBlue = 200,
                ColorAlpha = 160
            });
        }
    }

    private void ApplyParticleLevel()
    {
        int particleLevel = capi.Settings.Int[SphereParticleBudget.ParticleLevelSetting];
        livePoolLimit = SphereParticleBudget.PoolSizeFor(particleLevel, SphereParticleBudget.DefaultMaximumPoolSize);
    }

    private void BuildMeshes()
    {
        int maximumPoolSize = SphereParticleBudget.DefaultMaximumPoolSize;

        MeshData puff = SphereParticleMesh.BuildPuff(PuffSubdivisions);
        SphereParticleMesh.AttachInstanceBuffers(puff, maximumPoolSize);
        sphereModel = capi.Render.UploadMesh(puff);

        updateBuffers = new MeshData[UpdateBufferCount];
        bufferCameraPositions = new Vec3d[UpdateBufferCount];
        bufferTickTimes = new float[UpdateBufferCount];
        bufferVelocities = new float[UpdateBufferCount][];

        for (int buffer = 0; buffer < UpdateBufferCount; buffer++)
        {
            updateBuffers[buffer] = SphereParticleMesh.CreateInstanceBuffer(maximumPoolSize);
            bufferCameraPositions[buffer] = new Vec3d();
            bufferTickTimes[buffer] = particlePhysics.PhysicsTickTime;
            bufferVelocities[buffer] = new float[maximumPoolSize * 3];
        }
    }

    private void RunSimulation()
    {
        while (!isShuttingDown)
        {
            Thread.Sleep(SimulationSleepMilliseconds);

            if (capi.IsGamePaused) continue;

            Vec3d cameraPos = capi.World.Player?.Entity?.CameraPos;
            if (cameraPos == null) continue;

            SimulateOffThread(SimulationStepSeconds, cameraPos.Clone());
        }
    }

    private void SimulateOffThread(float dt, Vec3d cameraPos)
    {
        lock (advanceCountLock)
        {
            if (advanceCount >= updateBuffers.Length - 1) return;
        }

        DrainPendingSpawns();

        MeshData buffer = updateBuffers[writePosition];
        float[] velocities = bufferVelocities[writePosition];
        Vec3d bufferCameraPos = bufferCameraPositions[writePosition].Set(cameraPos);

        float stepTime = Math.Max(particlePhysics.PhysicsTickTime, dt);
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;
        int written = 0;

        SphereParticle particle = firstAlive;
        while (particle != null)
        {
            double previousX = particle.Position.X;
            double previousY = particle.Position.Y;
            double previousZ = particle.Position.Z;

            particle.TickNow(stepTime, stepTime, capi, particlePhysics);

            if (!particle.Alive)
            {
                SphereParticle next = (SphereParticle)particle.Next;
                Kill(particle);
                particle = next;
                continue;
            }

            velocities[written * 3] = particle.prevPosDeltaX = (float)(particle.Position.X - previousX);
            velocities[written * 3 + 1] = particle.prevPosDeltaY = (float)(particle.Position.Y - previousY);
            velocities[written * 3 + 2] = particle.prevPosDeltaZ = (float)(particle.Position.Z - previousZ);
            written++;

            particle.UpdateBuffers(buffer, bufferCameraPos, ref floatCursor, ref byteCursor, ref flagCursor);
            particle = (SphereParticle)particle.Next;
        }

        buffer.CustomFloats.Count = floatCursor;
        buffer.CustomBytes.Count = byteCursor;
        buffer.VerticesCount = written;

        bufferTickTimes[writePosition] = Math.Min(stepTime, MaximumCatchUpSeconds);
        writePosition = (writePosition + 1) % updateBuffers.Length;

        lock (advanceCountLock)
        {
            advanceCount++;
        }
    }

    private void DrainPendingSpawns()
    {
        while (quantityAlive < livePoolLimit && pendingSpawns.TryDequeue(out SphereParticleSpawn request))
        {
            SphereParticle particle = recycledParticles.Count > 0 ? recycledParticles.Pop() : new SphereParticle();

            particle.Reset(request.Position, request.Velocity, request.Radius, request.LifeLength);
            particle.SpinAxis.Set(request.RollReferenceAxis);
            particle.RollReferenceAxis.Set(request.RollReferenceAxis);
            particle.RollMultiplier = request.RollMultiplier;
            particle.GrowthRate = request.GrowthRate;
            particle.PeakOpacity = request.PeakOpacity;
            particle.Buoyancy = request.Buoyancy;
            particle.Bounciness = request.Bounciness;
            particle.ColorRed = request.ColorRed;
            particle.ColorGreen = request.ColorGreen;
            particle.ColorBlue = request.ColorBlue;
            particle.ColorAlpha = request.ColorAlpha;
            particle.NoiseSeed = SphereParticleMotion.NoiseSeedFor(spawnOrdinal++);
            particle.VertexFlags = request.VertexFlags;

            LinkAlive(particle);
            particle.OnSpawned(particlePhysics);
        }

        if (quantityAlive >= livePoolLimit)
        {
            while (pendingSpawns.TryDequeue(out _)) Interlocked.Increment(ref droppedSpawnCount);
        }
    }

    private void LinkAlive(SphereParticle particle)
    {
        particle.Prev = null;
        particle.Next = null;

        if (firstAlive == null)
        {
            firstAlive = particle;
            lastAlive = particle;
        }
        else
        {
            particle.Prev = lastAlive;
            lastAlive.Next = particle;
            lastAlive = particle;
        }

        quantityAlive++;
    }

    private void Kill(SphereParticle particle)
    {
        ParticleBase previous = particle.Prev;
        ParticleBase next = particle.Next;

        if (previous != null) previous.Next = next;
        if (next != null) next.Prev = previous;
        if (firstAlive == particle) firstAlive = (SphereParticle)next;
        if (lastAlive == particle) lastAlive = (SphereParticle)previous ?? firstAlive;

        particle.Prev = null;
        particle.Next = null;
        quantityAlive--;
        recycledParticles.Push(particle);
    }

    private void HandOffLatestSimulation(float dt, Vec3d cameraPos)
    {
        accumulatedFrameTime += dt;
        float tickTime = bufferTickTimes[readPosition];

        if (accumulatedFrameTime >= tickTime)
        {
            lock (advanceCountLock)
            {
                if (advanceCount > 0)
                {
                    readPosition = (readPosition + 1) % updateBuffers.Length;
                    advanceCount--;
                    accumulatedFrameTime -= tickTime;
                    tickTime = bufferTickTimes[readPosition];
                }
            }

            if (accumulatedFrameTime > MaximumCatchUpSeconds) accumulatedFrameTime = 0;
        }

        MeshData buffer = updateBuffers[readPosition];
        float[] velocities = bufferVelocities[readPosition];
        quantityDrawn = buffer.VerticesCount;

        float interpolation = dt / tickTime;
        Vec3d bufferCameraPos = bufferCameraPositions[readPosition];
        float cameraShiftX = (float)(bufferCameraPos.X - cameraPos.X);
        float cameraShiftY = (float)(bufferCameraPos.Y - cameraPos.Y);
        float cameraShiftZ = (float)(bufferCameraPos.Z - cameraPos.Z);
        bufferCameraPos.Sub(cameraShiftX, cameraShiftY, cameraShiftZ);

        drawnInstanceFloats = buffer.CustomFloats.Values;
        for (int particle = 0; particle < quantityDrawn; particle++)
        {
            int slot = particle * SphereParticle.FloatsPerInstance;
            drawnInstanceFloats[slot] += cameraShiftX + velocities[particle * 3] * interpolation;
            drawnInstanceFloats[slot + 1] += cameraShiftY + velocities[particle * 3 + 1] * interpolation;
            drawnInstanceFloats[slot + 2] += cameraShiftZ + velocities[particle * 3 + 2] * interpolation;
        }

        capi.Render.UpdateMesh(sphereModel, buffer);
    }
}
