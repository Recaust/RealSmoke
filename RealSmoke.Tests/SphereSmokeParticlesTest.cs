using System;
using Vintagestory.API.MathTools;
using RealSmoke;
using RealSmoke.Smoke;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SphereEvolutionTest
{
    private const float Tolerance = 0.01f;
    private const float Peak = 180f;

    // [Fact]
    // public void A_sphere_fades_up_from_nothing_and_back_down_so_it_never_pops_in_or_out()
    // {
    //     Assert.Equal(0f, SphereParticleMotion.OpacityAt(Peak, 0f), Tolerance);
    //     Assert.Equal(Peak, SphereParticleMotion.OpacityAt(Peak, 0.5f), Tolerance);
    //     Assert.Equal(0f, SphereParticleMotion.OpacityAt(Peak, 1f), Tolerance);
    // }

    // A sine over the whole life touches its peak for an instant and averages 2/pi of it, which is
    // why a particle tuned to a given opacity never renders anywhere near that opacity.
    // [Fact]
    // public void A_sphere_holds_its_peak_opacity_for_most_of_its_life_rather_than_touching_it_once()
    // {
    //     float held = 0;
    //
    //     for (int sample = 0; sample <= 100; sample++)
    //     {
    //         if (SphereParticleMotion.OpacityAt(Peak, sample / 100f) >= Peak * 0.99f) held++;
    //     }
    //
    //     Assert.True(held >= 60, $"a sphere sat at full opacity for only {held} of 101 samples");
    // }

    [Fact]
    public void Opacity_stays_inside_the_byte_the_renderer_reads_it_as()
    {
        foreach (float age in new[] { -1f, 0f, 0.25f, 0.5f, 0.99f, 1f, 2f, 100f })
        {
            Assert.InRange(SphereParticleMotion.OpacityAt(Peak, age), 0f, 255f);
        }
    }

    // [Fact]
    // public void An_absurd_peak_opacity_is_still_clamped_to_something_drawable()
    // {
    //     Assert.InRange(SphereParticleMotion.OpacityAt(100000f, 0.5f), 0f, 255f);
    //     Assert.InRange(SphereParticleMotion.OpacityAt(-5f, 0.5f), 0f, 255f);
    // }

    [Fact]
    public void A_nonsensical_age_never_reaches_the_renderer_as_NaN()
    {
        Assert.False(float.IsNaN(SphereParticleMotion.OpacityAt(Peak, float.NaN)));
        Assert.False(float.IsNaN(SphereParticleMotion.OpacityAt(float.NaN, 0.5f)));
    }

    [Fact]
    public void A_sphere_with_no_lifespan_ages_out_instead_of_dividing_by_zero()
    {
        Assert.Equal(1f, SphereParticleMotion.AgeFraction(secondsAlive: 0.5f, lifeLength: 0f));
        Assert.Equal(1f, SphereParticleMotion.AgeFraction(secondsAlive: 0f, lifeLength: 0f));
        Assert.Equal(1f, SphereParticleMotion.AgeFraction(secondsAlive: 1f, lifeLength: float.NaN));
    }

    [Fact]
    public void A_sphere_ages_from_nothing_at_birth_to_one_at_the_end_of_its_life()
    {
        Assert.Equal(0f, SphereParticleMotion.AgeFraction(0f, 2f), Tolerance);
        Assert.Equal(0.5f, SphereParticleMotion.AgeFraction(1f, 2f), Tolerance);
        Assert.Equal(1f, SphereParticleMotion.AgeFraction(2f, 2f), Tolerance);
    }

    [Fact]
    public void A_sphere_that_outlived_its_lifespan_never_reports_an_age_past_the_end()
    {
        Assert.Equal(1f, SphereParticleMotion.AgeFraction(50f, 2f));
        Assert.Equal(0f, SphereParticleMotion.AgeFraction(-5f, 2f));
    }

    [Fact]
    public void A_sphere_only_ever_grows_as_it_ages_so_a_plume_widens_rather_than_pulses()
    {
        float previous = SphereParticleMotion.RadiusAt(0.3f, growthRate: 1.2f, secondsAlive: 0f);

        for (float age = 0.1f; age <= 1f; age += 0.1f)
        {
            float now = SphereParticleMotion.RadiusAt(0.3f, growthRate: 1.2f, secondsAlive: age);
            Assert.True(now >= previous, "a sphere shrank at age " + age);
            previous = now;
        }
    }

    [Fact]
    public void A_sphere_is_never_born_with_no_size_whatever_it_is_asked_for()
    {
        Assert.True(SphereParticleMotion.RadiusAt(0f, 0f, 0f) > 0);
        Assert.True(SphereParticleMotion.RadiusAt(-3f, -3f, 0.5f) > 0);
        Assert.True(SphereParticleMotion.RadiusAt(float.NaN, float.NaN, 0.5f) > 0);
    }

    [Fact]
    public void A_sphere_stops_growing_at_extreme_size_requests()
    {
        float oversized = SphereParticleMotion.RadiusAt(5f, 50f, 1f);
        float evenLarger = SphereParticleMotion.RadiusAt(500f, 500f, 1f);

        Assert.True(float.IsFinite(oversized) && oversized > 0f);
        Assert.Equal(oversized, evenLarger);
    }
}

public class SphereSmokeVarianceTest
{
    [Fact]
    public void A_varied_value_stays_within_the_spread_it_was_given()
    {
        for (int roll = 0; roll <= 100; roll++)
        {
            float varied = SphereSmokeParticles.Vary(baseValue: 10f, variance: 2f, roll: roll / 100.0);
            Assert.InRange(varied, 8f, 12f);
        }
    }

    [Fact]
    public void A_variance_wider_than_the_value_never_produces_something_negative()
    {
        for (int roll = 0; roll <= 100; roll++)
        {
            Assert.True(SphereSmokeParticles.Vary(baseValue: 1f, variance: 10f, roll: roll / 100.0) >= 0);
        }
    }

    [Fact]
    public void A_broken_roll_or_variance_hands_back_the_value_unchanged_rather_than_NaN()
    {
        Assert.Equal(10f, SphereSmokeParticles.Vary(10f, float.NaN, 0.5));
        Assert.Equal(10f, SphereSmokeParticles.Vary(10f, 2f, double.NaN));
        Assert.Equal(0f, SphereSmokeParticles.Vary(float.NaN, 2f, 0.5));
    }

    [Fact]
    public void The_middle_of_the_range_is_the_value_itself()
    {
        Assert.Equal(10f, SphereSmokeParticles.Vary(10f, 4f, roll: 0.5), 0.001f);
    }
}

internal static class SmokeParcels
{
    public const float Ambient = 20f;

    public static SmokeParcelReplica Parcel(float amount = 32f, float temperature = 40f, float carbon = 0.5f,
        float moisture = 0.2f, float unburnt = 0.2f, int climb = 5, bool outside = true, bool semiporous = false,
        float environment = Ambient)
    {
        const float SourceHeight = 5f;
        return new SmokeParcelReplica(4, 5, 6, 0, 0, 0, amount, SmokeThermodynamics.Energy(temperature, amount),
            carbon, moisture, unburnt, outside, environment, SourceHeight, (int)SourceHeight + climb, semiporous);
    }

    public static SphereParticlePlan Plan(SmokeParcelReplica parcel)
    {
        return SphereSmokeParticles.PlanSpheres(parcel);
    }

    public static readonly float[] Nonsense =
        { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -5f, 0f, -273.15f, 1e9f };
}

public class SmokeParcelAppearanceTest
{
    [Fact]
    public void Water_vapor_too_hot_to_condense_is_invisible_while_cooled_steam_is_not()
    {
        SmokeParcelAppearance hot = Appear(SmokeParcels.Parcel(temperature: 250f, carbon: 0f, moisture: 1f, unburnt: 0f));
        SmokeParcelAppearance warm = Appear(SmokeParcels.Parcel(temperature: 150f, carbon: 0f, moisture: 1f, unburnt: 0f));
        SmokeParcelAppearance cool = Appear(SmokeParcels.Parcel(temperature: 40f, carbon: 0f, moisture: 1f, unburnt: 0f));

        Assert.Equal(0f, hot.SteamMatter);
        Assert.True(warm.SteamMatter > 0f);
        Assert.True(cool.SteamMatter > warm.SteamMatter);
    }

    [Fact]
    public void Sootier_smoke_is_darker_than_cleaner_smoke()
    {
        SmokeParcelAppearance sooty = Appear(SmokeParcels.Parcel(carbon: 0.9f, unburnt: 0.1f));
        SmokeParcelAppearance clean = Appear(SmokeParcels.Parcel(carbon: 0.1f, unburnt: 0.1f));

        Assert.True(sooty.TarShare < clean.TarShare);
        Assert.True(sooty.PersistentMatter > clean.PersistentMatter);
    }

    [Fact]
    public void Clear_gas_carries_nothing_to_see()
    {
        SmokeParcelAppearance clear = Appear(SmokeParcels.Parcel(carbon: 0f, moisture: 0f, unburnt: 0f));

        Assert.Equal(0f, clear.PersistentMatter);
        Assert.Equal(0f, clear.SteamMatter);
    }

    [Fact]
    public void Steam_evaporates_sooner_in_warm_air_than_in_cold()
    {
        float warm = Appear(SmokeParcels.Parcel(environment: 35f)).SteamEvaporationSeconds;
        float cold = Appear(SmokeParcels.Parcel(environment: 0f)).SteamEvaporationSeconds;

        Assert.True(warm < cold);
    }

    [Fact]
    public void Hot_gas_takes_up_more_room_than_the_same_amount_cooled()
    {
        Assert.True(Appear(SmokeParcels.Parcel(temperature: 300f)).Volume > Appear(SmokeParcels.Parcel(temperature: 30f)).Volume);
    }

    [Fact]
    public void A_nonsense_parcel_is_still_described_with_finite_non_negative_values()
    {
        foreach (float value in SmokeParcels.Nonsense)
        {
            AssertDescribable(Appear(new SmokeParcelReplica(0, 0, 0, 0, 0, 0, value, value, value, value, value,
                true, value, value, 0, false)));
            AssertDescribable(Appear(SmokeParcels.Parcel(environment: value)));
            AssertDescribable(Appear(SmokeParcels.Parcel(temperature: value)));
        }
    }

    private static void AssertDescribable(SmokeParcelAppearance appearance)
    {
        Assert.True(float.IsFinite(appearance.Volume) && appearance.Volume >= 0f);
        Assert.True(float.IsFinite(appearance.PersistentMatter) && appearance.PersistentMatter >= 0f);
        Assert.True(float.IsFinite(appearance.SteamMatter) && appearance.SteamMatter >= 0f);
        Assert.True(float.IsFinite(appearance.SteamEvaporationSeconds) && appearance.SteamEvaporationSeconds > 0f);
    }

    private static SmokeParcelAppearance Appear(SmokeParcelReplica parcel)
    {
        return SphereSmokeParticles.Appear(parcel);
    }
}

public class SphereParticlePlanTest
{
    [Fact]
    public void Particles_high_in_the_plume_start_wider_than_particles_at_the_fire()
    {
        Assert.True(SmokeParcels.Plan(SmokeParcels.Parcel(climb: 10)).StartRadius
                    > SmokeParcels.Plan(SmokeParcels.Parcel(climb: 0)).StartRadius);
    }

    [Fact]
    public void The_same_smoke_high_in_the_plume_is_drawn_with_fewer_larger_particles()
    {
        SphereParticlePlan low = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 64f, temperature: 300f, climb: 0));
        SphereParticlePlan high = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 64f, temperature: 300f, climb: 10));

        Assert.True(high.Count < low.Count, $"{high.Count} particles high up against {low.Count} at the fire");
    }

    [Fact]
    public void Faint_smoke_is_drawn_with_fewer_particles_than_dense_smoke_of_the_same_volume()
    {
        SphereParticlePlan faint = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 8f, temperature: 300f, climb: 0,
            carbon: 0.02f, moisture: 0f, unburnt: 0f));
        SphereParticlePlan dense = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 8f, temperature: 300f, climb: 0,
            carbon: 0.8f, moisture: 0f, unburnt: 0.1f));

        Assert.True(faint.Count < dense.Count, $"{faint.Count} faint particles against {dense.Count} dense");
    }

    [Fact]
    public void Even_a_parcel_with_nothing_visible_in_it_plans_one_particle()
    {
        Assert.Equal(1, SmokeParcels.Plan(SmokeParcels.Parcel(amount: 0f)).Count);
        Assert.Equal(1, SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 150f, carbon: 0f, moisture: 1f, unburnt: 0f)).Count);
    }

    [Fact]
    public void Ordinary_smoke_always_spawns_at_least_one_particle()
    {
        for (int climb = 0; climb <= 30; climb += 5)
        {
            Assert.True(SmokeParcels.Plan(SmokeParcels.Parcel(climb: climb)).Count >= 1, $"no particle at climb {climb}");
        }
    }

    [Fact]
    public void Thin_smoke_from_a_clean_burn_still_shows_as_a_smaller_denser_wisp()
    {
        SmokeParcelReplica thinParcel = SmokeParcels.Parcel(amount: 3f, temperature: 1300f, climb: 5,
            carbon: 0.18f, moisture: 0f, unburnt: 0f);
        SphereParticlePlan thin = SmokeParcels.Plan(thinParcel);
        SphereParticlePlan dense = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 32f, temperature: 1300f, climb: 5,
            carbon: 0.7f, moisture: 0f, unburnt: 0.2f));

        Assert.True(thin.Count >= 1, "thin smoke vanished instead of drawing a wisp");
        Assert.True(thin.StartRadius < dense.StartRadius);
        float spreadPlumeWide = SphereSmokeParticles.DepthPerSphere(
            SphereSmokeParticles.Appear(thinParcel).PersistentMatter, 1, dense.StartRadius);
        Assert.True(thin.PersistentDepth > spreadPlumeWide, "the wisp is no denser than a plume-wide particle would be");
    }

    [Fact]
    public void Smoke_too_thin_to_see_even_as_a_wisp_still_plans_one_particle()
    {
        Assert.Equal(1, SmokeParcels.Plan(SmokeParcels.Parcel(amount: 0.05f, carbon: 0.01f, moisture: 0f, unburnt: 0f)).Count);
    }

    [Fact]
    public void A_parcel_never_asks_for_more_particles_than_the_system_takes_in_one_release()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 1e9f, temperature: 900f));

        Assert.InRange(plan.Count, 1, SphereSmokeParticles.MaximumSpheresPerTick);
    }

    [Fact]
    public void Splitting_smoke_into_more_particles_leaves_the_matter_along_a_line_of_sight_unchanged()
    {
        const float Matter = 12f;

        foreach (float radius in new[] { 0.2f, 0.8f })
        {
            float single = SphereSmokeParticles.DepthPerSphere(Matter, 1, radius) * radius * radius;
            foreach (int count in new[] { 4, 24 })
            {
                float split = SphereSmokeParticles.DepthPerSphere(Matter, count, radius) * count * radius * radius;
                Assert.Equal(single, split, 0.0001f);
            }
        }
    }

    [Fact]
    public void Smoke_seeping_through_a_porous_block_rises_and_spreads_less_than_open_smoke()
    {
        SphereParticlePlan open = SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 200f));
        SphereParticlePlan porous = SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 200f, semiporous: true));

        Assert.True(porous.Buoyancy < open.Buoyancy);
        Assert.True(porous.GrowthRate < open.GrowthRate);
    }

    [Fact]
    public void A_nonsense_parcel_still_plans_particles_the_renderer_can_draw()
    {
        foreach (float value in SmokeParcels.Nonsense)
        {
            AssertDrawable(SmokeParcels.Plan(new SmokeParcelReplica(0, 0, 0, value, value, value, value, value,
                value, value, value, false, value, value, int.MinValue, true)));
            AssertDrawable(SmokeParcels.Plan(SmokeParcels.Parcel(temperature: value)));
        }
    }

    private static void AssertDrawable(SphereParticlePlan plan)
    {
        Assert.InRange(plan.Count, 1, SphereSmokeParticles.MaximumSpheresPerTick);
        Assert.InRange(plan.StartRadius, SphereParticleMotion.SmallestVisibleRadius, SphereParticleMotion.MaximumRadius);
        Assert.True(float.IsFinite(plan.PersistentDepth) && plan.PersistentDepth >= 0f);
        Assert.True(float.IsFinite(plan.SteamDepth) && plan.SteamDepth >= 0f);
        Assert.True(float.IsFinite(plan.GrowthRate) && plan.GrowthRate >= 0f);
        Assert.True(float.IsFinite(plan.LifeLength) && plan.LifeLength > 0f);
        Assert.True(float.IsFinite(plan.Buoyancy));
        Assert.True(float.IsFinite(plan.VelocityX) && float.IsFinite(plan.VelocityY) && float.IsFinite(plan.VelocityZ));
        Assert.InRange(plan.ContentLayer, 0, Enum.GetValues<SmokeNoiseLayer>().Length - 1);
    }
}

public class SphereParticleLifeTest
{
    private const float StartRadius = 0.4f;
    private const float Growth = 0.2f;
    private const float Evaporation = 2f;

    [Fact]
    public void A_denser_particle_stays_visible_longer_as_it_spreads()
    {
        Assert.True(Life(persistent: 0.1f) < Life(persistent: 0.3f));
    }

    [Fact]
    public void No_particle_outlives_the_longest_life_the_pool_allows()
    {
        Assert.True(Life(persistent: 1e9f, steam: 1e9f) <= SphereSmokeParticles.MaximumParticleSeconds);
    }

    [Fact]
    public void A_particle_that_cannot_spread_never_thins_so_lives_its_longest()
    {
        Assert.Equal(SphereSmokeParticles.MaximumParticleSeconds,
            SphereSmokeParticles.LifeFromVisibility(1f, 0f, StartRadius, growthRate: 0f, Evaporation));
    }

    [Fact]
    public void Steam_that_evaporates_dies_before_soot_of_the_same_depth()
    {
        Assert.True(Life(steam: 1f) < Life(persistent: 1f));
    }

    [Fact]
    public void A_nonsense_particle_still_lives_a_finite_positive_time()
    {
        foreach (float value in SmokeParcels.Nonsense)
        {
            float life = SphereSmokeParticles.LifeFromVisibility(value, value, value, value, value);
            Assert.True(float.IsFinite(life) && life > 0f, $"life {life} from {value}");
        }
    }

    [Fact]
    public void A_faint_particle_grows_slowly_enough_to_live_the_minimum()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 0.2f, temperature: 40f,
            carbon: 0f, moisture: 0.8f, unburnt: 0.15f, climb: 10));

        Assert.True(plan.LifeLength >= 4f);
        Assert.True(plan.GrowthRate < SphereSmokeParticles.GrowthRateFor(plan.VelocityY, outside: true));
    }

    [Fact]
    public void A_dense_particle_keeps_its_planned_growth()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel());

        Assert.Equal(SphereSmokeParticles.GrowthRateFor(plan.VelocityY, outside: true), plan.GrowthRate);
    }

    [Fact]
    public void Growth_is_only_reduced_when_a_particle_would_die_before_the_minimum()
    {
        Assert.Equal(0.2f, SphereSmokeParticles.GrowthForMinimumLife(1f, 0f, 0.4f, 0.2f, 2f));

        float reduced = SphereSmokeParticles.GrowthForMinimumLife(0.3f, 0f, 0.2f, 0.3f, 2f);
        Assert.True(reduced > 0f && reduced < 0.3f);

        Assert.Equal(0f, SphereSmokeParticles.GrowthForMinimumLife(0.01f, 0.01f, 0.4f, 0.3f, 0.1f));
    }

    [Fact]
    public void Nonsense_growth_inputs_stay_finite_and_non_negative()
    {
        foreach (float value in SmokeParcels.Nonsense)
        {
            float growth = SphereSmokeParticles.GrowthForMinimumLife(value, value, value, value, value);
            Assert.True(float.IsFinite(growth) && growth >= 0f, $"growth {growth} from {value}");
        }
    }

    private static float Life(float persistent = 0f, float steam = 0f)
    {
        return SphereSmokeParticles.LifeFromVisibility(persistent, steam, StartRadius, Growth, Evaporation);
    }
}

public class SphereDilutionTest
{
    private const float StartRadius = 0.4f;
    private const float Depth = 2f;

    [Fact]
    public void A_particle_thins_as_it_spreads()
    {
        float previous = SphereParticleMotion.OpticalDepth(Depth, 0f, StartRadius, StartRadius);
        for (float radius = 0.5f; radius <= 1.6f; radius += 0.1f)
        {
            float now = SphereParticleMotion.OpticalDepth(Depth, 0f, StartRadius, radius);
            Assert.True(now < previous, $"no thinner at radius {radius}");
            previous = now;
        }
    }

    [Fact]
    public void A_particle_that_has_not_spread_is_as_dense_as_it_was_released()
    {
        Assert.Equal(Depth, SphereParticleMotion.OpticalDepth(Depth, 0f, StartRadius, StartRadius), 0.0001f);
    }

    [Fact]
    public void Steam_evaporates_over_time_and_faster_when_it_evaporates_sooner()
    {
        Assert.Equal(1f, SphereParticleMotion.SteamRemaining(0f, 2f));
        Assert.True(SphereParticleMotion.SteamRemaining(2f, 2f) < SphereParticleMotion.SteamRemaining(1f, 2f));
        Assert.True(SphereParticleMotion.SteamRemaining(1f, 1f) < SphereParticleMotion.SteamRemaining(1f, 3f));
    }

    [Fact]
    public void Denser_smoke_is_more_opaque_but_never_past_the_byte_the_buffer_holds()
    {
        float previous = 0f;
        foreach (float depth in new[] { 0.1f, 0.5f, 2f, 10f })
        {
            float now = SphereParticleMotion.OpacityAt(depth, 0.5f);
            Assert.True(now > previous);
            previous = now;
        }

        Assert.InRange(SphereParticleMotion.OpacityAt(1e9f, 0.5f), 0f, 255f);
    }

    [Fact]
    public void A_particle_that_does_not_spread_holds_its_opacity_between_fading_in_and_out()
    {
        Assert.Equal(SphereParticleMotion.OpacityAt(Depth, 0.3f), SphereParticleMotion.OpacityAt(Depth, 0.7f));
    }

    [Fact]
    public void A_particle_neither_pops_in_at_birth_nor_out_at_death()
    {
        Assert.Equal(0f, SphereParticleMotion.OpacityAt(Depth, 0f));
        Assert.Equal(0f, SphereParticleMotion.OpacityAt(Depth, 1f));
    }

    [Fact]
    public void A_particle_appears_at_two_percent_and_stays_until_it_drops_below_one()
    {
        Assert.False(SphereParticleMotion.ShouldDraw(wasDrawn: false, opacity: 5f));
        Assert.True(SphereParticleMotion.ShouldDraw(wasDrawn: false, opacity: 6f));
        Assert.True(SphereParticleMotion.ShouldDraw(wasDrawn: true, opacity: 4f));
        Assert.False(SphereParticleMotion.ShouldDraw(wasDrawn: true, opacity: 2f));
        Assert.False(SphereParticleMotion.ShouldDraw(wasDrawn: true, opacity: float.NaN));
    }

    [Fact]
    public void A_drawn_particle_never_renders_below_the_visible_floor()
    {
        Assert.Equal((byte)0, SphereParticleMotion.DrawnAlpha(drawn: false, opacity: 200f));
        Assert.Equal(SphereParticleMotion.MinimumDrawnAlpha,
            SphereParticleMotion.DrawnAlpha(drawn: true, opacity: 1f));
        Assert.Equal((byte)100, SphereParticleMotion.DrawnAlpha(drawn: true, opacity: 100f));
        Assert.Equal((byte)255, SphereParticleMotion.DrawnAlpha(drawn: true, opacity: 1000f));
    }

    [Fact]
    public void Pure_soot_shows_no_pale_regions_while_pure_steam_or_tar_is_pale_throughout()
    {
        Assert.Equal(0f, SphereParticleMotion.PaleShare(1f, tarShare: 0f, remainingSteamDepth: 0f));
        Assert.Equal(1f, SphereParticleMotion.PaleShare(1f, tarShare: 1f, remainingSteamDepth: 0f));
        Assert.Equal(1f, SphereParticleMotion.PaleShare(0f, tarShare: 0f, remainingSteamDepth: 1f));
        Assert.Equal((byte)60, SphereParticleMotion.MixChannel(60, 215, 0f));
        Assert.Equal((byte)215, SphereParticleMotion.MixChannel(60, 215, 1f));
    }

    [Fact]
    public void Nonsense_inputs_never_reach_the_renderer_as_NaN_or_out_of_range()
    {
        foreach (float value in SmokeParcels.Nonsense)
        {
            float depth = SphereParticleMotion.OpticalDepth(value, value, value, value);
            Assert.True(float.IsFinite(depth) && depth >= 0f, $"depth {depth} from {value}");
            Assert.InRange(SphereParticleMotion.SteamRemaining(value, value), 0f, 1f);
            Assert.InRange(SphereParticleMotion.PaleShare(value, value, value), 0f, 1f);
            Assert.InRange(SphereParticleMotion.SteamShareOfPale(value, value, value), 0f, 1f);
            Assert.InRange(SphereParticleMotion.OpacityAt(value, 0.5f), 0f, 255f);
            SphereParticleMotion.MixChannel(10, 200, value);
        }

        Assert.True(float.IsFinite(SphereParticleMotion.OpticalDepth(Depth, 0f, StartRadius, 0f)));
    }
}

public class SmokeSphereSpawnTest
{
    private static SphereParticlePlan Plan() => SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 200f));

    [Fact]
    public void Spawn_requests_vary_within_one_parcel()
    {
        SphereParticlePlan plan = Plan();
        Random random = new Random(7);
        SphereParticleSpawn first = SphereSmokeParticles.CreateSpawn(plan, random);
        SphereParticleSpawn second = SphereSmokeParticles.CreateSpawn(plan, random);

        Assert.NotEqual(first.Radius, second.Radius);
        Assert.NotEqual(first.LifeLength, second.LifeLength);
        Assert.NotEqual(first.RollMultiplier, second.RollMultiplier);
        Assert.NotEqual(first.RollAxisX, second.RollAxisX);
    }

    [Fact]
    public void Particles_from_one_batch_drift_independently_on_all_three_axes()
    {
        SphereParticlePlan plan = Plan();
        Random random = new Random(7);
        SphereParticleSpawn first = SphereSmokeParticles.CreateSpawn(plan, random);
        SphereParticleSpawn second = SphereSmokeParticles.CreateSpawn(plan, random);

        Assert.NotEqual(first.VelocityX, second.VelocityX);
        Assert.NotEqual(first.VelocityY, second.VelocityY);
        Assert.NotEqual(first.VelocityZ, second.VelocityZ);
        Assert.NotEqual(first.VelocityX - plan.VelocityX, first.VelocityZ - plan.VelocityZ);
    }

    [Fact]
    public void More_planned_particles_increase_drift_on_every_axis_without_changing_particle_matter()
    {
        SphereParticlePlan plan = Plan();
        plan.Count = 1;
        SphereParticleSpawn thin = SphereSmokeParticles.CreateSpawn(plan, new Random(7));
        plan.Count = 10;
        SphereParticleSpawn thick = SphereSmokeParticles.CreateSpawn(plan, new Random(7));

        Assert.True(Math.Abs(thick.VelocityX - plan.VelocityX) > Math.Abs(thin.VelocityX - plan.VelocityX));
        Assert.True(Math.Abs(thick.VelocityY - plan.VelocityY) > Math.Abs(thin.VelocityY - plan.VelocityY));
        Assert.True(Math.Abs(thick.VelocityZ - plan.VelocityZ) > Math.Abs(thin.VelocityZ - plan.VelocityZ));
        Assert.Equal(thin.Radius, thick.Radius);
        Assert.Equal(thin.PersistentDepth, thick.PersistentDepth);
        Assert.Equal(thin.SteamDepth, thick.SteamDepth);
        Assert.Equal(thin.LifeLength, thick.LifeLength);
        Assert.Equal(thin.Buoyancy, thick.Buoyancy);
    }

    [Fact]
    public void A_particle_varied_in_size_carries_the_same_matter_as_the_plan_gave_it()
    {
        SphereParticlePlan plan = Plan();
        Random random = new Random(7);
        float planned = plan.PersistentDepth * plan.StartRadius * plan.StartRadius;

        for (int particle = 0; particle < 20; particle++)
        {
            SphereParticleSpawn spawn = SphereSmokeParticles.CreateSpawn(plan, random);
            Assert.Equal(planned, spawn.PersistentDepth * spawn.Radius * spawn.Radius, planned * 0.001f);
        }
    }

    [Fact]
    public void A_spawned_particle_lives_between_the_shortest_and_longest_the_pool_allows()
    {
        SphereParticlePlan plan = Plan();
        Random random = new Random(7);

        for (int particle = 0; particle < 50; particle++)
        {
            Assert.InRange(SphereSmokeParticles.CreateSpawn(plan, random).LifeLength, 4f,
                SphereSmokeParticles.MaximumParticleSeconds);
        }
    }

    [Fact]
    public void A_faint_particle_still_spawns_with_the_minimum_life()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel(amount: 0.2f, temperature: 40f,
            carbon: 0f, moisture: 0.8f, unburnt: 0.15f, climb: 10));
        Random random = new Random(7);

        for (int particle = 0; particle < 50; particle++)
        {
            Assert.InRange(SphereSmokeParticles.CreateSpawn(plan, random).LifeLength, 4f,
                SphereSmokeParticles.MaximumParticleSeconds);
        }
    }

    [Fact]
    public void Embers_are_released_only_from_smoke_in_the_open()
    {
        Assert.False(SphereSmokeParticles.ShouldSpawnEmbers(isSemiporous: true));
        Assert.True(SphereSmokeParticles.ShouldSpawnEmbers(isSemiporous: false));
    }

    [Fact]
    public void A_new_parcel_spawns_promptly_then_at_the_old_visual_cadence()
    {
        float elapsed = SphereSmokeParticles.InitialSpawnElapsed;
        Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f));
        Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f));
        Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f));
        Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f));
        Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f));
    }

    [Fact]
    public void Time_beyond_one_interval_is_carried_so_a_late_visit_does_not_lose_a_release()
    {
        const float DoubleThickness = 2f;
        const float NegligibleStep = 0.0001f;
        float twoIntervals = 2 * SphereSmokeParticles.SpawnIntervalFor(DoubleThickness);
        float elapsed = 0f;

        Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, twoIntervals, DoubleThickness));
        Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, NegligibleStep, DoubleThickness));
        Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, NegligibleStep, DoubleThickness));
    }

    [Fact]
    public void A_long_absence_carries_at_most_one_release_forward()
    {
        const float LongAbsenceSeconds = 1000f;
        const float NegligibleStep = 0.0001f;
        float elapsed = 0f;

        SphereSmokeParticles.ShouldSpawn(ref elapsed, LongAbsenceSeconds);
        Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, NegligibleStep));
        Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, NegligibleStep));
    }

    [Fact]
    public void Thickness_scales_the_number_of_releases_over_time()
    {
        int normal = ReleaseCount(1f);
        Assert.InRange(ReleaseCount(2f), normal * 2 - 2, normal * 2 + 2);
        Assert.InRange(ReleaseCount(0.2f), normal / 5 - 1, normal / 5 + 1);
        Assert.True(normal > 0);
    }

    [Fact]
    public void Invalid_spawn_rates_and_time_steps_do_not_poison_the_clock()
    {
        foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            float elapsed = SphereSmokeParticles.InitialSpawnElapsed;
            Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f, invalid));
            Assert.Equal(SphereSmokeParticles.InitialSpawnElapsed, elapsed);
            Assert.False(SphereSmokeParticles.ShouldSpawn(ref elapsed, invalid, 1f));
            Assert.Equal(SphereSmokeParticles.InitialSpawnElapsed, elapsed);
            Assert.True(SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.2f, 1f));
        }
    }

    [Fact]
    public void Planning_describing_and_placing_a_warmed_batch_allocates_nothing()
    {
        const int BatchSize = 8;
        SmokeParcelReplica replica = SmokeParcels.Parcel();
        Random random = new Random(7);
        SphereSpawnSites sites = new SphereSpawnSites();
        sites.Begin(new Vec3d(replica.PositionX, replica.PositionY, replica.PositionZ), largestRadius: 1f);
        sites.Measure();
        SphereParticlePlan plan = SmokeParcels.Plan(replica);
        SphereParticleSpawn warmed = SphereSmokeParticles.CreateSpawn(plan, random);
        sites.TryPlace(ref warmed, random);

        long before = GC.GetAllocatedBytesForCurrentThread();
        plan = SmokeParcels.Plan(replica);
        for (int particle = 0; particle < BatchSize; particle++)
        {
            SphereParticleSpawn spawn = SphereSmokeParticles.CreateSpawn(plan, random);
            sites.TryPlace(ref spawn, random);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static int ReleaseCount(float thickness)
    {
        float elapsed = 0f;
        int releases = 0;
        for (int tick = 0; tick < 1000; tick++)
        {
            if (SphereSmokeParticles.ShouldSpawn(ref elapsed, 0.125f, thickness)) releases++;
        }
        return releases;
    }
}

public class SphereSmokeVelocityTest
{
    private static readonly Vec3d StillAir = new Vec3d(0, 0, 0);

    [Fact]
    public void Hot_smoke_climbs_and_cold_smoke_sinks()
    {
        Assert.True(Velocity(StillAir, buoyancy: 400f).Y > 0);
        Assert.True(Velocity(StillAir, buoyancy: -400f).Y < 0);
    }

    [Fact]
    public void Smoke_in_the_open_spreads_wider_than_smoke_indoors()
    {
        Vec3d drifting = new Vec3d(2.5, 0, 0);

        float outside = Math.Abs(Velocity(drifting, 0f, outside: true).X);
        float inside = Math.Abs(Velocity(drifting, 0f, outside: false).X);

        Assert.True(outside > inside, "a ceiling is what stops a plume running away sideways");
    }

    [Fact]
    public void A_parcel_moving_absurdly_fast_still_produces_a_drawable_velocity()
    {
        Vec3f velocity = Velocity(new Vec3d(1e6, 1e6, 1e6), buoyancy: 1e6f);

        Assert.True(velocity.Length() <= SphereSmokeParticles.MaximumSpeed * 2);
    }

    [Fact]
    public void A_parcel_with_no_motion_at_all_never_hands_the_renderer_a_NaN()
    {
        Vec3f velocity = Velocity(new Vec3d(double.NaN, double.NaN, double.NaN), buoyancy: float.NaN);

        Assert.False(float.IsNaN(velocity.X) || float.IsNaN(velocity.Y) || float.IsNaN(velocity.Z));
    }

    [Fact]
    public void Freshly_vented_torch_smoke_rises_slower_than_firepit_smoke()
    {
        float torch = VentedRise(smokeTemperature: 150f);
        float firepit = VentedRise(smokeTemperature: 383f);

        Assert.True(torch < firepit, $"torch {torch} should rise slower than firepit {firepit}");
    }

    [Fact]
    public void Smoke_hotter_than_the_full_rise_temperature_leaves_at_the_capped_speed()
    {
        Assert.Equal(SphereSmokeParticles.MaximumSpeed, VentedRise(smokeTemperature: 310f), 3);
        Assert.True(VentedRise(smokeTemperature: 250f) < SphereSmokeParticles.MaximumSpeed);
    }

    [Fact]
    public void Hotter_vented_smoke_never_rises_slower_than_it_was_vented()
    {
        Assert.True(VentedRise(smokeTemperature: 25f) >= (float)FreshVentMotion.Y);
    }

    [Theory]
    [InlineData(300f)]
    [InlineData(500f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void An_ambient_at_or_above_the_full_rise_temperature_still_gives_a_bounded_speed(float ambient)
    {
        float velocityY = Velocity(StillAir, buoyancy: 50f, environmentTemperature: ambient).Y;

        Assert.True(float.IsFinite(velocityY) && Math.Abs(velocityY) <= SphereSmokeParticles.MaximumSpeed);
    }

    private static readonly Vec3d FreshVentMotion = new Vec3d(0, 0.35, 0);
    private const float TemperateAmbient = 20f;

    private static float VentedRise(float smokeTemperature)
    {
        float buoyancy = SmokeThermodynamics.Buoyancy(1f, SmokeThermodynamics.Energy(smokeTemperature, 1f),
            TemperateAmbient);
        return Velocity(FreshVentMotion, buoyancy).Y;
    }

    private static Vec3f Velocity(Vec3d motion, float buoyancy, bool outside = true,
        float environmentTemperature = TemperateAmbient)
    {
        SphereSmokeParticles.Velocity(motion.X, motion.Y, motion.Z, buoyancy, environmentTemperature, outside, 0f,
            out float velocityX, out float velocityY, out float velocityZ);
        return new Vec3f(velocityX, velocityY, velocityZ);
    }
}

public class SmokeContentTintTest
{
    private const byte MiddleChannel = 120;

    [Fact]
    public void A_content_multiplier_stays_between_its_darkest_and_brightest()
    {
        for (int roll = 0; roll <= 100; roll++)
        {
            Assert.InRange(SphereSmokeParticles.ContentTint(roll / 100.0),
                SphereSmokeParticles.MinimumContentTint, SphereSmokeParticles.MaximumContentTint);
        }
    }

    [Fact]
    public void The_extreme_rolls_reach_the_extreme_multipliers()
    {
        Assert.Equal(SphereSmokeParticles.MinimumContentTint, SphereSmokeParticles.ContentTint(0), 0.0001f);
        Assert.Equal(SphereSmokeParticles.MaximumContentTint, SphereSmokeParticles.ContentTint(1), 0.0001f);
    }

    [Fact]
    public void A_broken_roll_still_yields_a_multiplier_inside_the_band()
    {
        Assert.InRange(SphereSmokeParticles.ContentTint(double.NaN),
            SphereSmokeParticles.MinimumContentTint, SphereSmokeParticles.MaximumContentTint);
    }

    [Fact]
    public void A_tint_brightens_and_darkens_a_channel_without_leaving_the_byte()
    {
        Assert.True(SphereSmokeParticles.TintedChannel(MiddleChannel, 1.2f) > MiddleChannel);
        Assert.True(SphereSmokeParticles.TintedChannel(MiddleChannel, 0.8f) < MiddleChannel);
        Assert.InRange(SphereSmokeParticles.TintedChannel(byte.MaxValue, SphereSmokeParticles.MaximumContentTint),
            (byte)0, byte.MaxValue);
        Assert.InRange(SphereSmokeParticles.TintedChannel(0, SphereSmokeParticles.MinimumContentTint),
            (byte)0, byte.MaxValue);
    }

    [Fact]
    public void Particles_released_in_one_batch_do_not_share_one_tint()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel());
        Random random = new Random(7);
        SphereParticleSpawn first = SphereSmokeParticles.CreateSpawn(plan, random);
        bool sootVaries = false;
        bool highlightVaries = false;

        for (int particle = 0; particle < 20; particle++)
        {
            SphereParticleSpawn spawn = SphereSmokeParticles.CreateSpawn(plan, random);
            sootVaries |= spawn.ColorRed != first.ColorRed;
            highlightVaries |= spawn.HighlightRed != first.HighlightRed
                || spawn.HighlightGreen != first.HighlightGreen
                || spawn.HighlightBlue != first.HighlightBlue;
        }

        Assert.True(sootVaries, "every particle in the batch carries the parcel's one soot tint");
        Assert.True(highlightVaries, "every particle in the batch carries the parcel's one pale tint");
    }

    [Fact]
    public void Smoke_of_one_content_fills_none_or_all_of_the_highlight()
    {
        SphereParticlePlan sootOnly = SmokeParcels.Plan(SmokeParcels.Parcel(carbon: 0.9f, moisture: 0f, unburnt: 0f));
        SphereParticlePlan steamOnly = SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 20f, carbon: 0f, moisture: 1f, unburnt: 0f));
        Random random = new Random(7);

        SphereParticleSpawn soot = SphereSmokeParticles.CreateSpawn(sootOnly, random);
        SphereParticleSpawn steam = SphereSmokeParticles.CreateSpawn(steamOnly, random);

        Assert.Equal((byte)0, soot.HighlightShare);
        Assert.Equal(byte.MaxValue, steam.HighlightShare);
        Assert.Equal(steam.HighlightRed, steam.HighlightGreen);
        Assert.Equal(steam.HighlightGreen, steam.HighlightBlue);
    }
}

public class SmokeNoiseLayerTest
{
    [Fact]
    public void Sooty_smoke_uses_the_soot_layer_tar_heavy_smoke_the_tar_layer_and_steamy_smoke_the_steam_layer()
    {
        Assert.Equal(SmokeNoiseLayer.Soot, SphereSmokeParticles.DominantNoiseLayer(sootMatter: 10f, tarMatter: 1f, steamMatter: 2f));
        Assert.Equal(SmokeNoiseLayer.Tar, SphereSmokeParticles.DominantNoiseLayer(sootMatter: 1f, tarMatter: 10f, steamMatter: 2f));
        Assert.Equal(SmokeNoiseLayer.Steam, SphereSmokeParticles.DominantNoiseLayer(sootMatter: 1f, tarMatter: 2f, steamMatter: 10f));
    }

    [Fact]
    public void Nonsense_matter_still_selects_a_layer_the_shader_can_sample()
    {
        int layerCount = Enum.GetValues<SmokeNoiseLayer>().Length;

        foreach (float value in SmokeParcels.Nonsense)
        {
            Assert.InRange((int)SphereSmokeParticles.DominantNoiseLayer(value, value, value), 0, layerCount - 1);
        }
    }

    [Fact]
    public void A_parcel_plans_the_layer_of_its_dominant_content()
    {
        SphereParticlePlan soot = SmokeParcels.Plan(SmokeParcels.Parcel(carbon: 0.9f, moisture: 0f, unburnt: 0f));
        SphereParticlePlan tar = SmokeParcels.Plan(SmokeParcels.Parcel(carbon: 0f, moisture: 0f, unburnt: 1f));
        SphereParticlePlan steam = SmokeParcels.Plan(SmokeParcels.Parcel(temperature: 20f, carbon: 0f, moisture: 1f, unburnt: 0f));

        Assert.Equal(SmokeNoiseLayer.Soot, (SmokeNoiseLayer)soot.ContentLayer);
        Assert.Equal(SmokeNoiseLayer.Tar, (SmokeNoiseLayer)tar.ContentLayer);
        Assert.Equal(SmokeNoiseLayer.Steam, (SmokeNoiseLayer)steam.ContentLayer);
    }

    [Fact]
    public void A_spawn_carries_the_layer_the_plan_chose()
    {
        SphereParticlePlan plan = SmokeParcels.Plan(SmokeParcels.Parcel());
        plan.ContentLayer = (byte)SmokeNoiseLayer.Steam;

        Assert.Equal((byte)SmokeNoiseLayer.Steam, SphereSmokeParticles.CreateSpawn(plan, new Random(7)).ContentLayer);
    }
}
