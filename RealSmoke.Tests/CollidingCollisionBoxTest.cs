using System;
using System.Collections.Generic;
using System.Reflection;
using RealSmoke;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RealSmoke.Tests;

public class CollidingCollisionBoxTest
{
    private const int WarmUpCalls = 3;
    private const int MeasuredCalls = 100;

    private static readonly TagSet PorousTags = SingleTag(1);
    private static readonly TagSet SemiporousTags = SingleTag(2);
    private static readonly Cuboidf ProbeBox = new Cuboidf(-0.1f, -0.1f, -0.1f, 0.1f, 0.1f, 0.1f);

    [Fact]
    public void A_porous_block_in_the_search_box_does_not_hide_a_solid_one_beside_it()
    {
        FakeWorld world = new FakeWorld(Porous());
        world.Place(2, 0, 0, Solid());

        Assert.True(Probe(world, new Vec3d(2.0, 0.5, 0.5)));
    }

    [Fact]
    public void A_multiblock_part_is_judged_by_its_own_control_block()
    {
        FakeWorld world = new FakeWorld(Air());
        world.Place(0, 0, -2, Porous());
        world.Place(0, 0, -1, Solid());
        world.Place(0, 0, 1, MultiblockPart(controlOffsetZ: -2));

        Assert.True(Probe(world, new Vec3d(0.5, 0.5, 1.0)));
    }

    [Fact]
    public void Repeated_probes_do_not_allocate()
    {
        FakeWorld world = new FakeWorld(Air());
        world.Place(1, 0, 0, Solid());
        RSCollisionTester tester = new RSCollisionTester();
        Vec3d position = new Vec3d(0.5, 0.5, 0.5);
        Cuboidd hit = new Cuboidd();

        for (int call = 0; call < WarmUpCalls; call++) Probe(tester, world, position, ref hit);
        world.LookupCount = 0;
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int call = 0; call < MeasuredCalls; call++) Probe(tester, world, position, ref hit);
        long probeBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(FakeAccessorBytes(world, world.LookupCount), probeBytes);
    }

    private static long FakeAccessorBytes(FakeWorld world, int lookupCount)
    {
        BlockPos anyPosition = new BlockPos(0);
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int lookup = 0; lookup < lookupCount; lookup++)
            world.Accessor.GetBlock(anyPosition, BlockLayersAccess.MostSolid);
        return GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
    }

    private static bool Probe(FakeWorld world, Vec3d position)
    {
        Cuboidd hit = new Cuboidd();
        return Probe(new RSCollisionTester(), world, position, ref hit);
    }

    private static bool Probe(RSCollisionTester tester, FakeWorld world, Vec3d position, ref Cuboidd hit) =>
        tester.GetCollidingCollisionBox(world.Accessor, ProbeBox, position, ref hit, PorousTags, SemiporousTags);

    private static TagSet SingleTag(ushort tagId) =>
        (TagSet)Activator.CreateInstance(typeof(TagSet), BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object[] { new ReadOnlyMemory<ushort>(new[] { tagId }) }, null);

    private static Block Air() => new Block { CollisionBoxes = null, Tags = default };

    private static Block Solid() => new Block { CollisionBoxes = new[] { Cuboidf.Default() }, Tags = default };

    private static Block Porous() =>
        new Block { CollisionBoxes = new[] { Cuboidf.Default() }, Tags = PorousTags };

    private static Block MultiblockPart(int controlOffsetZ) => new SelfShapedMultiblockPart
    {
        CollisionBoxes = new[] { Cuboidf.Default() },
        Tags = default,
        OffsetInv = new Vec3i(0, 0, controlOffsetZ)
    };

    private sealed class SelfShapedMultiblockPart : BlockMultiblock
    {
        public override Cuboidf[] GetCollisionBoxes(IBlockAccessor blockAccessor, BlockPos position) => CollisionBoxes;
    }

    private sealed class FakeWorld
    {
        private readonly Dictionary<(int, int, int), Block> placed = new Dictionary<(int, int, int), Block>();
        private readonly Block background;

        public FakeWorld(Block background)
        {
            this.background = background;
            Accessor = AccessorProxy.Create(this);
        }

        public IBlockAccessor Accessor { get; }

        public int LookupCount { get; set; }

        public void Place(int x, int y, int z, Block block) => placed[(x, y, z)] = block;

        public Block At(BlockPos position)
        {
            LookupCount++;
            return placed.TryGetValue((position.X, position.Y, position.Z), out Block block) ? block : background;
        }
    }

    public class AccessorProxy : DispatchProxy
    {
        private FakeWorld world;

        internal static IBlockAccessor Create(object world)
        {
            IBlockAccessor accessor = DispatchProxy.Create<IBlockAccessor, AccessorProxy>();
            ((AccessorProxy)(object)accessor).world = (FakeWorld)world;
            return accessor;
        }

        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            if (method.Name == nameof(IBlockAccessor.GetBlock) && arguments[0] is BlockPos position)
                return world.At(position);
            throw new NotSupportedException(method.Name);
        }
    }
}
