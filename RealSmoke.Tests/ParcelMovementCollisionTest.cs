using RealSmoke;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class ParcelMovementCollisionTest
{
    private const double Tolerance = 0.001;

    [Fact]
    public void A_thin_wall_stops_a_parcel_even_when_its_destination_is_clear()
    {
        Vec3d moved = Move(new Cuboidf(0.4f, 0f, -1f, 0.5f, 1f, 1f), new Vec3d(1, 0, 0), out bool collided);

        Assert.True(collided);
        Assert.InRange(moved.X, 0, 0.4 - Tolerance);
    }

    [Fact]
    public void A_diagonal_move_cannot_clip_a_corner_before_reaching_a_clear_destination()
    {
        Vec3d moved = Move(new Cuboidf(0.4f, 0f, 0.4f, 0.6f, 1f, 0.6f), new Vec3d(1, 0, 1), out bool collided);

        Assert.True(collided);
        Assert.True(moved.X < 0.4 || moved.Z < 0.4);
    }

    [Fact]
    public void Clear_motion_reaches_its_destination()
    {
        Vec3d moved = Move(new Cuboidf(2f, 0f, 2f, 3f, 1f, 3f), new Vec3d(1, 0, 1), out bool collided);

        Assert.False(collided);
        Assert.Equal(1, moved.X, Tolerance);
        Assert.Equal(1, moved.Z, Tolerance);
    }

    [Fact]
    public void A_parcel_touching_a_wall_can_move_away_from_it()
    {
        Vec3d moved = Move(new Cuboidf(0.01f, 0f, -1f, 0.2f, 1f, 1f),
            new Vec3d(-1, 0, 0), out bool collided);

        Assert.False(collided);
        Assert.Equal(-1, moved.X, Tolerance);
    }

    [Fact]
    public void A_padded_parcel_already_overlapping_a_wall_cannot_move_through_it()
    {
        TestCollisionTester tester = new TestCollisionTester(new Cuboidf(0.4f, 0f, -1f, 0.5f, 1f, 1f));
        Vec3d position = new Vec3d();

        tester.ApplyParcelMovement(null, new Cuboidf(-0.1f, 0f, -0.1f, 0.1f, 0.02f, 0.1f),
            new Vec3d(0.35, 0, 0), new Vec3d(1, 0, 0), 1f, default, default,
            ref position, out bool collided, out _);

        Assert.True(collided);
        Assert.True(position.X < 0.5);
    }

    private static Vec3d Move(Cuboidf obstacle, Vec3d velocity, out bool collidedHorizontally)
    {
        TestCollisionTester tester = new TestCollisionTester(obstacle);
        Vec3d position = new Vec3d();
        tester.ApplyParcelMovement(null, new Cuboidf(-0.01f, 0f, -0.01f, 0.01f, 0.02f, 0.01f),
            new Vec3d(), velocity, 1f, default, default, ref position, out collidedHorizontally, out _);
        return position;
    }

    private sealed class TestCollisionTester : RSCollisionTester
    {
        private readonly Cuboidf obstacle;

        public TestCollisionTester(Cuboidf obstacle) => this.obstacle = obstacle;

        protected override void GenerateCollisionBoxList(IBlockAccessor blockAccessor, double motionX,
            double motionY, double motionZ, float stepHeight, float yExtra, TagSet porousTags, TagSet semiporousTags)
        {
            CollisionBoxList.Clear();
            CollisionBoxList.Add(new[] { obstacle }, 0, 0, 0, null);
        }
    }
}
