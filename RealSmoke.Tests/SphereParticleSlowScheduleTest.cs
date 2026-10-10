using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleSlowScheduleTest
{
    [Fact]
    public void Particles_spawned_together_split_slow_checks_across_three_ticks()
    {
        int[] checksPerTick = new int[3];
        for (long ordinal = 0; ordinal < 30; ordinal++)
        {
            int counter = SphereParticleSlowSchedule.InitialCounter(ordinal);
            for (int tick = 0; tick < 3; tick++)
            {
                if (++counter < 3) continue;
                checksPerTick[tick]++;
                counter = 0;
            }
        }

        Assert.Equal(new[] { 10, 10, 10 }, checksPerTick);
    }
}
