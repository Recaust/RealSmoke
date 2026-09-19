
using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class GasUtils
{
    private const double MINIMUM_DRAGGABLE_SPEED = 0.00001;

    public static bool NearbyGasExceeds(
        IWorldAccessor world,
        Vec3d position,
        float horRange,
        float vertRange,
        int gasLimit)
    {
        const float CHUNK_SIZE = 32.0f;
        
        int minChunkX = (int)((position.X - horRange) / CHUNK_SIZE);
        int maxChunkX = (int)((position.X + horRange) / CHUNK_SIZE);
        int minChunkY = (int)((position.Y - vertRange) / CHUNK_SIZE);
        int maxChunkY = (int)((position.Y + vertRange) / CHUNK_SIZE);
        int minChunkZ = (int)((position.Z - horRange) / CHUNK_SIZE);
        int maxChunkZ = (int)((position.Z + horRange) / CHUNK_SIZE);
        
        float horRangeSq = horRange * horRange;

        int amountDiscovered = 0;
        
        for (int chunkX = minChunkX; chunkX <= maxChunkX; chunkX++)
        {
            for (int chunkY = minChunkY; chunkY <= maxChunkY; chunkY++)
            {
                for (int chunkZ = minChunkZ; chunkZ <= maxChunkZ; chunkZ++)
                {
                    IWorldChunk chunk = world.BlockAccessor.GetChunk(chunkX, chunkY, chunkZ);
                    if (chunk == null || chunk.Entities == null) continue;
                    
                    for (int i = 0; i < chunk.Entities.Length; i++)
                    {
                        Entity entity = chunk.Entities[i];
                        if (entity == null)
                        {
                            if (i >= chunk.EntitiesCount)
                            {
                                break;
                            }
                        }
                        else if (
                            entity.State != EnumEntityState.Despawned
                            && entity.Pos.InRangeOf(position, horRangeSq, vertRange)
                            && entity is EntityGasBase)
                        {
                            amountDiscovered += ((EntityGasBase)entity).Amount;
                            if (amountDiscovered >= gasLimit) return true;
                        }
                    }
                }
            }
        }

        return false;
    }
    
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

    public static void ApplyDrag(ref Vec3d motion, double dragCoefficient, double deltaTime)
    {
        double speed = motion.Length();

        if (speed < MINIMUM_DRAGGABLE_SPEED) return;

        double drag = dragCoefficient * speed * speed;
        double speedReduction = Math.Min(drag * deltaTime, speed);

        motion *= (speed - speedReduction) / speed;
    }
}