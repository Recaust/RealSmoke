using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeEmissionPlanTest
{
    [Fact]
    public void Transfers_into_nearby_parcel_before_creating_remainder()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(70, 10, false, 64, 1);

        Assert.Equal(54, plan.TransferAmount);
        Assert.Equal(16, plan.GetCreatedAmount(0));
        Assert.Equal(0, plan.RemainingAmount);
    }

    [Fact]
    public void Nearby_parcel_can_accept_the_full_offer()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(4, 10, false, 64, 1);

        Assert.Equal(4, plan.TransferAmount);
        Assert.Equal(0, plan.CreatedParcelCount);
        Assert.Equal(0, plan.RemainingAmount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_vent_is_blocked_while_more_than_a_quarter_parcel_of_smoke_is_around_it(bool isMultiVent)
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(10, 17, isMultiVent, 8, 4);

        Assert.Equal(0, plan.AcceptedAmount);
        Assert.Equal(10, plan.RemainingAmount);
    }

    [Fact]
    public void Multi_vent_splits_created_parcels_by_requested_amount()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(25, null, true, 8, 4);

        Assert.Equal(3, plan.CreatedParcelCount);
        for (int parcelIndex = 0; parcelIndex < plan.CreatedParcelCount; parcelIndex++)
        {
            Assert.Equal(8, plan.GetCreatedAmount(parcelIndex));
        }
        Assert.Equal(1, plan.RemainingAmount);
    }

    [Fact]
    public void Capacity_exhaustion_leaves_only_unaccepted_smoke()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(20, null, true, 8, 1);

        Assert.Equal(8, plan.AcceptedAmount);
        Assert.Equal(12, plan.RemainingAmount);
    }

    [Fact]
    public void Subminimum_remainder_is_reported_but_not_ventable()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(10, null, true, 8, 2);

        Assert.Equal(8, plan.AcceptedAmount);
        Assert.Equal(2, plan.RemainingAmount);
        Assert.True(plan.RemainingAmount < SmokeUtils.MinimumVentAmount);
    }

    [Fact]
    public void A_multivent_plan_ends_with_its_ventable_remainder()
    {
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(21, null, true, 8, 4);

        Assert.Equal(3, plan.CreatedParcelCount);
        Assert.Equal(8, plan.GetCreatedAmount(0));
        Assert.Equal(8, plan.GetCreatedAmount(1));
        Assert.Equal(5, plan.GetCreatedAmount(2));
        Assert.Equal(21, plan.AcceptedAmount);
    }

    [Fact]
    public void Calculating_a_plan_allocates_nothing()
    {
        SmokeEmissionPlan.Calculate(25, null, true, 8, 4);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        SmokeEmissionPlan plan = SmokeEmissionPlan.Calculate(25, null, true, 8, 4);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(plan.CreatedParcelCount > 0);
    }
}
