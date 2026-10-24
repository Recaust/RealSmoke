using System;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// Draws the particles SphereParticleImmersion faded out near the eye as one full-screen pass after the
// transparent layers are merged. Each would otherwise cover most of the screen with blended writes,
// and a plume stacks dozens of them; here each pixel sums the chord its ray cuts through every one.
public sealed class SmokeImmersionRenderer : IRenderer
{
    public const string ShaderName = "smokeimmersion";

    // Decals draw in the same stage at 0.5; smoke in front of a decal hides it.
    private const double AfterDecals = 1.0;
    private const int MatrixLength = SphereParticleDepth.Matrix4Length;

    // One noise feature spans roughly 1 / NoiseScale blocks.
    private const float NoiseScale = 0.35f;

    private readonly ICoreClientAPI capi;
    private readonly SphereParticleImmersion.FadedParticles fadedParticles;
    private readonly SmokeNoiseTexture noiseTexture;
    private readonly MeshRef screenQuad;
    private readonly Vec3f noiseOrigin = new Vec3f();
    private readonly Vec3f lightAtEye = new Vec3f();
    private readonly BlockPos eyeBlock = new BlockPos(0);
    private readonly float[] inverseProjection = new float[MatrixLength];
    private readonly float[] inverseView = new float[MatrixLength];
    private IShaderProgram shader;
    private SmokeShaderTextures shaderTextures;

    public SmokeImmersionRenderer(ICoreClientAPI capi, SphereParticleImmersion.FadedParticles fadedParticles,
        SmokeNoiseTexture noiseTexture)
    {
        this.capi = capi;
        this.fadedParticles = fadedParticles;
        this.noiseTexture = noiseTexture;
        screenQuad = capi.Render.UploadMesh(ScreenQuad());

        capi.Event.ReloadShader += LoadShader;
        LoadShader();
        capi.Event.RegisterRenderer(this, EnumRenderStage.AfterOIT, "realsmoke-immersion");
    }

    public double RenderOrder => AfterDecals;
    public int RenderRange => 0;

    public bool LoadShader()
    {
        shader = SphereParticleSystem.CompileShader(capi, ShaderName);
        shaderTextures = shader == null ? null : new SmokeShaderTextures(shader, capi.Logger);
        return shader != null;
    }

    public void OnRenderFrame(float dt, EnumRenderStage stage)
    {
        Vec3d eye = capi.World.Player?.Entity?.CameraPos;
        if (shader == null || eye == null || fadedParticles.Count == 0) return;

        FrameBufferRef primary = capi.Render.FrameBuffers[(int)EnumFrameBuffer.Primary];

        // The pass reads the depth buffer to stop at the first solid surface, so it must neither
        // be clipped by that buffer nor write to it.
        capi.Render.GLDisableDepthTest();
        capi.Render.GLDepthMask(false);
        capi.Render.GlDisableCullFace();
        capi.Render.GlToggleBlend(true, EnumBlendMode.Standard);

        shader.Use();
        BindView(eye);
        BindSmoke(eye);
        if (shaderTextures.TryBind(noiseTexture, primary.DepthTextureId))
        {
            try
            {
                capi.Render.RenderMesh(screenQuad);
            }
            finally
            {
                shaderTextures.Restore();
            }
        }
        shader.Stop();

        capi.Render.GLEnableDepthTest();
        capi.Render.GLDepthMask(true);
        capi.Render.GlEnableCullFace();
    }

    public void Dispose()
    {
        screenQuad?.Dispose();
    }

    // Positions in the shader are measured from the player, as the particles' are, so the view matrix
    // is the one centered on the player rather than on the world.
    private void BindView(Vec3d eye)
    {
        Mat4f.Invert(inverseProjection, capi.Render.CurrentProjectionMatrix);
        Mat4f.Invert(inverseView, capi.Render.CameraMatrixOriginf);
        shader.UniformMatrix("inverseProjection", inverseProjection);
        shader.UniformMatrix("inverseView", inverseView);

        float worldPeriod = SmokeNoiseVolume.CellsPerSide / NoiseScale;
        noiseOrigin.Set(
            SmokeImmersionFog.NoiseOrigin(eye.X, worldPeriod),
            SmokeImmersionFog.NoiseOrigin(eye.Y, worldPeriod),
            SmokeImmersionFog.NoiseOrigin(eye.Z, worldPeriod));
        shader.Uniform("noiseOrigin", noiseOrigin);
        shader.Uniform("noiseScale", NoiseScale);
    }

    private void BindSmoke(Vec3d eye)
    {
        eyeBlock.Set((int)Math.Floor(eye.X), (int)Math.Floor(eye.Y), (int)Math.Floor(eye.Z));
        shader.Uniform("lightAtEye", SmokeImmersionFog.LightAtEye(capi.Ambient.BlendedAmbientColor,
            capi.World.BlockAccessor.GetLightRGBs(eyeBlock), lightAtEye));

        shader.Uniform("fadedParticleCount", fadedParticles.Count);
        shader.Uniforms4("fadedSpheres", fadedParticles.Count, fadedParticles.Spheres);
        shader.Uniforms4("fadedTints", fadedParticles.Count, fadedParticles.Tints);
    }

    private static MeshData ScreenQuad()
    {
        MeshData quad = QuadMeshUtil.GetCustomQuadModelData(-1f, -1f, 0f, 2f, 2f);
        quad.Normals = null;
        quad.Rgba = null;
        quad.Uv = null;
        return quad;
    }
}
