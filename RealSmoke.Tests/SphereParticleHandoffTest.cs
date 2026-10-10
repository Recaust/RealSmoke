namespace RealSmoke.Tests;

public class SphereParticleHandoffTest
{
    private const float PhysicsTickSeconds = 1f / 64;
    private const int LowFrameRate = 38;
    private const int PlentyOfSteps = 1000;

    [Fact]
    public void A_low_frame_rate_still_draws_a_full_second_of_steps_each_second()
    {
        float accumulated = 0;
        int consumed = 0;
        for (int frame = 0; frame < LowFrameRate; frame++)
        {
            accumulated += 1f / LowFrameRate;
            consumed += SphereParticleSystem.ConsumeDueSteps(ref accumulated, PhysicsTickSeconds, PlentyOfSteps);
        }

        Assert.InRange(consumed, 63, 64);
    }

    [Fact]
    public void Steps_not_yet_simulated_are_not_consumed()
    {
        float accumulated = PhysicsTickSeconds * 5;

        Assert.Equal(2, SphereParticleSystem.ConsumeDueSteps(ref accumulated, PhysicsTickSeconds, 2));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void An_unusable_tick_consumes_nothing_rather_than_looping_forever(float tickSeconds)
    {
        float accumulated = 1f;

        Assert.Equal(0, SphereParticleSystem.ConsumeDueSteps(ref accumulated, tickSeconds, PlentyOfSteps));
    }
}
