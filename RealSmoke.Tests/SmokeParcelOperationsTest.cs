using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeParcelOperationsTest
{
    private const float Tolerance = 0.0001f;
    private const int CapacityShortfall = 4;
    private const int NearlyFullAmount = SmokeParcelLimits.MaximumAmount - CapacityShortfall;

    [Fact]
    public void Transfer_respects_parcel_capacity_and_leaves_the_unaccepted_amount_for_its_caller()
    {
        const int offeredAmount = CapacityShortfall + 6;
        SmokeParcelState target = CreateState(amount: NearlyFullAmount, energy: 100);

        SmokeParcelTransferResult result = SmokeParcelOperations.TransferInto(
            target, offeredAmount, temperature: 20, new SmokeContent(0.5f, 0.25f, 0.125f));

        Assert.Equal(CapacityShortfall, result.TransferredAmount);
        Assert.Equal(offeredAmount - CapacityShortfall, result.RemainingAmount);
        Assert.Equal(SmokeParcelLimits.MaximumAmount, result.State.Amount);
    }

    [Fact]
    public void Transfer_adds_thermal_energy_and_mixes_content_by_the_arriving_amount()
    {
        SmokeParcelState target = CreateState(amount: 10, energy: 1000, carbon: 1, moisture: 0, unburnt: 0);

        SmokeParcelTransferResult result = SmokeParcelOperations.TransferInto(
            target, offeredAmount: 10, temperature: 100, new SmokeContent(0, 1, 1));

        Assert.Equal(20, result.State.Amount);
        Assert.Equal(1000 + SmokeThermodynamics.Energy(100, 10), result.State.Energy, Tolerance);
        Assert.Equal(0.5f, result.State.CarbonContent, Tolerance);
        Assert.Equal(0.5f, result.State.MoistureContent, Tolerance);
        Assert.Equal(0.5f, result.State.UnburntContent, Tolerance);
    }

    [Fact]
    public void Environmental_cooling_moves_temperature_toward_the_parcel_environment()
    {
        SmokeParcelState state = CreateState(amount: 10, energy: SmokeThermodynamics.Energy(100, 10), environmentTemperature: 0);

        SmokeParcelState cooled = Cool(state, 10);

        float cooledTemperature = SmokeThermodynamics.UnguardedTemperature(cooled.Amount, cooled.Energy);
        Assert.InRange(cooledTemperature, 0.001f, 99.999f);
        Assert.Equal(state.EnvironmentTemperature, cooled.EnvironmentTemperature);
    }

    [Fact]
    public void Environmental_cooling_is_stable_when_a_step_is_split()
    {
        SmokeParcelState state = CreateState(amount: 10, energy: SmokeThermodynamics.Energy(80, 10), environmentTemperature: 10);

        SmokeParcelState oneStep = Cool(state, 1);
        SmokeParcelState splitStep = Cool(Cool(state, 0.5f), 0.5f);

        Assert.Equal(oneStep.Energy, splitStep.Energy, oneStep.Energy * Tolerance);
    }

    [Fact]
    public void Environmental_cooling_avoids_non_finite_energy_for_an_empty_or_invalid_parcel()
    {
        SmokeParcelState state = CreateState(amount: 0, energy: float.NaN, environmentTemperature: float.NaN);

        SmokeParcelState cooled = Cool(state, 1);

        Assert.True(float.IsFinite(cooled.Energy));
    }

    [Fact]
    public void Carbon_loss_moves_lost_carbon_into_unburnt_content_without_leaving_bounds()
    {
        SmokeParcelState state = CreateState(
            amount: 10,
            energy: SmokeThermodynamics.Energy(100, 10),
            carbon: 1,
            unburnt: 0.1f);

        SmokeParcelState updated = LoseCarbon(state, 1);

        Assert.InRange(updated.CarbonContent, 0, 1);
        Assert.True(updated.CarbonContent < state.CarbonContent);
        Assert.InRange(updated.UnburntContent, state.UnburntContent, 1);
    }

    [Fact]
    public void Carbon_loss_normalizes_invalid_content_and_temperature_inputs()
    {
        SmokeParcelState state = CreateState(
            amount: 0,
            energy: float.NaN,
            carbon: float.NaN,
            unburnt: float.NaN);

        SmokeParcelState updated = LoseCarbon(state, float.NaN);

        Assert.InRange(updated.CarbonContent, 0, 1);
        Assert.InRange(updated.UnburntContent, 0, 1);
    }

    [Fact]
    public void The_store_overloads_allocate_no_garbage()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(CreateState(amount: 10, energy: SmokeThermodynamics.Energy(100, 10), carbon: 1, unburnt: 0.1f), out _);
        SmokeParcelOperations.ApplyEnvironmentalHeatOrCold(store, 0, 1);
        SmokeParcelOperations.LoseCarbon(store, 0, 1);

        long allocatedBefore = System.GC.GetAllocatedBytesForCurrentThread();
        SmokeParcelOperations.ApplyEnvironmentalHeatOrCold(store, 0, 1);
        SmokeParcelOperations.LoseCarbon(store, 0, 1);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Merge_conserves_amount_energy_motion_and_composition()
    {
        SmokeParcelState target = CreateState(
            amount: 10,
            energy: 100,
            carbon: 1,
            moisture: 0,
            unburnt: 0,
            position: new FastVec3d(2, 4, 6),
            velocity: new FastVec3d(1, 2, 3),
            sourceBlockHeight: 8,
            highestBlockHeight: 9);
        SmokeParcelState incoming = CreateState(
            amount: 30,
            energy: 300,
            carbon: 0,
            moisture: 1,
            unburnt: 1,
            position: new FastVec3d(6, 8, 10),
            velocity: new FastVec3d(5, 6, 7),
            sourceBlockHeight: 3,
            highestBlockHeight: 12);

        bool merged = SmokeParcelOperations.TryMerge(target, incoming, out SmokeParcelState result);

        Assert.True(merged);
        Assert.Equal(40, result.Amount);
        Assert.Equal(400, result.Energy);
        Assert.Equal(5, result.Position.X, Tolerance);
        Assert.Equal(7, result.Position.Y, Tolerance);
        Assert.Equal(9, result.Position.Z, Tolerance);
        Assert.Equal(4, result.Velocity.X, Tolerance);
        Assert.Equal(5, result.Velocity.Y, Tolerance);
        Assert.Equal(6, result.Velocity.Z, Tolerance);
        Assert.Equal(0.25f, result.CarbonContent, Tolerance);
        Assert.Equal(0.75f, result.MoistureContent, Tolerance);
        Assert.Equal(0.75f, result.UnburntContent, Tolerance);
        Assert.Equal(3, result.SourceBlockHeight);
        Assert.Equal(12, result.HighestBlockHeightReached);
    }

    [Theory]
    [InlineData(12, 0)]
    [InlineData(0, 12)]
    public void A_merged_parcel_stays_out_of_the_wind_while_either_half_would_have(byte targetShelteredSteps,
        byte incomingShelteredSteps)
    {
        SmokeParcelState target = CreateState(amount: 10, energy: 100) with { WindShelteredSteps = targetShelteredSteps };
        SmokeParcelState incoming = CreateState(amount: 10, energy: 100) with { WindShelteredSteps = incomingShelteredSteps };

        Assert.True(SmokeParcelOperations.TryMerge(target, incoming, out SmokeParcelState result));

        Assert.Equal(12, result.WindShelteredSteps);
    }

    [Fact]
    public void Merge_rejects_an_over_capacity_or_invalid_parcel_without_changing_the_target()
    {
        SmokeParcelState target = CreateState(amount: NearlyFullAmount, energy: 100);
        SmokeParcelState overCapacity = CreateState(amount: CapacityShortfall + 1, energy: 10);
        SmokeParcelState invalid = CreateState(amount: float.NaN, energy: 10);

        Assert.False(SmokeParcelOperations.TryMerge(target, overCapacity, out SmokeParcelState rejectedCapacity));
        Assert.False(SmokeParcelOperations.TryMerge(target, invalid, out SmokeParcelState rejectedInvalid));
        Assert.Equal(target.Amount, rejectedCapacity.Amount);
        Assert.Equal(target.Energy, rejectedCapacity.Energy);
        Assert.Equal(target.Amount, rejectedInvalid.Amount);
        Assert.Equal(target.Energy, rejectedInvalid.Energy);
    }

    [Fact]
    public void Split_moves_a_requested_amount_with_proportional_energy_without_losing_composition()
    {
        SmokeParcelState source = CreateState(
            amount: 20,
            energy: 600,
            carbon: 0.2f,
            moisture: 0.4f,
            unburnt: 0.6f,
            position: new FastVec3d(1, 2, 3),
            velocity: new FastVec3d(4, 5, 6));
        FastVec3d destination = new FastVec3d(7, 8, 9);
        FastVec3d destinationVelocity = new FastVec3d(-1, 0, 1);

        bool split = SmokeParcelOperations.TrySplit(source, 5, destination, destinationVelocity, out SmokeParcelState remaining, out SmokeParcelState created);

        Assert.True(split);
        Assert.Equal(15, remaining.Amount);
        Assert.Equal(450, remaining.Energy, Tolerance);
        Assert.Equal(5, created.Amount);
        Assert.Equal(150, created.Energy, Tolerance);
        Assert.Equal(source.CarbonContent, created.CarbonContent, Tolerance);
        Assert.Equal(source.MoistureContent, created.MoistureContent, Tolerance);
        Assert.Equal(source.UnburntContent, created.UnburntContent, Tolerance);
        Assert.Equal(destination.X, created.Position.X, Tolerance);
        Assert.Equal(destinationVelocity.X, created.Velocity.X, Tolerance);
        Assert.Equal(source.Energy, remaining.Energy + created.Energy, Tolerance);
    }

    [Fact]
    public void Split_merge_and_transfer_carry_every_untouched_field_through_unchanged()
    {
        SmokeParcelState source = new SmokeParcelState(
            new FastVec3d(1, 2, 3), new FastVec3d(4, 5, 6), new FastVec3d(0, 1, 2), 20, 600, 0.2f, 0.4f, 0.6f,
            lifetime: 7, sourceBlockHeight: 8, highestBlockHeightReached: 9, isOutside: true, isSemiporous: true,
            environmentTemperature: 11, hasCollided: true, timeSinceDissipation: 12, timeSinceSpread: 13);

        SmokeParcelOperations.TrySplit(source, 5, new FastVec3d(7, 8, 9), new FastVec3d(), out SmokeParcelState remaining,
            out SmokeParcelState created);
        SmokeParcelOperations.TryMerge(remaining, created, out SmokeParcelState merged);
        SmokeParcelState transferred = SmokeParcelOperations.TransferInto(source, 4, 100, new SmokeContent(0, 0, 0)).State;

        Assert.Equal(source.Position, remaining.Position);
        Assert.Equal(source.Velocity, remaining.Velocity);
        Assert.Equal(source.PreviousPosition, remaining.PreviousPosition);
        Assert.Equal(new FastVec3d(7, 8, 9), created.PreviousPosition);
        Assert.False(created.HasCollided);
        Assert.True(merged.HasCollided);
        Assert.Equal(source.Position, transferred.Position);
        Assert.Equal(source.Velocity, transferred.Velocity);
        foreach (SmokeParcelState derived in new[] { remaining, created, merged, transferred })
        {
            Assert.Equal(source.Lifetime, derived.Lifetime);
            Assert.Equal(source.SourceBlockHeight, derived.SourceBlockHeight);
            Assert.Equal(source.HighestBlockHeightReached, derived.HighestBlockHeightReached);
            Assert.Equal(source.IsOutside, derived.IsOutside);
            Assert.Equal(source.IsSemiporous, derived.IsSemiporous);
            Assert.Equal(source.EnvironmentTemperature, derived.EnvironmentTemperature);
            Assert.Equal(source.TimeSinceDissipation, derived.TimeSinceDissipation);
            Assert.Equal(source.TimeSinceSpread, derived.TimeSinceSpread);
        }
    }

    [Fact]
    public void Split_rejects_invalid_or_nonpositive_amounts_without_changing_the_source()
    {
        SmokeParcelState source = CreateState(amount: 10, energy: 100);

        Assert.False(SmokeParcelOperations.TrySplit(source, 0, new FastVec3d(), new FastVec3d(), out SmokeParcelState zero, out _));
        Assert.False(SmokeParcelOperations.TrySplit(source, 11, new FastVec3d(), new FastVec3d(), out SmokeParcelState excessive, out _));
        Assert.Equal(source.Amount, zero.Amount);
        Assert.Equal(source.Energy, zero.Energy);
        Assert.Equal(source.Amount, excessive.Amount);
        Assert.Equal(source.Energy, excessive.Energy);
    }

    [Fact]
    public void Reduce_amount_scales_energy_proportionally_when_some_remains()
    {
        bool reduced = SmokeParcelOperations.TryReduceAmount(
            amount: 10, energy: 600, amountToRemove: 4, out float remainingAmount, out float remainingEnergy);

        Assert.True(reduced);
        Assert.Equal(6, remainingAmount);
        Assert.Equal(360, remainingEnergy, Tolerance);
    }

    [Fact]
    public void Reduce_amount_empties_the_parcel_when_the_removal_covers_or_exceeds_it()
    {
        bool reduced = SmokeParcelOperations.TryReduceAmount(
            amount: 10, energy: 600, amountToRemove: 10, out float remainingAmount, out float remainingEnergy);

        Assert.True(reduced);
        Assert.Equal(0, remainingAmount);
        Assert.Equal(0, remainingEnergy);
    }

    [Fact]
    public void Reduce_amount_rejects_a_nonpositive_or_nonfinite_starting_amount()
    {
        Assert.False(SmokeParcelOperations.TryReduceAmount(0, 100, 1, out _, out _));
        Assert.False(SmokeParcelOperations.TryReduceAmount(float.NaN, 100, 1, out _, out _));
        Assert.False(SmokeParcelOperations.TryReduceAmount(10, 100, 0, out _, out _));
    }

    private static SmokeParcelState CreateState(
        float amount,
        float energy,
        float carbon = 0,
        float moisture = 0,
        float unburnt = 0,
        float environmentTemperature = 0,
        FastVec3d position = default,
        FastVec3d velocity = default,
        float sourceBlockHeight = 0,
        int highestBlockHeight = 0)
    {
        return new SmokeParcelState(
            position, velocity, default, amount, energy, carbon, moisture, unburnt,
            0, sourceBlockHeight, highestBlockHeight, false, false,
            environmentTemperature);
    }

    private static SmokeParcelState Cool(SmokeParcelState state, float deltaTime)
    {
        return SingleParcelStore.Run(state,
            (store, denseIndex) => SmokeParcelOperations.ApplyEnvironmentalHeatOrCold(store, denseIndex, deltaTime));
    }

    private static SmokeParcelState LoseCarbon(SmokeParcelState state, float deltaTime)
    {
        return SingleParcelStore.Run(state,
            (store, denseIndex) => SmokeParcelOperations.LoseCarbon(store, denseIndex, deltaTime));
    }
}
