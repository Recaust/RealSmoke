using RealSmoke;

namespace RealSmoke.Tests;

public class SmokeContentTest
{
    private const float Tolerance = 0.001f;

    private readonly EntitySmoke smoke = new EntitySmoke();

    [Fact]
    public void Smoke_arrives_carrying_the_content_of_what_produced_it()
    {
        int releasable = 10;

        smoke.TransferGas(ref releasable, 200, carbonContent: 0.4f, moistureContent: 0.2f, unburntContent: 0.1f);

        Assert.Equal(0.4f, smoke.CarbonContent, Tolerance);
        Assert.Equal(0.2f, smoke.MoistureContent, Tolerance);
        Assert.Equal(0.1f, smoke.UnburntContent, Tolerance);
    }

    [Fact]
    public void Content_mixes_in_proportion_to_how_much_smoke_each_side_brought()
    {
        int sooty = 10;
        int clean = 30;
        smoke.TransferGas(ref sooty, 200, carbonContent: 1f, moistureContent: 0f, unburntContent: 0f);

        smoke.TransferGas(ref clean, 200, carbonContent: 0f, moistureContent: 0f, unburntContent: 0f);

        Assert.Equal(0.25f, smoke.CarbonContent, Tolerance);
    }

    [Fact]
    public void A_transfer_that_moves_nothing_leaves_the_content_alone_rather_than_corrupting_it()
    {
        int nothing = 0;

        smoke.TransferGas(ref nothing, 200, carbonContent: 0.5f, moistureContent: 0.5f, unburntContent: 0.5f);

        Assert.False(float.IsNaN(smoke.CarbonContent), "carbon content became not-a-number");
        Assert.False(float.IsNaN(smoke.MoistureContent), "moisture content became not-a-number");
        Assert.False(float.IsNaN(smoke.UnburntContent), "unburnt content became not-a-number");
    }

    [Fact]
    public void A_transfer_into_smoke_that_is_already_full_leaves_the_content_alone()
    {
        int filling = EntityGasBase.MaxAmount;
        smoke.TransferGas(ref filling, 200, carbonContent: 0.5f, moistureContent: 0f, unburntContent: 0f);
        int rejected = 10;

        smoke.TransferGas(ref rejected, 200, carbonContent: 1f, moistureContent: 1f, unburntContent: 1f);

        Assert.Equal(0.5f, smoke.CarbonContent, Tolerance);
        Assert.Equal(10, rejected);
    }

    [Fact]
    public void A_limited_transfer_mixes_only_the_content_that_actually_arrived()
    {
        int sooty = 40;
        int clean = 10;
        smoke.TransferGas(ref clean, 200, carbonContent: 0f, moistureContent: 0f, unburntContent: 0f);

        smoke.TransferGasLimited(ref sooty, 200, limit: 10, carbonContent: 1f, moistureContent: 0f, unburntContent: 0f);

        Assert.Equal(0.5f, smoke.CarbonContent, Tolerance);
        Assert.Equal(30, sooty);
    }

    [Fact]
    public void Content_impossible_to_reach_is_held_to_the_range_the_renderer_expects()
    {
        int releasable = 10;

        smoke.TransferGas(ref releasable, 200, carbonContent: 5f, moistureContent: -3f, unburntContent: 100f);

        Assert.InRange(smoke.CarbonContent, 0f, 1f);
        Assert.InRange(smoke.MoistureContent, 0f, 1f);
        Assert.InRange(smoke.UnburntContent, 0f, 1f);
    }
}
