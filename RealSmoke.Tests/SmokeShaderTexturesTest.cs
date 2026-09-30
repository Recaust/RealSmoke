using System;

namespace RealSmoke.Tests;

public class SmokeShaderTexturesTest
{
    [Fact]
    public void Smoke_textures_avoid_both_engine_and_injected_sampler_assignments()
    {
        int[] occupiedUnits = { 0, 1, 2, 3, 10, 11, 12, 13, 14, 15 };
        int[] selectedUnits = new int[2];

        Assert.True(SmokeShaderTextures.TrySelectUnits(occupiedUnits, 16, selectedUnits));
        Assert.NotEqual(selectedUnits[0], selectedUnits[1]);
        foreach (int selectedUnit in selectedUnits)
        {
            Assert.InRange(selectedUnit, 0, 15);
            Assert.DoesNotContain(selectedUnit, occupiedUnits);
        }
    }

    [Fact]
    public void Changing_another_sampler_assignment_moves_smoke_off_its_previous_unit()
    {
        int[] selectedUnits = new int[2];
        Assert.True(SmokeShaderTextures.TrySelectUnits(new[] { 0 }, 4, selectedUnits));
        int newlyOccupiedUnit = selectedUnits[0];

        Assert.True(SmokeShaderTextures.TrySelectUnits(new[] { 0, newlyOccupiedUnit }, 4, selectedUnits));
        Assert.DoesNotContain(newlyOccupiedUnit, selectedUnits);
        Assert.NotEqual(selectedUnits[0], selectedUnits[1]);
    }

    [Fact]
    public void Exhaustion_leaves_no_partial_binding_to_draw_with()
    {
        int[] selectedUnits = new int[2];

        Assert.False(SmokeShaderTextures.TrySelectUnits(new[] { 0, 1, 2 }, 4, selectedUnits));
        Assert.All(selectedUnits, textureUnit => Assert.Equal(-1, textureUnit));
    }

    [Fact]
    public void A_shader_needing_only_noise_can_use_the_last_free_unit()
    {
        int[] selectedUnits = new int[1];

        Assert.True(SmokeShaderTextures.TrySelectUnits(new[] { 1, 1, 2, 3 }, 4, selectedUnits));
        Assert.Equal(0, selectedUnits[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Missing_texture_capacity_fails_without_an_invalid_binding(int textureUnitCount)
    {
        int[] selectedUnits = new int[1];

        Assert.False(SmokeShaderTextures.TrySelectUnits(ReadOnlySpan<int>.Empty, textureUnitCount, selectedUnits));
        Assert.Equal(-1, selectedUnits[0]);
    }
}
