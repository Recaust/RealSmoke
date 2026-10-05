using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using RealSmoke.Config;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public struct SphereParticleSpawn
{
    public bool HasSource;
    public SmokeParcelHandle SourceHandle;
    public double SourcePositionX;
    public double SourcePositionY;
    public double SourcePositionZ;
    public float LocalDriftX;
    public float LocalDriftY;
    public float LocalDriftZ;
    public double PositionX;
    public double PositionY;
    public double PositionZ;
    public float VelocityX;
    public float VelocityY;
    public float VelocityZ;
    public float RollAxisX;
    public float RollAxisY;
    public float RollAxisZ;
    public float RollMultiplier;
    public float Radius;
    public float GrowthRate;
    public float PersistentDepth;
    public float SteamDepth;
    public float SteamEvaporationSeconds;
    public float TarShare;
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
    public const string AssetDomain = ModSystem.ModId;

    private const int PuffSubdivisions = 0;
    private const int UpdateBufferCount = 5;
    private const int SimulationSleepMilliseconds = 10;
    private const float SimulationTickTime = 1f / 64f;
    private const float SimulationStepSeconds = 0.01f;
    private const float MaximumCatchUpSeconds = 1f;
    private const float SoftDepthRangeBlocks = 0.2f;
    // Stands in for infinity, whose arithmetic GLSL leaves undefined.
    private const float NeverHiddenBlocks = 1e6f;
    private const int MaximumQueuedSpawns = 2048;

    private const int InspectionRingSize = 24;
    private const float InspectionRingRadius = 3f;
    private const float InspectionRingHeight = 1.5f;
    private const float InspectionSphereRadius = 0.4f;
    private const float InspectionRollMultiplier = 1.5f;
    private const float InspectionLifeSeconds = 60f;
    private const float InspectionDepth = 3f;

    private ICoreClientAPI capi;
    private IShaderProgram sphereShader;
    private SmokeShaderTextures shaderTextures;
    private ParticlePhysics particlePhysics;
    private MeshRef sphereModel;
    private SmokeNoiseTexture noiseTexture;
    private readonly Vec2f frameSize = new Vec2f();
    private readonly Vec3f renderOriginInBlock = new Vec3f();
    private readonly Vec3f immersionCameraPosition = new Vec3f();
    private readonly SmokeImmersionFog immersionFog = new SmokeImmersionFog();
    private readonly SphereParticleImmersion.FadedPuffs fadedPuffs = new SphereParticleImmersion.FadedPuffs();
    private SmokeImmersionRenderer immersionRenderer;

    private MeshData[] updateBuffers;
    private float[] drawnInstanceFloats;
    private byte[] drawnInstanceBytes;
    private Vec3d[] bufferCameraPositions;
    private float[] bufferTickTimes;
    private float[][] bufferVelocities;
    private int writePosition = 1;
    private int readPosition;
    private readonly object advanceCountLock = new object();
    private int advanceCount;

    private readonly ConcurrentQueue<SphereParticleSpawn> pendingSpawns = new ConcurrentQueue<SphereParticleSpawn>();
    private readonly SphereParcelSnapshot.Exchange parcelSnapshots = new();
    private float parcelSnapshotAge;
    private int followingUpdateGroup;
    private readonly Stack<SphereParticle> recycledParticles = new Stack<SphereParticle>();
    private readonly BlockPos spawnSiteBlockPosition = new BlockPos(0);
    private readonly SphereSpawnSites spawnSites = new SphereSpawnSites();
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

    public SmokeWispRenderer Wisps { get; private set; }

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
        noiseTexture = new SmokeNoiseTexture();
        immersionRenderer = new SmokeImmersionRenderer(api, fadedPuffs, noiseTexture);
        Wisps = new SmokeWispRenderer(api, noiseTexture);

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

    public void PublishParcels(IReadOnlyList<SmokeParcelReplica> replicas) => parcelSnapshots.Publish(replicas);

    public SphereSpawnSites MeasureSpawnSites(Vec3d parcelPosition, float largestRadius)
    {
        spawnSites.Begin(parcelPosition, largestRadius);
        IBlockAccessor blockAccessor = particlePhysics.BlockAccess;
        BlockPos blockPosition = spawnSiteBlockPosition;
        double reach = spawnSites.Reach;
        int minX = (int)Math.Floor(parcelPosition.X - reach);
        int minY = (int)Math.Floor(parcelPosition.Y - reach);
        int minZ = (int)Math.Floor(parcelPosition.Z - reach);
        int maxX = (int)Math.Floor(parcelPosition.X + reach);
        int maxY = (int)Math.Floor(parcelPosition.Y + reach);
        int maxZ = (int)Math.Floor(parcelPosition.Z + reach);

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
                if (collisionBox != null) spawnSites.AddObstacle(collisionBox, x, y, z);
            }
        }

        spawnSites.Measure();
        return spawnSites;
    }

    public void RecordDistanceCulls(int parcelCount)
    {
        if (parcelCount > 0) Interlocked.Add(ref distanceCulledParcelCount, parcelCount);
    }

    public bool LoadShader()
    {
        sphereShader = CompileShader(capi, ShaderName);
        shaderTextures = sphereShader == null ? null : new SmokeShaderTextures(sphereShader, capi.Logger);
        return sphereShader != null;
    }

    // Using a program that never linked makes every frame raise a GL error far from the cause,
    // which buries the compile error the log already carries. Drawing nothing at all points
    // straight at it instead.
    public static IShaderProgram CompileShader(ICoreClientAPI capi, string shaderName)
    {
        IShaderProgram program = capi.Shader.NewShaderProgram();
        program.AssetDomain = AssetDomain;
        program.VertexShader = capi.Shader.NewShader(EnumShaderType.VertexShader);
        program.FragmentShader = capi.Shader.NewShader(EnumShaderType.FragmentShader);

        capi.Shader.RegisterFileShaderProgram(shaderName, program);

        return program.Compile() ? program : null;
    }

    public void OnRenderFrame(float dt, EnumRenderStage stage)
    {
        Vec3d cameraPos = capi.World.Player?.Entity?.CameraPos;
        if (sphereShader == null || sphereModel == null || cameraPos == null) return;

        if (capi.IsGamePaused) dt = 0;
        noiseTexture.Advance(dt);
        HandOffLatestSimulation(dt, cameraPos);
        MeasureSmokeAtEye(dt);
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

        sphereShader.Uniform("squareSmokeParticles", RealSmokeClientConfig.Instance.SquareSmokeParticles ? 1 : 0);
        sphereShader.Uniform("rgbaFogIn", capi.Ambient.BlendedFogColor);
        sphereShader.Uniform("rgbaAmbientIn", capi.Ambient.BlendedAmbientColor);
        sphereShader.Uniform("fogMinIn", capi.Ambient.BlendedFogMin);
        sphereShader.Uniform("fogDensityIn", capi.Ambient.BlendedFogDensity);
        sphereShader.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
        sphereShader.UniformMatrix("modelViewMatrix", capi.Render.CurrentModelviewMatrix);
        frameSize.X = primary.Width;
        frameSize.Y = primary.Height;
        sphereShader.Uniform("frameSize", frameSize);
        sphereShader.Uniform("softDepthRange", SoftDepthRangeBlocks);
        sphereShader.Uniform("invisibleWithinRadii", SphereParticleImmersion.InvisibleWithinRadii);
        sphereShader.Uniform("fullyVisibleBeyondRadii", SphereParticleImmersion.FullyVisibleBeyondRadii);
        sphereShader.Uniform("puffsHiddenBeyondBlocks",
            Math.Min(SmokeImmersionFog.PuffsHiddenBeyondBlocks(immersionFog.Level), NeverHiddenBlocks));
        // Instance positions are measured from the camera, which sits at no particular place inside
        // its block, so the shader cannot find a block boundary by rounding one. Every instance
        // shares the same origin, so the fraction it lost travels as a uniform rather than per puff.
        renderOriginInBlock.Set(
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.X),
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.Y),
            SphereParticleOcclusion.OffsetWithinBlock(cameraPos.Z));
        sphereShader.Uniform("renderOriginInBlock", renderOriginInBlock);
        BindDepthPlanes();
        if (shaderTextures.TryBind(noiseTexture, primary.DepthTextureId))
        {
            try
            {
                capi.Render.RenderMeshInstanced(sphereModel, quantityDrawn);
            }
            finally
            {
                shaderTextures.Restore();
            }
        }

        sphereShader.Stop();
        capi.Render.GlPopMatrix();
        capi.Render.GLDepthMask(true);
        capi.Render.GlDisableCullFace();
    }

    private void MeasureSmokeAtEye(float dt)
    {
        float thicknessAtEye = SphereParticleImmersion.Measure(drawnInstanceFloats, drawnInstanceBytes, quantityDrawn,
            SphereParticleImmersion.CameraPosition(capi.Render.CameraMatrixOriginf, immersionCameraPosition), fadedPuffs);

        immersionFog.Advance(thicknessAtEye, dt);
    }

    // fogandlight.fsh only defaults zNear and zFar, and the player can retune the far plane at
    // runtime, so the fade would be measured in the wrong units unless the real planes are sent.
    private void BindDepthPlanes()
    {
        float[] projection = capi.Render.CurrentProjectionMatrix;
        sphereShader.Uniform("zNear", SphereParticleDepth.NearPlane(projection));
        sphereShader.Uniform("zFar", SphereParticleDepth.FarPlane(projection));
    }

    public override void Dispose()
    {
        isShuttingDown = true;
        sphereModel?.Dispose();
        immersionRenderer?.Dispose();
        Wisps?.Dispose();
        noiseTexture?.Dispose();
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

    private void SpawnInspectionRing(Vec3d center, int quantity)
    {
        Random random = capi.World.Rand;

        for (int sphere = 0; sphere < quantity; sphere++)
        {
            float angle = MathF.Tau * sphere / quantity;

            Spawn(new SphereParticleSpawn
            {
                PositionX = center.X + MathF.Cos(angle) * InspectionRingRadius,
                PositionY = center.Y + InspectionRingHeight,
                PositionZ = center.Z + MathF.Sin(angle) * InspectionRingRadius,
                RollAxisX = (float)random.NextDouble() - 0.5f,
                RollAxisY = (float)random.NextDouble() - 0.5f,
                RollAxisZ = (float)random.NextDouble() - 0.5f,
                RollMultiplier = InspectionRollMultiplier,
                Radius = InspectionSphereRadius,
                PersistentDepth = InspectionDepth,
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

            SimulateOffThread(SimulationStepSeconds, cameraPos);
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
        SphereParticleFollowStep followStep = new SphereParticleFollowStep(stepTime, followingUpdateGroup);
        if (parcelSnapshots.Consume()) parcelSnapshotAge = 0;
        SphereParcelSnapshot simulationParcels = parcelSnapshots.Current;
        int floatCursor = 0, byteCursor = 0, flagCursor = 0;
        int written = 0;

        SphereParticle particle = firstAlive;
        while (particle != null)
        {
            double previousX = particle.Position.X;
            double previousY = particle.Position.Y;
            double previousZ = particle.Position.Z;

            particle.TickFollowing(followStep, simulationParcels, parcelSnapshotAge, capi, particlePhysics);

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
        parcelSnapshotAge = Math.Min(float.MaxValue, parcelSnapshotAge + stepTime);
        followingUpdateGroup = (followingUpdateGroup + 1) % SphereParticleFollowStep.UpdateGroupCount;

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

            particle.Reset(request.PositionX, request.PositionY, request.PositionZ,
                request.VelocityX, request.VelocityY, request.VelocityZ, request.Radius, request.LifeLength);
            particle.Following = new SphereParticleFollowing(request, spawnOrdinal);
            particle.SpinAxis.Set(request.RollAxisX, request.RollAxisY, request.RollAxisZ);
            particle.RollMultiplier = request.RollMultiplier;
            particle.GrowthRate = request.GrowthRate;
            particle.PersistentDepth = request.PersistentDepth;
            particle.SteamDepth = request.SteamDepth;
            particle.SteamEvaporationSeconds = request.SteamEvaporationSeconds;
            particle.TarShare = request.TarShare;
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
        drawnInstanceBytes = buffer.CustomBytes.Values;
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
