using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class SmokeParcelCommandsTest
{
    [Fact]
    public void Split_creates_a_new_parcel_and_updates_the_source_as_one_store_command()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        Assert.True(store.TryCreate(CreateState(amount: 20, energy: 600), out SmokeParcelHandle source));
        SmokeParcelCommands commands = new SmokeParcelCommands(store);

        bool split = commands.TrySplit(source, 5, new Vec3d(4, 5, 6), new Vec3d(1, 0, -1), out SmokeParcelHandle created);

        Assert.True(split);
        Assert.True(store.TryGet(source, out SmokeParcelState remaining));
        Assert.True(store.TryGet(created, out SmokeParcelState newParcel));
        Assert.Equal(15, remaining.Amount);
        Assert.Equal(450, remaining.Energy);
        Assert.Equal(5, newParcel.Amount);
        Assert.Equal(150, newParcel.Energy);
    }

    [Fact]
    public void Split_at_capacity_evicts_another_parcel_rather_than_its_own_source()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        Assert.True(store.TryCreate(CreateState(amount: 20, energy: 600), out SmokeParcelHandle source));
        Assert.True(store.TryCreate(CreateState(amount: 3, energy: 90), out SmokeParcelHandle bystander));
        SmokeParcelCommands commands = new SmokeParcelCommands(store);

        bool split = commands.TrySplit(source, 5, new Vec3d(), new Vec3d(), out SmokeParcelHandle created);

        Assert.True(split);
        Assert.False(store.Contains(bystander));
        Assert.True(store.TryGet(source, out SmokeParcelState remaining));
        Assert.Equal(15, remaining.Amount);
        Assert.True(store.TryGet(created, out SmokeParcelState moved));
        Assert.Equal(5, moved.Amount);
    }

    [Fact]
    public void Split_does_not_change_the_source_when_a_zero_limit_rejects_the_new_parcel()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        SmokeParcelState sourceState = CreateState(amount: 20, energy: 600);
        Assert.True(store.TryCreate(sourceState, out SmokeParcelHandle source));
        store.SetCapacityLimit(0);
        SmokeParcelCommands commands = new SmokeParcelCommands(store);

        bool split = commands.TrySplit(source, 5, new Vec3d(), new Vec3d(), out SmokeParcelHandle created);

        Assert.False(split);
        Assert.Equal(SmokeParcelHandle.Invalid, created);
        Assert.True(store.TryGet(source, out SmokeParcelState unchanged));
        Assert.Equal(sourceState.Amount, unchanged.Amount);
        Assert.Equal(sourceState.Energy, unchanged.Energy);
    }

    [Fact]
    public void Merge_updates_the_surviving_parcel_and_removes_the_consumed_handle()
    {
        SmokeParcelStore store = new SmokeParcelStore(2);
        Assert.True(store.TryCreate(CreateState(amount: 10, energy: 100), out SmokeParcelHandle target));
        Assert.True(store.TryCreate(CreateState(amount: 20, energy: 200), out SmokeParcelHandle incoming));
        SmokeParcelCommands commands = new SmokeParcelCommands(store);
        store.TryGet(target, out SmokeParcelState targetState);
        store.TryGet(incoming, out SmokeParcelState incomingState);

        bool merged = commands.TryMerge(target, incoming, targetState, incomingState);

        Assert.True(merged);
        Assert.True(store.TryGet(target, out SmokeParcelState result));
        Assert.Equal(30, result.Amount);
        Assert.Equal(300, result.Energy);
        Assert.False(store.Contains(incoming));
    }

    [Fact]
    public void Transfer_updates_only_the_target_and_reports_the_unaccepted_amount()
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        Assert.True(store.TryCreate(CreateState(amount: 60, energy: 100), out SmokeParcelHandle target));
        SmokeParcelCommands commands = new SmokeParcelCommands(store);

        bool transferred = commands.TryTransferInto(
            target,
            offeredAmount: 10,
            temperature: 20,
            new SmokeContent(1, 0, 0),
            out int transferredAmount,
            out int remainingAmount);

        Assert.True(transferred);
        Assert.Equal(4, transferredAmount);
        Assert.Equal(6, remainingAmount);
        Assert.True(store.TryGet(target, out SmokeParcelState result));
        Assert.Equal(64, result.Amount);
    }

    private static SmokeParcelState CreateState(float amount, float energy)
    {
        return new SmokeParcelState(
            new Vec3d(), new Vec3d(), new Vec3d(), amount, energy, 0, 0, 0, 0, 0, 0, false, false);
    }
}
