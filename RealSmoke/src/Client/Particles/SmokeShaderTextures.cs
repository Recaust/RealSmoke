using System;
using System.Collections.Generic;
using OpenTK.Graphics.OpenGL;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace RealSmoke;

public sealed class SmokeShaderTextures
{
    private const string DepthSampler = "depthTex";
    private const string NoiseSampler = "smokeNoiseVolume";
    private const int UnassignedUnit = -1;

    private readonly IShaderProgram shader;
    private readonly ILogger logger;
    private readonly int depthLocation;
    private readonly int textureUnitCount;
    private readonly int[] otherSamplerLocations;
    private readonly int[] occupiedUnits;
    private readonly int[] selectedUnits;
    private readonly int[] previousTextures;
    private readonly int[] previousSamplers;
    private bool exhaustionLogged;

    public SmokeShaderTextures(IShaderProgram shader, ILogger logger)
    {
        this.shader = shader;
        this.logger = logger;
        depthLocation = GL.GetUniformLocation(shader.ProgramId, DepthSampler);
        int noiseLocation = GL.GetUniformLocation(shader.ProgramId, NoiseSampler);
        textureUnitCount = Math.Min(GL.GetInteger(GetPName.MaxTextureImageUnits),
            GL.GetInteger(GetPName.MaxCombinedTextureImageUnits));
        otherSamplerLocations = FindOtherSamplers(shader.ProgramId, depthLocation, noiseLocation);
        occupiedUnits = new int[otherSamplerLocations.Length];
        selectedUnits = new int[depthLocation >= 0 ? 2 : 1];
        previousTextures = new int[selectedUnits.Length];
        previousSamplers = new int[selectedUnits.Length];
    }

    public bool TryBind(SmokeNoiseTexture noiseTexture, int depthTextureId = 0)
    {
        // Use() hooks can change these assignments with daylight; locations alone are stable.
        for (int index = 0; index < otherSamplerLocations.Length; index++)
            GL.GetUniform(shader.ProgramId, otherSamplerLocations[index], out occupiedUnits[index]);

        if (!TrySelectUnits(occupiedUnits, textureUnitCount, selectedUnits))
        {
            if (!exhaustionLogged)
            {
                logger.Warning("[RealSmoke] Skipping {0}: no free texture units after engine/mod sampler bindings.",
                    shader.PassName);
                exhaustionLogged = true;
            }
            return false;
        }

        int activeTexture = GL.GetInteger(GetPName.ActiveTexture);
        try
        {
            for (int index = 0; index < selectedUnits.Length; index++)
            {
                GL.ActiveTexture(TextureUnit.Texture0 + selectedUnits[index]);
                previousTextures[index] = GL.GetInteger(index == 0 ? GetPName.TextureBinding3D : GetPName.TextureBinding2D);
                previousSamplers[index] = GL.GetInteger(GetPName.SamplerBinding);
                GL.BindSampler(selectedUnits[index], 0);
            }
            noiseTexture.Bind(shader, selectedUnits[0]);
            if (depthLocation >= 0)
            {
                GL.Uniform1(depthLocation, selectedUnits[1]);
                GL.ActiveTexture(TextureUnit.Texture0 + selectedUnits[1]);
                GL.BindTexture(TextureTarget.Texture2D, depthTextureId);
            }
        }
        finally
        {
            GL.ActiveTexture((TextureUnit)activeTexture);
        }
        return true;
    }

    public void Restore()
    {
        int activeTexture = GL.GetInteger(GetPName.ActiveTexture);
        for (int index = 0; index < selectedUnits.Length; index++)
        {
            GL.ActiveTexture(TextureUnit.Texture0 + selectedUnits[index]);
            GL.BindTexture(index == 0 ? TextureTarget.Texture3D : TextureTarget.Texture2D, previousTextures[index]);
            GL.BindSampler(selectedUnits[index], previousSamplers[index]);
        }
        GL.ActiveTexture((TextureUnit)activeTexture);
    }

    public static bool TrySelectUnits(ReadOnlySpan<int> occupiedUnits, int textureUnitCount, Span<int> selectedUnits)
    {
        selectedUnits.Fill(UnassignedUnit);
        if (textureUnitCount < selectedUnits.Length) return false;

        int selectedCount = 0;
        for (int textureUnit = textureUnitCount - 1; textureUnit >= 0 && selectedCount < selectedUnits.Length; textureUnit--)
        {
            if (!occupiedUnits.Contains(textureUnit)) selectedUnits[selectedCount++] = textureUnit;
        }
        if (selectedCount == selectedUnits.Length) return true;
        selectedUnits.Fill(UnassignedUnit);
        return false;
    }

    private static int[] FindOtherSamplers(int programId, int depthLocation, int noiseLocation)
    {
        GL.GetProgram(programId, GetProgramParameterName.ActiveUniforms, out int uniformCount);
        List<int> samplerLocations = new();
        for (int uniformIndex = 0; uniformIndex < uniformCount; uniformIndex++)
        {
            string uniformName = GL.GetActiveUniform(programId, uniformIndex, out int arrayLength, out ActiveUniformType type);
            if (!IsSampler(type)) continue;
            for (int element = 0; element < arrayLength; element++)
            {
                string elementName = arrayLength == 1 ? uniformName : uniformName.Replace("[0]", $"[{element}]");
                int location = GL.GetUniformLocation(programId, elementName);
                if (location >= 0 && location != depthLocation && location != noiseLocation) samplerLocations.Add(location);
            }
        }
        return samplerLocations.ToArray();
    }

    private static bool IsSampler(ActiveUniformType type) => type is
        >= ActiveUniformType.Sampler1D and <= ActiveUniformType.Sampler2DRectShadow or
        >= ActiveUniformType.Sampler1DArray and <= ActiveUniformType.SamplerCubeShadow or
        >= ActiveUniformType.IntSampler1D and <= ActiveUniformType.UnsignedIntSamplerBuffer or
        >= ActiveUniformType.SamplerCubeMapArray and <= ActiveUniformType.UnsignedIntSamplerCubeMapArray or
        >= ActiveUniformType.Sampler2DMultisample and <= ActiveUniformType.UnsignedIntSampler2DMultisampleArray;
}
