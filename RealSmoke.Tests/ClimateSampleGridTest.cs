using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class ClimateSampleGridTest
{
    [Fact]
    public void Blocks_within_one_column_and_height_band_share_a_cell()
    {
        (int X, int Y, int Z) cell = ClimateSampleGrid.CellOf(16, 64, -16);

        for (int x = 16; x < 16 + ClimateSampleGrid.ColumnWidth; x++)
        for (int y = 64; y < 64 + ClimateSampleGrid.BandHeight; y++)
        for (int z = -16; z < -16 + ClimateSampleGrid.ColumnWidth; z++)
        {
            Assert.Equal(cell, ClimateSampleGrid.CellOf(x, y, z));
        }
    }

    [Theory]
    [InlineData(15, 64, 0, 16, 64, 0)]
    [InlineData(0, 65, 0, 0, 66, 0)]
    [InlineData(0, 64, -1, 0, 64, 0)]
    public void Blocks_either_side_of_a_cell_edge_have_different_cells(int x, int y, int z, int acrossX, int acrossY,
        int acrossZ)
    {
        Assert.NotEqual(ClimateSampleGrid.CellOf(x, y, z), ClimateSampleGrid.CellOf(acrossX, acrossY, acrossZ));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(-1, 70, -33)]
    [InlineData(1000, 255, 511)]
    public void A_cell_is_sampled_at_a_point_inside_it(int x, int y, int z)
    {
        (int X, int Y, int Z) cell = ClimateSampleGrid.CellOf(x, y, z);

        (double centerX, double centerY, double centerZ) = ClimateSampleGrid.CenterOf(cell.X, cell.Y, cell.Z);

        Assert.Equal(cell, ClimateSampleGrid.CellOf((int)System.Math.Floor(centerX), (int)System.Math.Floor(centerY),
            (int)System.Math.Floor(centerZ)));
    }
}
