using System;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeEmitterVentPointTest
{
    private const double VoxelsPerBlock = BlockVoxels.PerBlock;
    private const string TorchProperties = """
        {
          smokeProduction: 2, isSmoking: "IsHot", temperature: 600,
          emitFromByType: {
            "*-up": { x: 8, y: 14, z: 8 },
            "*": { x: 8, y: 14, z: 10.5 }
          },
          facingVariant: "orientation"
        }
        """;

    private static SmokeEmitterJsonConfig Config(string json) => new SmokeEmitterJsonConfig(new JsonObject(JToken.Parse(json)));

    [Fact]
    public void An_emit_point_is_picked_by_block_code_and_read_in_voxels()
    {
        Vec3d point = Config(TorchProperties).EmitFromFor("torch-basic-lit-up", "up");

        Assert.Equal(0.5, point.X, 5);
        Assert.Equal(14 / VoxelsPerBlock, point.Y, 5);
        Assert.Equal(0.5, point.Z, 5);
    }

    [Theory]
    [InlineData("north")]
    [InlineData("east")]
    [InlineData("south")]
    [InlineData("west")]
    public void An_emit_point_turns_with_the_blocks_facing(string facing)
    {
        Vec3d point = Config(TorchProperties).EmitFromFor("torch-basic-lit-" + facing, facing);
        (float expectedX, float expectedZ) = BlockVariantPoints.RotateToFacing(0.5f, (float)(10.5 / VoxelsPerBlock), facing);

        Assert.Equal(expectedX, point.X, 5);
        Assert.Equal(14 / VoxelsPerBlock, point.Y, 5);
        Assert.Equal(expectedZ, point.Z, 5);
    }

    [Fact]
    public void A_single_emit_point_applies_to_every_variant()
    {
        SmokeEmitterJsonConfig config = Config("""{ emitFrom: { x: 8, y: 23, z: 8 } }""");

        Assert.Equal(23 / VoxelsPerBlock, config.EmitFromFor("verticalboiler-west", null).Y, 5);
    }

    [Fact]
    public void An_emitter_without_an_emit_point_has_none()
    {
        Assert.Null(Config("""{ smokeProduction: 2 }""").EmitFromFor("firepit-lit", null));
    }

    [Theory]
    [InlineData("""{ emitFrom: { x: 8, y: 14 } }""")]
    [InlineData("""{ emitFrom: [8, 14, 8] }""")]
    [InlineData("""{ emitFromByType: { "*": { x: "high", y: 14, z: 8 } } }""")]
    public void A_malformed_emit_point_is_refused(string json)
    {
        Assert.Throws<InvalidOperationException>(() => Config(json));
    }

    [Fact]
    public void Smoke_vented_upward_starts_at_the_emit_point_even_below_the_solid_top()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        Vec3d wallFlame = new Vec3d(0.5, 0.9, 0.15);

        SmokeUtils.VentPosition(source, source.UpCopy(), 1, wallFlame, out double x, out double y, out double z);

        Assert.Equal(source.X + wallFlame.X, x, 5);
        Assert.Equal(source.Y + wallFlame.Y, y, 5);
        Assert.Equal(source.Z + wallFlame.Z, z, 5);
    }

    [Fact]
    public void Smoke_vented_sideways_ignores_the_emit_point()
    {
        BlockPos source = new BlockPos(10, 64, -20);
        BlockPos target = source.EastCopy();

        SmokeUtils.VentPosition(source, target, 0, null, out double plainX, out double plainY, out double plainZ);
        SmokeUtils.VentPosition(source, target, 0, new Vec3d(0.5, 0.9, 0.15), out double x, out double y, out double z);

        Assert.Equal((plainX, plainY, plainZ), (x, y, z));
    }
}
