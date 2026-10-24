using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeWindShelterTest
{
    private const float StepSeconds = 0.1f;
    private const byte NotSheltered = 0;
    private const byte PinnedForLong = 100;
    private const byte JustPinned = 0;
    private const int StepsFarPastAnyShelter = 1000;

    [Fact]
    public void A_pinned_parcel_escaping_from_under_something_is_sheltered_from_wind_for_a_while()
    {
        byte granted = SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, isEscaping: true, StepSeconds);

        Assert.True(SmokeWindShelter.IsSheltered(granted));
        Assert.False(SmokeWindShelter.IsSheltered(StepsWhileFree(granted, StepsFarPastAnyShelter)));
    }

    [Fact]
    public void Shelter_lasts_longer_than_it_takes_to_count_as_pinned()
    {
        byte granted = SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, true, StepSeconds);
        int stepsToPin = 0;
        while (!SmokeParcelStagnation.IsPinned((byte)stepsToPin, StepSeconds)) stepsToPin++;

        Assert.True(SmokeWindShelter.IsSheltered(StepsWhileFree(granted, stepsToPin)));
    }

    [Fact]
    public void A_pinned_parcel_with_nowhere_to_escape_to_stays_in_the_wind()
    {
        Assert.False(SmokeWindShelter.IsSheltered(SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, false, StepSeconds)));
    }

    [Fact]
    public void An_escaping_parcel_that_is_still_moving_stays_in_the_wind()
    {
        Assert.False(SmokeWindShelter.IsSheltered(SmokeWindShelter.NextShelteredSteps(NotSheltered, JustPinned, true, StepSeconds)));
    }

    [Fact]
    public void Shelter_counts_down_rather_than_being_extended_while_pinned()
    {
        byte granted = SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, true, StepSeconds);

        Assert.True(SmokeWindShelter.NextShelteredSteps(granted, PinnedForLong, true, StepSeconds) < granted);
    }

    [Fact]
    public void A_parcel_still_pinned_when_its_shelter_runs_out_is_sheltered_again()
    {
        byte shelteredSteps = SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, true, StepSeconds);
        for (int step = 0; step < StepsFarPastAnyShelter; step++)
        {
            shelteredSteps = SmokeWindShelter.NextShelteredSteps(shelteredSteps, PinnedForLong, true, StepSeconds);
            Assert.True(SmokeWindShelter.IsSheltered(shelteredSteps), $"exposed at step {step}");
        }
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-0.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void A_step_length_that_is_not_a_positive_number_grants_nothing(float stepSeconds)
    {
        Assert.False(SmokeWindShelter.IsSheltered(SmokeWindShelter.NextShelteredSteps(NotSheltered, PinnedForLong, true, stepSeconds)));
    }

    [Fact]
    public void A_step_so_short_the_shelter_overflows_its_counter_still_grants_the_longest_it_can_hold()
    {
        Assert.Equal(byte.MaxValue, SmokeWindShelter.NextShelteredSteps(NotSheltered, byte.MaxValue, true, 0.01f));
    }

    private static byte StepsWhileFree(byte shelteredSteps, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            shelteredSteps = SmokeWindShelter.NextShelteredSteps(shelteredSteps, JustPinned, false, StepSeconds);
        }

        return shelteredSteps;
    }
}
