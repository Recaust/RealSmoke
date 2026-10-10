namespace RealSmoke.Tests;

public class SmokeParcelSpawnerScheduleTest
{
    private const float SlowRoundSeconds = 0.6f;

    [Fact]
    public void A_slow_round_is_credited_with_the_time_it_really_took()
    {
        Assert.Equal(SlowRoundSeconds, SmokeParcelSpawnerSchedule.CreditedRoundSeconds(SlowRoundSeconds));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    public void Unusable_round_times_credit_nothing(float roundSeconds)
    {
        Assert.Equal(0f, SmokeParcelSpawnerSchedule.CreditedRoundSeconds(roundSeconds));
    }

    [Fact]
    public void A_round_after_a_long_stall_is_credited_a_bounded_time()
    {
        float credited = SmokeParcelSpawnerSchedule.CreditedRoundSeconds(float.PositiveInfinity);

        Assert.True(float.IsFinite(credited) && credited > SlowRoundSeconds);
    }

    [Fact]
    public void Nothing_due_chooses_no_pass_and_leaves_the_tie_break_alone()
    {
        Assert.Equal(SmokeParcelSpawnerPass.None,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: false, preparationDue: false,
                SmokeParcelSpawnerPass.Decode));
    }

    [Fact]
    public void A_single_due_pass_runs_whatever_ran_last()
    {
        Assert.Equal(SmokeParcelSpawnerPass.Decode,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: false,
                SmokeParcelSpawnerPass.Decode));
        Assert.Equal(SmokeParcelSpawnerPass.Preparation,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: false, preparationDue: true,
                SmokeParcelSpawnerPass.Preparation));
    }

    [Fact]
    public void Contention_yields_to_the_pass_that_did_not_run_last()
    {
        Assert.Equal(SmokeParcelSpawnerPass.Preparation,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: true,
                SmokeParcelSpawnerPass.Decode));
        Assert.Equal(SmokeParcelSpawnerPass.Decode,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: true,
                SmokeParcelSpawnerPass.Preparation));
        Assert.Equal(SmokeParcelSpawnerPass.Decode,
            SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: true,
                SmokeParcelSpawnerPass.None));
    }

    [Fact]
    public void Neither_pass_starves_while_both_stay_due()
    {
        SmokeParcelSpawnerPass lastPass = SmokeParcelSpawnerPass.None;
        int decodeFrames = 0;
        int preparationFrames = 0;
        for (int frame = 0; frame < 100; frame++)
        {
            lastPass = SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: true, lastPass);
            if (lastPass == SmokeParcelSpawnerPass.Decode) decodeFrames++;
            else preparationFrames++;
        }

        Assert.Equal(50, decodeFrames);
        Assert.Equal(50, preparationFrames);
    }

    [Fact]
    public void Preparation_waiting_behind_a_long_decode_still_gets_every_other_frame()
    {
        SmokeParcelSpawnerPass lastPass = SmokeParcelSpawnerPass.None;
        int preparationFrames = 0;
        for (int frame = 0; frame < 6 && preparationFrames == 0; frame++)
        {
            lastPass = SmokeParcelSpawnerSchedule.ChoosePass(decodeDue: true, preparationDue: true, lastPass);
            if (lastPass == SmokeParcelSpawnerPass.Preparation) preparationFrames++;
        }

        Assert.Equal(1, preparationFrames);
    }
}
