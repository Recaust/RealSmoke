using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public sealed class SmokeWispSource
{
    public BlockPos Position { get; }
    public Func<bool> IsLit { get; }
    public SmokeWispShape[] Shapes { get; }
    public SmokeWispShape[] ClearShapes { get; }
    public bool IsClearanceMeasured { get; set; }

    public SmokeWispSource(BlockPos position, Func<bool> isLit, SmokeWispShape[] shapes)
    {
        Position = position;
        IsLit = isLit;
        Shapes = shapes;
        ClearShapes = (SmokeWispShape[])shapes.Clone();
    }
}

// Decorative only: wisps know nothing of parcels and are drawn wherever a registered fire is lit.
public sealed class SmokeWispRenderer : IRenderer
{
    public const string ShaderName = "smokewisps";

    private const int MaximumWisps = 1024;
    private const int SegmentsPerWisp = 16;
    private const float RenderRangeBlocks = 48f;
    private const float ClearanceRecheckSeconds = 1f;

    private readonly ICoreClientAPI capi;
    private readonly SmokeNoiseTexture noiseTexture;
    private readonly List<SmokeWispSource> sources = new();
    private readonly Vec2f frameSize = new Vec2f();
    private readonly BlockPos collisionProbe = new BlockPos(0);
    private readonly System.Func<int, int, int, Cuboidf[]> collisionBoxesAt;
    private float secondsSinceClearance;
    private readonly MeshRef ribbonModel;
    private readonly MeshData instanceBuffer;
    private IShaderProgram shader;
    private SmokeShaderTextures shaderTextures;

    public SmokeWispRenderer(ICoreClientAPI capi, SmokeNoiseTexture noiseTexture)
    {
        this.capi = capi;
        this.noiseTexture = noiseTexture;
        collisionBoxesAt = CollisionBoxesAt;

        MeshData ribbon = SmokeWisps.BuildRibbon(SegmentsPerWisp);
        ribbon.CustomFloats = InstanceFloats();
        ribbonModel = capi.Render.UploadMesh(ribbon);
        instanceBuffer = new MeshData(initialiseArrays: false) { CustomFloats = InstanceFloats() };

        capi.Event.ReloadShader += LoadShader;
        LoadShader();
        capi.Event.RegisterRenderer(this, EnumRenderStage.OIT, "realsmoke-wisps");
    }

    public SmokeWispSourceTracker SourceTracker { get; } = new();

    public double RenderOrder => 1.0;
    public int RenderRange => 0;

    public void Add(SmokeWispSource source) => sources.Add(source);
    public void Remove(SmokeWispSource source) => sources.Remove(source);

    public bool LoadShader()
    {
        shader = SphereParticleSystem.CompileShader(capi, ShaderName);
        shaderTextures = shader == null ? null : new SmokeShaderTextures(shader, capi.Logger);
        return shader != null;
    }

    public void OnRenderFrame(float dt, EnumRenderStage stage)
    {
        Vec3d eye = capi.World.Player?.Entity?.CameraPos;
        if (shader == null || eye == null) return;

        SourceTracker.Update(Environment.TickCount64);
        secondsSinceClearance += dt;
        bool recheckClearance = secondsSinceClearance >= ClearanceRecheckSeconds;
        if (recheckClearance) secondsSinceClearance = 0;

        int wispCount = FillInstances(eye, recheckClearance);
        if (wispCount == 0) return;

        FrameBufferRef primary = capi.Render.FrameBuffers[(int)EnumFrameBuffer.Primary];
        instanceBuffer.CustomFloats.Count = wispCount * SmokeWisps.FloatsPerInstance;
        capi.Render.UpdateMesh(ribbonModel, instanceBuffer);

        // Same depth and blend reasoning as SphereParticleSystem.OnRenderFrame: the OIT stage owns
        // the blend state, and writing depth would hide the wisps behind themselves.
        capi.Render.GLEnableDepthTest();
        capi.Render.GLDepthMask(false);
        capi.Render.GlDisableCullFace();
        capi.Render.GlPushMatrix();
        capi.Render.GlLoadMatrix(capi.Render.CameraMatrixOrigin);

        shader.Use();
        shader.Uniform("rgbaFogIn", capi.Ambient.BlendedFogColor);
        shader.Uniform("rgbaAmbientIn", capi.Ambient.BlendedAmbientColor);
        shader.Uniform("fogMinIn", capi.Ambient.BlendedFogMin);
        shader.Uniform("fogDensityIn", capi.Ambient.BlendedFogDensity);
        shader.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
        shader.UniformMatrix("modelViewMatrix", capi.Render.CurrentModelviewMatrix);
        frameSize.X = primary.Width;
        frameSize.Y = primary.Height;
        shader.Uniform("frameSize", frameSize);
        BindSway();
        if (shaderTextures.TryBind(noiseTexture))
        {
            try
            {
                capi.Render.RenderMeshInstanced(ribbonModel, wispCount);
            }
            finally
            {
                shaderTextures.Restore();
            }
        }

        shader.Stop();
        capi.Render.GlPopMatrix();
        capi.Render.GLDepthMask(true);
    }

    public void Dispose()
    {
        capi.Event.ReloadShader -= LoadShader;
        ribbonModel?.Dispose();
    }

    private void BindSway()
    {
        shader.Uniform("swayAmplitude", SmokeWisps.SwayAmplitudePerHeight);
        shader.Uniform("swayWavelengths", SmokeWisps.SwayWavelengthsAlongWisp);
        shader.Uniform("secondarySwayShare", SmokeWisps.SecondarySwayShare);
        shader.Uniform("secondarySwayRatio", SmokeWisps.SecondarySwayRatio);
        shader.Uniform("depthSwayRatio", SmokeWisps.DepthSwayRatio);
        shader.Uniform("widenTowardTip", SmokeWisps.WidenTowardTip);
    }

    private int FillInstances(Vec3d eye, bool recheckClearance)
    {
        float[] instances = instanceBuffer.CustomFloats.Values;
        int written = 0;

        foreach (SmokeWispSource source in sources)
        {
            written = WriteSource(source, instances, written, eye, recheckClearance);
        }
        for (int index = 0; index < SourceTracker.VisibleCount; index++)
        {
            written = WriteSource(SourceTracker.VisibleAt(index), instances, written, eye, recheckClearance);
        }

        return written;
    }

    private int WriteSource(SmokeWispSource source, float[] instances, int written, Vec3d eye, bool recheckClearance)
    {
        BlockPos position = source.Position;
        if (written == MaximumWisps) return written;
        if (!SmokeWisps.IsInRange(position.X - eye.X, position.Y - eye.Y, position.Z - eye.Z, RenderRangeBlocks)) return written;
        if (!source.IsLit()) return written;
        if (recheckClearance || !source.IsClearanceMeasured) MeasureClearance(source);

        int lightRgbs = capi.World.BlockAccessor.GetLightRGBsAsInt(position.X, position.Y, position.Z);
        int wispOrdinal = 0;
        foreach (SmokeWispShape shape in source.ClearShapes)
        {
            written = SmokeWisps.Write(instances, written, MaximumWisps, shape, wispOrdinal,
                position.X, position.Y, position.Z, eye.X, eye.Y, eye.Z, lightRgbs);
            wispOrdinal += shape.Count;
        }

        return written;
    }

    private void MeasureClearance(SmokeWispSource source)
    {
        BlockPos position = source.Position;
        for (int index = 0; index < source.Shapes.Length; index++)
        {
            SmokeWispShape shape = source.Shapes[index];
            float clearHeight = SmokeWispClearance.Measure(position.X + shape.OriginX, position.Y + shape.OriginY,
                position.Z + shape.OriginZ, shape.Height, collisionBoxesAt);
            source.ClearShapes[index] = shape.ClippedTo(clearHeight);
        }
        source.IsClearanceMeasured = true;
    }

    private Cuboidf[] CollisionBoxesAt(int x, int y, int z)
    {
        IBlockAccessor blockAccessor = capi.World.BlockAccessor;
        collisionProbe.Set(x, y, z);
        return blockAccessor.GetBlock(collisionProbe).GetCollisionBoxes(blockAccessor, collisionProbe);
    }

    private static CustomMeshDataPartFloat InstanceFloats()
    {
        int length = MaximumWisps * SmokeWisps.FloatsPerInstance;
        return new CustomMeshDataPartFloat
        {
            Values = new float[length],
            Count = length,
            Instanced = true,
            StaticDraw = false,
            InterleaveSizes = SmokeWisps.FloatInterleaveSizes,
            InterleaveStride = SmokeWisps.FloatsPerInstance * sizeof(float),
            InterleaveOffsets = SmokeWisps.FloatInterleaveOffsets
        };
    }
}
