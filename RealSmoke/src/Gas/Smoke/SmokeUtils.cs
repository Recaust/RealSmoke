
using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public static class SmokeUtils
{
    public const int SMOKE_PER_BLOCK = 64;
    public static float SMOKE_INFLUENCE_RANGE = 0.7f;
    public static int SmokeEntityCount;
    public const int MIN_VENT_AMOUNT = 4;
    public static GasEntityPool<EntitySmoke> pool;

    public static void Init()
    {
        SmokeEntityCount = 0;
        pool = new GasEntityPool<EntitySmoke>();
    }
    
    public static void AddToPool(EntitySmoke entity)
    {
        pool.Add(entity);
    }
    
    public static void RemoveFromPool(EntitySmoke entity)
    {
        pool.Remove(entity);
    }

    public static EntitySmoke GetSmokeEntity(ICoreServerAPI sapi)
    {
        EntitySmoke entity = pool.Reactivate();
        if (entity == null)
        {
            entity = new EntitySmoke();
            sapi.World.SpawnEntity(entity);
        }
        else
        {
            entity.Activate();
        }

        return entity;
    }

    public static Entity GetNearbySmokeEntity(
        IWorldAccessor world,
        Vec3d position,
        float horRange,
        float vertRange,
        ActionConsumable<Entity> matches = null)
    {
        const float CHUNK_SIZE = 32.0f;
        
        int minChunkX = (int)((position.X - horRange) / CHUNK_SIZE);
        int maxChunkX = (int)((position.X + horRange) / CHUNK_SIZE);
        int minChunkY = (int)((position.Y - vertRange) / CHUNK_SIZE);
        int maxChunkY = (int)((position.Y + vertRange) / CHUNK_SIZE);
        int minChunkZ = (int)((position.Z - horRange) / CHUNK_SIZE);
        int maxChunkZ = (int)((position.Z + horRange) / CHUNK_SIZE);
        
        float horRangeSq = horRange * horRange;
        
        if (matches == null)
        {
            matches = (Entity e) => true;
        }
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
                            && entity.ServerPos.InRangeOf(position, horRangeSq, vertRange)
                            && matches(entity))
                        {
                            return entity;
                        }
                    }
                }
            }
        }

        return null;
    }
    
    // returns false if there was enough smoke to vent but venting did not complete
    public static bool TryMultiVentSmoke(
        IBlockAccessor ba,
        ICoreServerAPI sapi,
        BlockPos sourcePosition,
        BlockPos targetBlockPosition,
        int temperature,
        int eachVentAmount,
        float carbonContent,
        float moistureContent,
        ref int releasableSmoke)
    {
        if (releasableSmoke < MIN_VENT_AMOUNT) return true;
        if (targetBlockPosition == null || ba.GetChunkAtBlockPos(targetBlockPosition) == null) return false;
        
        var blockAtPlacement = ba.GetBlock(targetBlockPosition);
        
        BlockFacing facing = BlockFacing.DOWN;
        if (sourcePosition.X > targetBlockPosition.X) facing = BlockFacing.EAST;
        else if (sourcePosition.X < targetBlockPosition.X) facing = BlockFacing.WEST;
        else if (sourcePosition.Z > targetBlockPosition.Z) facing = BlockFacing.SOUTH;
        else if (sourcePosition.Z < targetBlockPosition.Z) facing = BlockFacing.NORTH;
        
        if ( ! blockAtPlacement.SideIsSolid(targetBlockPosition, facing.Index) )
        {
            Vec3d entityPosition = targetBlockPosition.ToVec3d();
            Vec3d checkPosition = targetBlockPosition.ToVec3d();
            checkPosition.X += .5;
            checkPosition.Y += .5;
            checkPosition.Z += .5;

            // the range is just slightly under: 0.5 + 0.05 gas particle size + 0.03 margin + 0.0625 minimum wall thickness
            EntitySmoke nearestSmoke = (EntitySmoke)
                GetNearbySmokeEntity(sapi.World, checkPosition, 0.615f, 0.615f,
                    e => e is EntitySmoke smoke && ! smoke.Despawning && ! smoke.Deactivated
                );
            if (nearestSmoke != null)
            {
                // multivent is more lenient, doesn't have the max_amount / 4 limitation
                nearestSmoke.TransferGas(
                    ref releasableSmoke,
                    temperature,
                    carbonContent,
                    moistureContent,
                    CalculateUnburntContent(carbonContent, moistureContent));

                return releasableSmoke < MIN_VENT_AMOUNT;
            }
            
            entityPosition.X -= (targetBlockPosition.X - sourcePosition.X) * 0.5 - 0.5;
            entityPosition.Y = targetBlockPosition.Y - 0.35;
            if (Math.Abs(targetBlockPosition.Y - sourcePosition.Y) < 0.1) entityPosition.Y += 1;
            entityPosition.Z -= (targetBlockPosition.Z - sourcePosition.Z) * 0.5 - 0.5;

            while (releasableSmoke > 0)
            {
                Vec3d thisEntityPosition = entityPosition.OffsetCopy(
                    (sapi.World.Rand.NextDouble() - 0.5) * 0.9f,
                    0,
                    (sapi.World.Rand.NextDouble() - 0.5) * 0.9f
                    );

                EntitySmoke targetEntity = GetSmokeEntity(sapi);
                targetEntity.ServerPos = new EntityPos().SetFrom(thisEntityPosition);
                targetEntity.TransferGasLimited(
                    ref releasableSmoke,
                    temperature, 
                    GameMath.Clamp(releasableSmoke, 4, eachVentAmount),
                    carbonContent,
                    moistureContent, 
                    CalculateUnburntContent(carbonContent, moistureContent));
                
                // give the smoke a kick-start
                targetEntity.ServerPos.Motion = (targetBlockPosition.ToVec3d() - sourcePosition.ToVec3d()) * 0.5;
                targetEntity.ServerPos.Motion.Y = (targetBlockPosition.ToVec3d().Y - sourcePosition.ToVec3d().Y) * 0.35;
            }

            return releasableSmoke < MIN_VENT_AMOUNT;
        }

        return false;
    }
    
    // returns false if there was enough smoke to vent but venting did not complete
    public static bool TryVentSmoke(
        IBlockAccessor ba,
        ICoreServerAPI sapi,
        BlockPos sourcePosition,
        BlockPos targetBlockPosition,
        int temperature,
        float carbonContent,
        float moistureContent,
        ref int releasableSmoke)
    {
        if (releasableSmoke < MIN_VENT_AMOUNT) return true;
        if (targetBlockPosition == null || ba.GetChunkAtBlockPos(targetBlockPosition) == null) return false;
        
        var blockAtPlacement = ba.GetBlock(targetBlockPosition);

        BlockFacing facing = BlockFacing.DOWN;
        if (sourcePosition.X > targetBlockPosition.X) facing = BlockFacing.EAST;
        else if (sourcePosition.X < targetBlockPosition.X) facing = BlockFacing.WEST;
        else if (sourcePosition.Z > targetBlockPosition.Z) facing = BlockFacing.SOUTH;
        else if (sourcePosition.Z < targetBlockPosition.Z) facing = BlockFacing.NORTH;
        
        if ( ! blockAtPlacement.SideIsSolid(targetBlockPosition, facing.Index) )
        {
            Vec3d entityPosition = targetBlockPosition.ToVec3d();
            Vec3d checkPosition = targetBlockPosition.ToVec3d();
            checkPosition.X += .5;
            checkPosition.Y += .5;
            checkPosition.Z += .5;

            // the range is just slightly under: 0.5 + 0.05 gas particle size + 0.03 margin + 0.0625 minimum wall thickness
            EntitySmoke nearestSmoke = (EntitySmoke)
                GetNearbySmokeEntity(sapi.World, checkPosition, 0.615f, 0.615f,
                    e => e is EntitySmoke smoke && !smoke.Despawning && !smoke.Deactivated);
            if (nearestSmoke != null)
            {
                if (nearestSmoke.Amount > (EntitySmoke.MaxAmount / 4))
                {
                    return false;
                }

                nearestSmoke.TransferGas(ref releasableSmoke,
                    temperature,
                    carbonContent,
                    moistureContent,
                    CalculateUnburntContent(carbonContent, moistureContent));

                return releasableSmoke < MIN_VENT_AMOUNT;
            }
            
            // starts out closer to the source
            entityPosition.X -= (targetBlockPosition.X - sourcePosition.X) * 0.5 - 0.5;
            entityPosition.Y = targetBlockPosition.Y - 0.35;
            if (Math.Abs(targetBlockPosition.Y - sourcePosition.Y) < 0.1) entityPosition.Y += 1;
            entityPosition.Z -= (targetBlockPosition.Z - sourcePosition.Z) * 0.5 - 0.5;
            
            EntitySmoke targetEntity = GetSmokeEntity(sapi);
            targetEntity.ServerPos = new EntityPos().SetFrom(entityPosition);
            targetEntity.TransferGas(
                ref releasableSmoke,
                temperature,
                carbonContent,
                moistureContent,
                CalculateUnburntContent(carbonContent, moistureContent));
            
            // give the smoke a kick-start
            targetEntity.ServerPos.Motion = (targetBlockPosition.ToVec3d() - sourcePosition.ToVec3d()) * 0.5;
            targetEntity.ServerPos.Motion.Y = (targetBlockPosition.ToVec3d().Y - sourcePosition.ToVec3d().Y) * 0.35;
            
            return releasableSmoke < MIN_VENT_AMOUNT;
        }

        return false;
    }
    
    public static BlockPos ChimneyOutputPosition(IBlockAccessor ba, BlockPos targetPosition, int maxChimneyHeight)
    {
        if (ba.GetChunkAtBlockPos(targetPosition) == null) return null;
        
        BlockPos chimneyFluePosition = new BlockPos(targetPosition.X, targetPosition.Y, targetPosition.Z);
    
        for (int y = 0; y < maxChimneyHeight; y++)
        {
            chimneyFluePosition.Y = targetPosition.Y + y;
            Block chimneyFlueBlock = ba.GetBlock(chimneyFluePosition);
            
            BlockEntityBehaviorRealGasPump beb = chimneyFlueBlock.GetBEBehavior<BlockEntityBehaviorRealGasPump>(chimneyFluePosition);
            if (beb != null)
            {
                return beb.NextOutputLocation();
            }
            
            if (chimneyFlueBlock.SideSolid.All) return null;
        }
    
        return null;
    }

    private static float CalculateUnburntContent(float carbonContent, float moistureContent)
    {
        return 0.75f * (1 - (carbonContent + moistureContent));
    }
}