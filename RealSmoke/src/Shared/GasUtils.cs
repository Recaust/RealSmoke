using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class GasUtils
{
    private const double MINIMUM_DRAGGABLE_SPEED = 0.00001;

    public static bool IsAdjacentSidePorous(IBlockAccessor ba, BlockPos fromBlockPos, BlockPos adjacentBlockPos)
    {
        BlockFacing facing = FacingTowardSource(fromBlockPos, adjacentBlockPos);

        return ! ba.GetBlock(adjacentBlockPos).SideIsSolid(adjacentBlockPos, facing.Index);
    }

    public static BlockFacing FacingTowardSource(BlockPos fromBlockPos, BlockPos adjacentBlockPos)
    {
        if (fromBlockPos.X > adjacentBlockPos.X) return BlockFacing.EAST;
        if (fromBlockPos.X < adjacentBlockPos.X) return BlockFacing.WEST;
        if (fromBlockPos.Z > adjacentBlockPos.Z) return BlockFacing.SOUTH;
        if (fromBlockPos.Z < adjacentBlockPos.Z) return BlockFacing.NORTH;
        if (fromBlockPos.Y > adjacentBlockPos.Y) return BlockFacing.UP;

        return BlockFacing.DOWN;
    }

    public static BlockFacing HorizontalFacing(Block block)
    {
        return FacingFromVariants(block.Variant["side"], block.Variant["orientation"]);
    }

    public static BlockFacing FacingFromVariants(string side, string orientation)
    {
        return BlockFacing.FromCode(side) ?? (orientation == null ? null : BlockFacing.FromFirstLetter(orientation));
    }

    public static void ApplyDrag(ref double motionX, ref double motionY, ref double motionZ, double dragCoefficient, double deltaTime)
    {
        double speed = Math.Sqrt(motionX * motionX + motionY * motionY + motionZ * motionZ);

        if (speed < MINIMUM_DRAGGABLE_SPEED) return;

        double drag = dragCoefficient * speed * speed;
        double speedReduction = Math.Min(drag * deltaTime, speed);
        double scale = (speed - speedReduction) / speed;

        motionX *= scale;
        motionY *= scale;
        motionZ *= scale;
    }
}
