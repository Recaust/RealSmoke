using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeBlockChangesTest
{
    private const int LifetimeSteps = BlockCohortCache<SmokeCell>.VisitIntervalSteps;

    [Theory]
    [InlineData(10, 0, 0, 1, 0, false)]
    [InlineData(10, 0, 0, 10, 0, true)]
    [InlineData(0, 3, 0, 10, 2, false)]
    [InlineData(0, 3, 0, 0, 3, true)]
    [InlineData(-4, -4, -4, 4, 4, true)]
    public void A_change_is_near_a_block_within_the_margins(int x, int y, int z, int horizontalMargin,
        int verticalMargin, bool expectedNear)
    {
        SmokeBlockChanges changes = new SmokeBlockChanges();
        changes.Add(BlockBox.OfBlock(0, 0, 0));

        Assert.Equal(expectedNear, changes.IsNear(x, y, z, horizontalMargin, verticalMargin));
    }

    [Fact]
    public void A_change_is_remembered_for_exactly_one_lifetime_of_steps()
    {
        SmokeBlockChanges changes = new SmokeBlockChanges();
        changes.BeginStep();
        changes.Add(BlockBox.OfBlock(0, 0, 0));

        for (int step = 1; step < LifetimeSteps; step++)
        {
            changes.BeginStep();
            Assert.True(changes.IsNear(0, 0, 0, 0, 0));
        }

        changes.BeginStep();
        Assert.False(changes.IsNear(0, 0, 0, 0, 0));
    }

    [Fact]
    public void A_change_is_remembered_for_exactly_the_lifetime_it_was_given()
    {
        const int longLifetimeSteps = 3 * LifetimeSteps;
        SmokeBlockChanges changes = new SmokeBlockChanges(longLifetimeSteps);
        changes.BeginStep();
        changes.Add(BlockBox.OfBlock(0, 0, 0));

        for (int step = 1; step < longLifetimeSteps; step++)
        {
            changes.BeginStep();
            Assert.True(changes.IsNear(0, 0, 0, 0, 0));
        }

        changes.BeginStep();
        Assert.False(changes.IsNear(0, 0, 0, 0, 0));
    }

    [Fact]
    public void A_chunk_column_spans_every_height()
    {
        BlockBox column = BlockBox.OfChunkColumn(1, 2);

        Assert.True(column.IsNear(32, int.MinValue / 2, 64, 0, 0));
        Assert.True(column.IsNear(63, int.MaxValue / 2, 95, 0, 0));
        Assert.False(column.IsNear(64, 0, 64, 0, 0));
    }

    [Fact]
    public void Margins_at_the_edge_of_the_coordinate_range_do_not_overflow()
    {
        BlockBox column = BlockBox.OfChunkColumn(0, 0);

        Assert.True(column.IsNear(0, int.MaxValue, 0, 8, 8));
        Assert.True(column.IsNear(0, int.MinValue, 0, 8, 8));
    }
}
