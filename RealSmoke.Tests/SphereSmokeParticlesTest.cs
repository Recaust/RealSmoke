using System;
using Vintagestory.API.MathTools;
using RealSmoke;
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
    // why a puff tuned to a given opacity never renders anywhere near that opacity.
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
        float previous = SphereParticleMotion.RadiusAt(0.3f, growthRate: 1.2f, ageFraction: 0f);

        for (float age = 0.1f; age <= 1f; age += 0.1f)
        {
            float now = SphereParticleMotion.RadiusAt(0.3f, growthRate: 1.2f, ageFraction: age);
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

public class SphereSmokeAppearanceTest
{
    private const float NeutralTemperature = 200f;

    // What a sphere spawns with is not what reaches the screen. The life envelope takes a cut and the
    // shader's volumetric extinction takes another, so roughly two thirds of the nominal value
    // survives to be drawn. Anything spawned below these is invisible in game whatever the renderer
    // does, which is the failure this pair of tests exists to catch.
    private const float FaintestUsefulOpacity = 140f;
    private const float DarkestUsefulBrightness = 55f;

    // [Fact]
    // public void Every_flavour_spawns_opaque_enough_to_survive_the_shader_that_draws_it()
    // {
    //     ForEveryFuel((flavour, appearance) =>
    //         Assert.True(appearance.PeakOpacity >= FaintestUsefulOpacity,
    //             $"{flavour} spawns at opacity {appearance.PeakOpacity}, too thin to see"));
    // }

    [Fact]
    public void Every_flavour_spawns_pale_enough_to_read_as_smoke_rather_than_a_hole()
    {
        ForEveryFuel((flavour, appearance) =>
            Assert.True(appearance.Brightness >= DarkestUsefulBrightness,
                $"{flavour} spawns at brightness {appearance.Brightness}, too dark to see"));
    }

    private static void ForEveryFuel(Action<SphereSmokeFlavour, SmokeSphereAppearance> check)
    {
        foreach (SphereSmokeFlavour flavour in Enum.GetValues<SphereSmokeFlavour>())
        {
            for (int carbon = 0; carbon <= 10; carbon++)
            {
                for (float temperature = 0; temperature <= 400; temperature += 50)
                {
                    check(flavour, Describe(flavour, carbon / 10f, temperature));
                }
            }
        }
    }

    [Fact]
    public void Sootier_smoke_is_darker_than_cleaner_smoke()
    {
        SmokeSphereAppearance sooty = Describe(SphereSmokeFlavour.Carbon, carbonContent: 0.9f);
        SmokeSphereAppearance clean = Describe(SphereSmokeFlavour.Carbon, carbonContent: 0.1f);

        Assert.True(sooty.Brightness < clean.Brightness,
            "carbon is what makes smoke black, so more of it must darken the sphere");
    }

    [Fact]
    public void Steam_is_paler_than_soot()
    {
        Assert.True(Describe(SphereSmokeFlavour.Steam).Brightness > Describe(SphereSmokeFlavour.Carbon).Brightness);
    }

    [Fact]
    public void Cooler_steam_is_thicker_because_that_is_when_it_condenses()
    {
        float cool = Describe(SphereSmokeFlavour.Steam, temperature: 50f).PeakOpacity;
        float hot = Describe(SphereSmokeFlavour.Steam, temperature: 340f).PeakOpacity;

        Assert.True(cool > hot);
    }

    [Fact]
    public void Every_flavour_stays_inside_the_byte_range_the_buffer_writes()
    {
        foreach (SphereSmokeFlavour flavour in Enum.GetValues<SphereSmokeFlavour>())
        {
            foreach (float content in new[] { 0f, 0.5f, 1f, 4f, -1f })
            {
                foreach (float temperature in new[] { -50f, 0f, 200f, 1000f })
                {
                    SmokeSphereAppearance appearance = Describe(flavour, content, temperature);

                    Assert.InRange(appearance.Brightness, 0f, 255f);
                    Assert.InRange(appearance.PeakOpacity, 0f, 255f);
                    Assert.True(appearance.Radius > 0, "a sphere of no size would never be seen");
                    Assert.True(float.IsFinite(appearance.GrowthRate));
                }
            }
        }
    }

    [Fact]
    public void Unburnt_fuel_keeps_the_colour_cast_that_tells_it_apart_from_soot()
    {
        Assert.True(Describe(SphereSmokeFlavour.Unburnt).Saturation > 0,
            "unburnt material is what gives a smouldering fire its tint; grey would lose it");
    }

    [Fact]
    public void Soot_and_steam_are_colourless_so_only_their_brightness_separates_them()
    {
        Assert.Equal(0f, Describe(SphereSmokeFlavour.Carbon).Saturation);
        Assert.Equal(0f, Describe(SphereSmokeFlavour.Steam).Saturation);
    }

    [Fact]
    public void Every_flavour_converts_to_a_colour_the_buffer_can_hold()
    {
        foreach (SphereSmokeFlavour flavour in Enum.GetValues<SphereSmokeFlavour>())
        {
            SmokeSphereAppearance appearance = Describe(flavour);
            appearance.ToRgb(out byte red, out byte green, out byte blue);

            Assert.True(red > 0 || green > 0 || blue > 0, "a pure black sphere would be invisible against night");
        }
    }

    [Fact]
    public void A_colour_built_from_nonsense_still_converts_rather_than_throwing()
    {
        SmokeSphereAppearance broken = new SmokeSphereAppearance
        {
            Hue = float.NaN, Saturation = 5000f, Brightness = -200f
        };

        broken.ToRgb(out byte red, out byte green, out byte blue);

        Assert.InRange((int)red, 0, 255);
        Assert.InRange((int)green, 0, 255);
        Assert.InRange((int)blue, 0, 255);
    }

    [Fact]
    public void Spheres_of_one_flavour_differ_from_each_other_so_a_plume_is_not_a_row_of_clones()
    {
        SmokeSphereAppearance appearance = Describe(SphereSmokeFlavour.Steam);

        Assert.True(appearance.RadiusVariance > 0);
        Assert.True(appearance.LifeVariance > 0);
    }

    private static SmokeSphereAppearance Describe(
        SphereSmokeFlavour flavour, float carbonContent = 0.3f, float temperature = NeutralTemperature)
    {
        return SphereSmokeParticles.Describe(flavour, carbonContent, temperature,
            sizeModifier: 0.35f, sizeEvolveModifier: 0.8f);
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

public class SphereSmokeFlavourTest
{
    [Fact]
    public void Smoke_made_only_of_moisture_is_all_steam()
    {
        Assert.Equal(SphereSmokeFlavour.Steam,
            SphereSmokeParticles.PickFlavour(moisture: 1f, carbon: 0f, unburnt: 0f, roll: 0.5));
    }

    [Fact]
    public void Each_ingredient_gets_a_share_of_the_spheres_in_proportion_to_how_much_there_is()
    {
        int steamCount = 0;

        for (int roll = 0; roll < 100; roll++)
        {
            SphereSmokeFlavour flavour = SphereSmokeParticles.PickFlavour(
                moisture: 0.6f, carbon: 0.2f, unburnt: 0.2f, roll: roll / 100.0);

            if (flavour == SphereSmokeFlavour.Steam) steamCount++;
        }

        Assert.InRange(steamCount, 55, 65);
    }

    [Fact]
    public void Dry_fuel_never_produces_a_steam_sphere()
    {
        for (int roll = 0; roll <= 100; roll++)
        {
            Assert.NotEqual(SphereSmokeFlavour.Steam,
                SphereSmokeParticles.PickFlavour(moisture: 0f, carbon: 0.5f, unburnt: 0.5f, roll: roll / 100.0));
        }
    }

    [Fact]
    public void Clean_smoke_never_produces_a_soot_sphere()
    {
        for (int roll = 0; roll <= 100; roll++)
        {
            Assert.NotEqual(SphereSmokeFlavour.Carbon,
                SphereSmokeParticles.PickFlavour(moisture: 0.5f, carbon: 0f, unburnt: 0.5f, roll: roll / 100.0));
        }
    }

    [Fact]
    public void Smoke_of_nothing_at_all_still_picks_something_rather_than_dividing_by_zero()
    {
        SphereSmokeFlavour flavour = SphereSmokeParticles.PickFlavour(0f, 0f, 0f, roll: 0.5);

        Assert.True(Enum.IsDefined(flavour));
    }

    [Fact]
    public void A_roll_off_the_end_of_the_range_still_picks_something()
    {
        Assert.True(Enum.IsDefined(SphereSmokeParticles.PickFlavour(0.3f, 0.3f, 0.3f, roll: 1.0)));
        Assert.True(Enum.IsDefined(SphereSmokeParticles.PickFlavour(0.3f, 0.3f, 0.3f, roll: -1.0)));
        Assert.True(Enum.IsDefined(SphereSmokeParticles.PickFlavour(0.3f, 0.3f, 0.3f, roll: double.NaN)));
    }
}

public class SphereSmokeCountTest
{
    [Fact]
    public void A_thicker_setting_draws_more_spheres_than_a_thinner_one()
    {
        Assert.True(SphereSmokeParticles.SphereCount(quantity: 8f, thickness: 1f)
                    < SphereSmokeParticles.SphereCount(quantity: 8f, thickness: 5f));
    }

    [Fact]
    public void More_smoke_in_the_parcel_draws_more_spheres()
    {
        Assert.True(SphereSmokeParticles.SphereCount(quantity: 2f, thickness: 3f)
                    < SphereSmokeParticles.SphereCount(quantity: 40f, thickness: 3f));
    }

    [Fact]
    public void A_parcel_never_asks_for_more_spheres_in_one_tick_than_the_system_will_take()
    {
        Assert.InRange(SphereSmokeParticles.SphereCount(1e9f, 1e9f), 0, SphereSmokeParticles.MaximumSpheresPerTick);
    }

    [Fact]
    public void A_nonsense_quantity_asks_for_no_spheres_rather_than_a_negative_number()
    {
        Assert.Equal(0, SphereSmokeParticles.SphereCount(-5f, 3f));
        Assert.Equal(0, SphereSmokeParticles.SphereCount(float.NaN, 3f));
        Assert.Equal(0, SphereSmokeParticles.SphereCount(8f, float.NaN));
    }
}

public class SmokeSphereSpawnTest
{
    private static SmokeParcelReplica Replica(float amount = 32, int highest = 10, bool semiporous = false)
    {
        return new SmokeParcelReplica(4, 5, 6, 0, 0, 0, amount, 15000, 1, 0, 0, true,
            20, 5, highest, semiporous);
    }

    [Fact]
    public void Spawn_requests_vary_within_one_parcel()
    {
        Random random = new Random(7);
        SphereParticleSpawn first = SphereSmokeParticles.CreateSpawn(Replica(), random);
        SphereParticleSpawn second = SphereSmokeParticles.CreateSpawn(Replica(), random);

        Assert.NotEqual(first.Radius, second.Radius);
        Assert.NotEqual(first.LifeLength, second.LifeLength);
        Assert.NotEqual(first.PeakOpacity, second.PeakOpacity);
        Assert.NotEqual(first.RollMultiplier, second.RollMultiplier);
        Assert.NotEqual(first.RollAxisX, second.RollAxisX);
    }

    [Fact]
    public void Spawn_size_responds_to_amount_and_height_while_semiporous_growth_is_limited()
    {
        SphereParticleSpawn thin = SphereSmokeParticles.CreateSpawn(Replica(amount: 4), new Random(7));
        SphereParticleSpawn thick = SphereSmokeParticles.CreateSpawn(Replica(amount: 64), new Random(7));
        SphereParticleSpawn high = SphereSmokeParticles.CreateSpawn(Replica(highest: 30), new Random(7));
        SphereParticleSpawn porous = SphereSmokeParticles.CreateSpawn(Replica(highest: 30, semiporous: true), new Random(7));

        Assert.True(thick.Radius > thin.Radius);
        Assert.True(high.GrowthRate > thick.GrowthRate);
        Assert.True(porous.GrowthRate < high.GrowthRate);
        Assert.True(porous.Buoyancy < high.Buoyancy);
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
    public void Describing_and_placing_a_warmed_batch_allocates_nothing()
    {
        const int BatchSize = 8;
        SmokeParcelReplica replica = Replica();
        Random random = new Random(7);
        SphereSpawnSites sites = new SphereSpawnSites();
        sites.Begin(new Vec3d(replica.PositionX, replica.PositionY, replica.PositionZ), largestRadius: 1f);
        sites.Measure();
        SphereParticleSpawn warmed = SphereSmokeParticles.CreateSpawn(replica, random);
        sites.TryPlace(ref warmed, random);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int puff = 0; puff < BatchSize; puff++)
        {
            SphereParticleSpawn spawn = SphereSmokeParticles.CreateSpawn(replica, random);
            sites.TryPlace(ref spawn, random);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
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

    private static Vec3f Velocity(Vec3d motion, float buoyancy, bool outside = true)
    {
        SphereSmokeParticles.Velocity(motion.X, motion.Y, motion.Z, buoyancy, outside, 0f,
            out float velocityX, out float velocityY, out float velocityZ);
        return new Vec3f(velocityX, velocityY, velocityZ);
    }
}
