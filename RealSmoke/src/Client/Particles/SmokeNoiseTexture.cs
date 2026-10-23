using System;
using OpenTK.Graphics.OpenGL;
using Vintagestory.API.Client;

namespace RealSmoke;

// The engine's API creates and binds only 2D textures, and it finds a shader's samplers with a
// pattern that does not know sampler3D, so the noise volume goes through OpenGL directly.
public sealed class SmokeNoiseTexture : IDisposable
{
    private const string SamplerUniform = "smokeNoiseVolume";
    private const string PeriodUniform = "noiseVolumePeriod";
    private const string TimeUniform = "noiseTime";

    private readonly int textureId;
    private float unpausedSeconds;

    public SmokeNoiseTexture()
    {
        int side = SmokeNoiseVolume.CellsPerSide * SmokeNoiseVolume.TexelsPerCell;
        float[] texels = SmokeNoiseVolume.Bake(SmokeNoiseVolume.CellsPerSide, SmokeNoiseVolume.TexelsPerCell);

        textureId = GL.GenTexture();
        int previousTexture = GL.GetInteger(GetPName.TextureBinding3D);
        int previousAlignment = GL.GetInteger(GetPName.UnpackAlignment);
        GL.BindTexture(TextureTarget.Texture3D, textureId);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage3D(TextureTarget.Texture3D, 0, PixelInternalFormat.Rgb16f, side, side, side, 0,
            PixelFormat.Rgb, PixelType.Float, texels);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, previousAlignment);

        // No mipmaps: the shader reads level 0 explicitly, because it discards before its noise
        // reads and derivatives are undefined past a discard.
        GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture3D, TextureParameterName.TextureWrapR, (int)TextureWrapMode.Repeat);
        GL.BindTexture(TextureTarget.Texture3D, previousTexture);
    }

    public void Advance(float frameSeconds) => unpausedSeconds += frameSeconds;

    public void Bind(IShaderProgram shader, int textureUnit)
    {
        shader.Uniform(PeriodUniform, (float)SmokeNoiseVolume.CellsPerSide);
        shader.Uniform(TimeUniform, unpausedSeconds);
        GL.Uniform1(GL.GetUniformLocation(shader.ProgramId, SamplerUniform), textureUnit);
        GL.ActiveTexture(TextureUnit.Texture0 + textureUnit);
        GL.BindTexture(TextureTarget.Texture3D, textureId);
    }

    public void Dispose()
    {
        GL.DeleteTexture(textureId);
    }
}
