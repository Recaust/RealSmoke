using System;
using RealSmoke;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class SmokeConfigReflectionTest
{
    private const int ReadCount = 100;

    private sealed class Target
    {
        public bool Active { get; set; } = true;
        public float Temperature = 325.5f;
        public int Fuel = 3;
        private bool IsBurning() => Active && Fuel > 0;
        private void KillFire(bool useFuel) => Fuel = useFuel ? Fuel - 1 : 0;
    }

    private sealed class FirstCompiledConfig
    {
    }

    private sealed class SecondCompiledConfig
    {
    }

    [Fact]
    public void Reflection_getters_read_properties_fields_and_methods_then_observe_changes()
    {
        Target target = new Target();
        Func<bool> active = ReflectionHelper.CreateGetter<bool>(target, "Active");
        Func<bool> burning = ReflectionHelper.CreateGetter<bool>(target, "IsBurning");
        Func<float> temperature = ReflectionHelper.CreateGetter<float>(target, "Temperature");
        Func<int> fuel = ReflectionHelper.CreateGetter<int>(target, "Fuel");

        Assert.True(active());
        Assert.True(burning());
        Assert.Equal(325.5f, temperature());
        Assert.Equal(3, fuel());

        target.Active = false;
        Assert.False(active());
        Assert.False(burning());
        ReflectionHelper.GetMethod(target, "KillFire", new[] { typeof(bool) }).Invoke(target, new object[] { false });
        Assert.Equal(0, fuel());
    }

    [Theory]
    [InlineData("Active")]
    [InlineData("IsBurning")]
    public void A_warmed_bool_getter_allocates_nothing_per_read(string member)
    {
        AssertReadsAllocateNothing(ReflectionHelper.CreateGetter<bool>(new Target(), member));
    }

    [Fact]
    public void Warmed_field_getters_allocate_nothing_per_read()
    {
        Target target = new Target();

        AssertReadsAllocateNothing(ReflectionHelper.CreateGetter<float>(target, "Temperature"));
        AssertReadsAllocateNothing(ReflectionHelper.CreateGetter<int>(target, "Fuel"));
    }

    [Fact]
    public void Getters_for_two_targets_of_one_type_read_their_own_target()
    {
        Target first = new Target { Fuel = 1 };
        Target second = new Target { Fuel = 2 };

        Assert.Equal(1, ReflectionHelper.CreateGetter<int>(first, "Fuel")());
        Assert.Equal(2, ReflectionHelper.CreateGetter<int>(second, "Fuel")());
    }

    private static void AssertReadsAllocateNothing<T>(Func<T> getter)
    {
        getter();

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int read = 0; read < ReadCount; read++) getter();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Missing_or_wrongly_typed_members_do_not_create_getters()
    {
        Target target = new Target();

        Assert.Null(ReflectionHelper.CreateGetter<bool>(target, "Missing"));
        Assert.Null(ReflectionHelper.CreateGetter<float>(target, "Fuel"));
        Assert.Null(ReflectionHelper.CreateGetter<int>(target, "Active"));
        Assert.Null(ReflectionHelper.CreateGetter<int>(null, "Fuel"));
        Assert.Null(ReflectionHelper.CreateGetter<int>(target, null));
        Assert.Null(ReflectionHelper.GetMethod(target, "KillFire", Type.EmptyTypes));
    }

    [Fact]
    public void A_block_with_no_lit_member_named_is_always_lit()
    {
        Assert.True(BlockStatePredicate.Create(new Target(), null)());
        Assert.True(BlockStatePredicate.Create(new Target(), "")());
    }

    [Fact]
    public void A_lit_predicate_follows_the_member_it_names()
    {
        Target target = new Target();
        Func<bool> isLit = BlockStatePredicate.Create(target, "IsBurning");

        Assert.True(isLit());
        target.Fuel = 0;
        Assert.False(isLit());
    }

    [Fact]
    public void A_lit_predicate_naming_a_missing_member_is_absent_rather_than_thrown()
    {
        Assert.Null(BlockStatePredicate.Create(new Target(), "Missing"));
        Assert.Null(BlockStatePredicate.Create(null, "IsBurning"));
    }

    [Fact]
    public void Config_cache_reuses_one_compiled_config_for_a_block_code()
    {
        int compilations = 0;
        string key = Guid.NewGuid().ToString();
        Func<FirstCompiledConfig> compile = () =>
        {
            compilations++;
            return new FirstCompiledConfig();
        };

        FirstCompiledConfig first = ConfigCache<FirstCompiledConfig>.GetOrCreate(key, compile);
        FirstCompiledConfig second = ConfigCache<FirstCompiledConfig>.GetOrCreate(key, compile);

        Assert.Same(first, second);
        Assert.Equal(1, compilations);
    }

    [Fact]
    public void One_block_code_can_carry_both_an_emitter_and_a_pump_config()
    {
        string key = Guid.NewGuid().ToString();

        ConfigCache<FirstCompiledConfig>.GetOrCreate(key, () => new FirstCompiledConfig());

        Assert.NotNull(ConfigCache<SecondCompiledConfig>.GetOrCreate(key, () => new SecondCompiledConfig()));
    }

    [Theory]
    [InlineData(1300f, 383)]
    [InlineData(600f, 150)]
    [InlineData(0f, 150)]
    [InlineData(-400f, 150)]
    public void Block_temperature_maps_to_a_smoke_temperature_no_cooler_than_the_minimum(
        float blockTemperature, int expectedSmokeTemperature)
    {
        Assert.Equal(expectedSmokeTemperature, SmokeEmitterConfigurator.SmokeTemperature(blockTemperature));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void A_non_finite_block_temperature_yields_the_minimum_smoke_temperature(float blockTemperature)
    {
        Assert.Equal(SmokeEmitterConfigurator.SmokeTemperature(0), SmokeEmitterConfigurator.SmokeTemperature(blockTemperature));
    }

    [Fact]
    public void A_number_getter_reads_float_and_int_members_as_floats()
    {
        Target target = new Target();

        Assert.Equal(325.5f, ReflectionHelper.CreateNumberGetter(target, "Temperature")());
        Assert.Equal(3f, ReflectionHelper.CreateNumberGetter(target, "Fuel")());
    }

    [Theory]
    [InlineData("Active")]
    [InlineData("Missing")]
    [InlineData(null)]
    public void A_number_getter_is_absent_for_a_member_that_is_not_a_number(string member)
    {
        Assert.Null(ReflectionHelper.CreateNumberGetter(new Target(), member));
    }

    [Fact]
    public void A_number_getter_is_found_on_the_first_target_that_has_the_member()
    {
        Target first = new Target { Fuel = 7 };
        Target second = new Target { Fuel = 9 };

        Func<float> FuelOnFirst(params object[] targets) =>
            ReflectionHelper.FirstGetter(targets, target => ReflectionHelper.CreateNumberGetter(target, "Fuel"));

        Assert.Equal(7f, FuelOnFirst("no members", first, second)());
        Assert.Null(FuelOnFirst("no members"));
    }
}
