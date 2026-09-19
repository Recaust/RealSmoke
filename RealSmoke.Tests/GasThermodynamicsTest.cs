using RealSmoke;

namespace RealSmoke.Tests;

public class GasThermodynamicsTest
{
    private const float Tolerance = 0.01f;
    private const float AbsoluteZeroInCelsius = -273.15f;

    private readonly TestGas gas = new TestGas();

    [Fact]
    public void Transferring_gas_moves_it_out_of_the_supply_and_into_the_entity()
    {
        int releasable = 10;

        int transferred = gas.TransferGas(ref releasable, 100);

        Assert.Equal(10, transferred);
        Assert.Equal(10, gas.Amount);
        Assert.Equal(0, releasable);
    }

    [Fact]
    public void A_full_entity_leaves_the_remainder_in_the_supply_for_someone_else()
    {
        int releasable = EntityGasBase.MaxAmount + 20;

        int transferred = gas.TransferGas(ref releasable, 100);

        Assert.Equal(EntityGasBase.MaxAmount, transferred);
        Assert.Equal(EntityGasBase.MaxAmount, gas.Amount);
        Assert.Equal(20, releasable);
    }

    [Fact]
    public void Transferring_into_an_entity_already_full_moves_nothing()
    {
        int releasable = EntityGasBase.MaxAmount;
        gas.TransferGas(ref releasable, 100);
        releasable = 10;

        int transferred = gas.TransferGas(ref releasable, 100);

        Assert.Equal(0, transferred);
        Assert.Equal(10, releasable);
    }

    [Fact]
    public void A_transfer_limit_caps_what_moves_even_when_there_is_room_and_supply()
    {
        int releasable = 40;

        int transferred = gas.TransferGasLimited(ref releasable, 100, 5);

        Assert.Equal(5, transferred);
        Assert.Equal(5, gas.Amount);
        Assert.Equal(35, releasable);
    }

    [Fact]
    public void Gas_arrives_at_the_temperature_it_was_transferred_at()
    {
        int releasable = 10;

        gas.TransferGas(ref releasable, 250);

        Assert.Equal(250, gas.Temperature, Tolerance);
    }

    [Fact]
    public void Mixing_two_temperatures_weights_them_by_how_much_gas_arrived()
    {
        int hot = 10;
        int cold = 30;
        gas.TransferGas(ref hot, 400);

        gas.TransferGas(ref cold, 0);

        Assert.Equal(100, gas.Temperature, Tolerance);
    }

    [Fact]
    public void An_empty_entity_reports_a_temperature_rather_than_dividing_by_zero()
    {
        Assert.False(float.IsNaN(gas.Temperature));
        Assert.False(float.IsInfinity(gas.Temperature));
    }

    [Fact]
    public void A_temperature_of_not_a_number_is_refused_rather_than_stored()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 200);

        gas.Temperature = float.NaN;

        Assert.Equal(200, gas.Temperature, Tolerance);
    }

    [Fact]
    public void An_environment_temperature_of_not_a_number_is_refused_rather_than_stored()
    {
        gas.SetEnvironmentTemperature(15);

        gas.SetEnvironmentTemperature(float.NaN);

        Assert.Equal(15, gas.EnvironmentTemperature, Tolerance);
    }

    [Fact]
    public void Environmental_heating_moves_the_gas_toward_the_surrounding_temperature()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 300);
        gas.SetEnvironmentTemperature(20);

        gas.ApplyEnvironmentalHeatOrCold(5);

        Assert.InRange(gas.Temperature, 20, 300);
        Assert.True(gas.Temperature < 300, "the gas should have cooled toward its surroundings");
    }

    [Fact]
    public void Environmental_heating_never_overshoots_past_the_surrounding_temperature()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 300);
        gas.SetEnvironmentTemperature(20);

        gas.ApplyEnvironmentalHeatOrCold(10000);

        Assert.InRange(gas.Temperature, 20 - Tolerance, 300);
    }

    [Fact]
    public void Removing_gas_takes_its_heat_with_it_and_leaves_the_temperature_alone()
    {
        int releasable = 40;
        gas.TransferGas(ref releasable, 200);

        gas.RemoveGas(20);

        Assert.Equal(20, gas.Amount);
        Assert.Equal(200, gas.Temperature, Tolerance);
    }

    [Fact]
    public void Removing_more_gas_than_is_present_drains_it_to_the_floor_of_one_unit()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 200);

        gas.RemoveGas(500);

        Assert.Equal(1, gas.Amount);
        Assert.False(float.IsNaN(gas.Temperature));
    }

    [Fact]
    public void Warm_gas_holds_a_positive_amount_of_energy()
    {
        int releasable = 10;

        gas.TransferGas(ref releasable, 20);

        Assert.True(gas.Energy > 0,
            "energy is measured from absolute zero, so gas above it cannot hold a negative amount");
    }

    [Fact]
    public void Gas_at_absolute_zero_holds_no_energy()
    {
        int releasable = 10;

        gas.TransferGas(ref releasable, AbsoluteZeroInCelsius);

        Assert.Equal(0, gas.Energy, 0.01f);
    }

    [Fact]
    public void Colder_gas_holds_less_energy_than_warmer_gas_of_the_same_amount()
    {
        int warming = 10;
        gas.TransferGas(ref warming, 300);
        float warmEnergy = gas.Energy;
        TestGas colder = new TestGas();
        int cooling = 10;

        colder.TransferGas(ref cooling, 100);

        Assert.True(colder.Energy < warmEnergy);
        Assert.True(colder.Energy > 0);
    }

    [Fact]
    public void No_gas_ever_reports_a_temperature_below_absolute_zero()
    {
        Assert.True(gas.Temperature >= AbsoluteZeroInCelsius - Tolerance,
            "an untouched gas reported a temperature below absolute zero");

        int releasable = 10;
        gas.TransferGas(ref releasable, 200);
        gas.RemoveGas(500);

        Assert.True(gas.Temperature >= AbsoluteZeroInCelsius - Tolerance,
            "a drained gas reported a temperature below absolute zero");
    }

    [Fact]
    public void Compressed_gas_pushes_outward_rather_than_sucking_inward()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 200);

        gas.Compress(0.5f);

        Assert.True(gas.Pressure > 0, "compressed gas above absolute zero cannot be at negative pressure");
    }

    [Fact]
    public void Hotter_gas_in_the_same_space_is_under_more_pressure()
    {
        int warming = 10;
        gas.TransferGas(ref warming, 400);
        gas.Compress(0.5f);
        TestGas colder = new TestGas();
        int cooling = 10;
        colder.TransferGas(ref cooling, 20);
        colder.Compress(0.5f);

        Assert.True(gas.Pressure > colder.Pressure);
    }

    [Fact]
    public void Gas_left_room_to_fill_is_under_no_pressure_at_all()
    {
        int releasable = 10;
        gas.TransferGas(ref releasable, 200);

        Assert.Equal(0, gas.Pressure, Tolerance);

        gas.Compress(0.5f);
        gas.Decompress();

        Assert.Equal(0, gas.Pressure, Tolerance);
    }

    [Fact]
    public void Hot_gas_rises_and_cold_gas_sinks()
    {
        Assert.True(EntityGasBase.Buoyancy(200, 20, 1) > 0, "gas hotter than its surroundings rises");
        Assert.True(EntityGasBase.Buoyancy(-20, 20, 1) < 0, "gas colder than its surroundings sinks");
        Assert.Equal(0, EntityGasBase.Buoyancy(20, 20, 1), Tolerance);
    }

    [Fact]
    public void Denser_gas_of_the_same_heat_rises_more_slowly()
    {
        float light = EntityGasBase.Buoyancy(200, 20, 0.5f);
        float heavy = EntityGasBase.Buoyancy(200, 20, 2f);

        Assert.True(light > heavy, "the denser gas should be less buoyant");
    }

    [Fact]
    public void A_gas_declared_weightless_does_not_divide_by_zero()
    {
        float buoyancy = EntityGasBase.Buoyancy(200, 20, 0);

        Assert.False(float.IsNaN(buoyancy));
        Assert.False(float.IsInfinity(buoyancy));
    }

    private class TestGas : EntityGasBase
    {
        public override float Density => 1f;
        public override float SpecificHeat => 1f;

        public void SetEnvironmentTemperature(float temperature)
        {
            EnvironmentTemperature = temperature;
        }
    }
}
