using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.ServerMods.NoObf;

namespace RealSmoke;

public class RSCollisionTester
{
  public CachedCuboidListFaster CollisionBoxList = new CachedCuboidListFaster();
  public Cuboidd entityBox = new Cuboidd();
  public BlockPos tmpPos = new BlockPos(0);
  public Vec3d tmpPosDelta = new Vec3d();
  public BlockPos minPos = new BlockPos(0);
  public BlockPos maxPos = new BlockPos(0);
  public Vec3d pos = new Vec3d();
  private readonly BlockPos collBlockPos = new BlockPos(0);
  private readonly Cuboidd tmpBox = new Cuboidd();
  private readonly BlockPos blockPos = new BlockPos(3);
  private readonly Vec3d blockPosVec = new Vec3d();
  
  public void ApplyMovement(
    Entity entity,
    EntityPos entityPos,
    float dtFactor,
    ref Vec3d newPosition,
    TagSet porousTags,
    TagSet semiporousTags,
    float stepHeight = 1f,
    float yExtra = 1f)
  {
    this.minPos.SetDimension(entityPos.Dimension);
    IWorldAccessor world = entity.World;
    Vec3d pos = this.pos;
    Cuboidd entityBox = this.entityBox;
    pos.X = entityPos.X;
    pos.Y = entityPos.Y;
    pos.Z = entityPos.Z;
    EnumPushDirection direction = EnumPushDirection.None;
    entityBox.SetAndTranslate(entity.CollisionBox, pos.X, pos.Y, pos.Z);
    double xMagnitude = entityPos.Motion.X * dtFactor;
    double yMagnitude = entityPos.Motion.Y * dtFactor;
    double zMagnitude = entityPos.Motion.Z * dtFactor;
    double marginOfError = 0.0001;
    double xMargin = 0.0;
    double yMargin = 0.0;
    double zMargin = 0.0;
    if (xMagnitude > marginOfError)
      xMargin = marginOfError;
    if (xMagnitude < -marginOfError)
      xMargin = -marginOfError;
    if (yMagnitude > marginOfError)
      yMargin = marginOfError;
    if (yMagnitude < -marginOfError)
      yMargin = -marginOfError;
    if (zMagnitude > marginOfError)
      zMargin = marginOfError;
    if (zMagnitude < -marginOfError)
      zMargin = -marginOfError;
    double motionX = xMagnitude + xMargin;
    double motionY = yMagnitude + yMargin;
    double motionZ = zMagnitude + zMargin;
    this.GenerateCollisionBoxList(world.BlockAccessor, motionX, motionY, motionZ, stepHeight, yExtra, porousTags, semiporousTags);
    bool collidedVertically = false;
    int count = this.CollisionBoxList.Count;
    Cuboidd[] cuboids = this.CollisionBoxList.cuboids;
    double originalMotionY = motionY;
    this.collBlockPos.SetDimension(entityPos.Dimension);
    for (int index = 0; index < cuboids.Length && index < count; ++index)
    {
      motionY = cuboids[index].pushOutY(entityBox, motionY, ref direction);
      if (direction != EnumPushDirection.None)
      {
        collidedVertically = true;
        this.collBlockPos.Set(this.CollisionBoxList.positions[index]);
        this.CollisionBoxList.blocks[index].OnEntityCollide(world, entity, this.collBlockPos, direction == EnumPushDirection.Negative ? BlockFacing.UP : BlockFacing.DOWN, this.tmpPosDelta.Set(motionX, motionY, motionZ), !entity.CollidedVertically);
      }
    }
    entityBox.Translate(0.0, motionY, 0.0);
    entity.CollidedVertically = collidedVertically;
    if (collidedVertically && Math.Abs(motionY - originalMotionY) > marginOfError)
      motionY += yMargin;
    bool hasRemainingCollisions = false;
    entityBox.Translate(motionX, 0.0, motionZ);
    foreach (Cuboidd collisionBox in this.CollisionBoxList)
    {
      if (collisionBox.Intersects(entityBox))
      {
        hasRemainingCollisions = true;
        break;
      }
    }
    entityBox.Translate(-motionX, 0.0, -motionZ);
    bool collidedHorizontally = false;
    if (hasRemainingCollisions)
    {
      for (int index = 0; index < cuboids.Length && index < count; ++index)
      {
        motionX = cuboids[index].pushOutX(entityBox, motionX, ref direction);
        if (direction != EnumPushDirection.None)
        {
          collidedHorizontally = true;
          this.collBlockPos.Set(this.CollisionBoxList.positions[index]);
          this.CollisionBoxList.blocks[index].OnEntityCollide(world, entity, this.collBlockPos, direction == EnumPushDirection.Negative ? BlockFacing.EAST : BlockFacing.WEST, this.tmpPosDelta.Set(motionX, motionY, motionZ), !entity.CollidedHorizontally);
        }
      }
      entityBox.Translate(motionX, 0.0, 0.0);
      for (int index = 0; index < cuboids.Length && index < count; ++index)
      {
        motionZ = cuboids[index].pushOutZ(entityBox, motionZ, ref direction);
        if (direction != EnumPushDirection.None)
        {
          collidedHorizontally = true;
          this.collBlockPos.Set(this.CollisionBoxList.positions[index]);
          this.CollisionBoxList.blocks[index].OnEntityCollide(world, entity, this.collBlockPos, direction == EnumPushDirection.Negative ? BlockFacing.SOUTH : BlockFacing.NORTH, this.tmpPosDelta.Set(motionX, motionY, motionZ), !entity.CollidedHorizontally);
        }
      }
    }
    entity.CollidedHorizontally = collidedHorizontally;
    if (motionY > 0.0 && entity.CollidedVertically) motionY -= entity.LadderFixDelta;

    double num12 = motionX - xMargin;
    double num13 = motionY - yMargin;
    double num14 = motionZ - zMargin;
    newPosition.Set(pos.X + num12, pos.Y + num13, pos.Z + num14);
  }

  protected virtual void GenerateCollisionBoxList(
    IBlockAccessor blockAccessor,
    double motionX,
    double motionY,
    double motionZ,
    float stepHeight,
    float yExtra,
    TagSet porousTags,
    TagSet semiporousTags)
  {
    int num1 = this.minPos.SetAndEquals((int) (this.entityBox.X1 + Math.Min(0.0, motionX)), (int) (this.entityBox.Y1 + Math.Min(0.0, motionY) - (double) yExtra), (int) (this.entityBox.Z1 + Math.Min(0.0, motionZ))) ? 1 : 0;
    double num2 = Math.Max(this.entityBox.Y1 + (double) stepHeight, this.entityBox.Y2);
    int num3 = this.maxPos.SetAndEquals((int) (this.entityBox.X2 + Math.Max(0.0, motionX)), (int) (num2 + Math.Max(0.0, motionY)), (int) (this.entityBox.Z2 + Math.Max(0.0, motionZ))) ? 1 : 0;
    if ((num1 & num3) != 0)
      return;
    this.CollisionBoxList.Clear();
    blockAccessor.WalkBlocks(this.minPos, this.maxPos, (block, x, y, z) =>
    {
      if ( porousTags.Overlaps(block.Tags) ||  semiporousTags.Overlaps(block.Tags) ) return;
      
      if (block is BlockMultiblock multiblock)
      {
        Block multiblockpart = blockAccessor.GetBlock(multiblock.GetControlBlockPos(new BlockPos(x, y, z)));
        if ( porousTags.Overlaps(multiblockpart.Tags) || semiporousTags.Overlaps(multiblockpart.Tags)) return;
      }
      
      Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, this.tmpPos.Set(x, y, z));
      if (collisionBoxes == null) return;
      
      this.CollisionBoxList.Add(collisionBoxes, x, y, z, block);
    }, true);
  }
  
  public bool GetCollidingCollisionBox(
    IBlockAccessor blockAccessor,
    Cuboidf entityBoxRel,
    Vec3d pos,
    ref Cuboidd intoCuboid,
    TagSet porousTags,
    TagSet semiporousTags,
    bool alsoCheckTouch = true,
    int dimension = 0)
  {
    BlockPos checkBlockPos = new BlockPos(dimension);
    Vec3d offset = new Vec3d();
    Cuboidd cuboidd = entityBoxRel.ToDouble().Translate(pos);
    cuboidd.Y1 = Math.Round(cuboidd.Y1, 5);
    int num1 = (int) (entityBoxRel.X1 + pos.X);
    int num2 = (int) (entityBoxRel.Y1 + pos.Y - 1.0);
    int z = (int) (entityBoxRel.Z1 + pos.Z);
    int num3 = (int) Math.Ceiling(entityBoxRel.X2 + pos.X);
    int num4 = (int) Math.Ceiling(entityBoxRel.Y2 + pos.Y);
    int num5 = (int) Math.Ceiling(entityBoxRel.Z2 + pos.Z);
    Block checkBlock; 
    for (int y = num2; y <= num4; ++y)
    {
      for (int x = num1; x <= num3; ++x)
      {
        checkBlockPos.Set(x, y, z);
        offset.Set(x, y, z);
        for (int index1 = z; index1 <= num5; ++index1)
        {
          checkBlockPos.Z = index1;
          checkBlock = blockAccessor.GetBlock(checkBlockPos, 4);
          if ( porousTags.Overlaps(checkBlock.Tags) ||  semiporousTags.Overlaps(checkBlock.Tags) ) return false;
      
          if (checkBlock is BlockMultiblock multiblock)
          {
            Block multiblockpart = blockAccessor.GetBlock(multiblock.GetControlBlockPos(new BlockPos(x, y, z)));
            if ( porousTags.Overlaps(multiblockpart.Tags) || semiporousTags.Overlaps(multiblockpart.Tags)) return false;
          }
          
          Cuboidf[] collisionBoxes = checkBlock.GetCollisionBoxes(blockAccessor, checkBlockPos);
          if (collisionBoxes != null)
          {
            offset.Z = index1;
            for (int index2 = 0; index2 < collisionBoxes.Length; ++index2)
            {
              Cuboidf cuboidf = collisionBoxes[index2];
              if (cuboidf != null && (alsoCheckTouch ? (cuboidd.IntersectsOrTouches(cuboidf, offset) ? 1 : 0) : (cuboidd.Intersects(cuboidf, offset) ? 1 : 0)) != 0)
              {
                intoCuboid.Set(cuboidf).Translate(checkBlockPos);
                return true;
              }
            }
          }
        }
      }
    }
    return false;
  }
  
  public bool IsCollidingWithSemiporousBlock(
    IBlockAccessor blockAccessor,
    Cuboidf entityBoxRel,
    Vec3d pos,
    TagSet porousTags)
  {
    return GetCollidingBlock(blockAccessor, entityBoxRel, pos, porousTags) != null;
  }

  public Block GetCollidingBlock(
    IBlockAccessor blockAccessor,
    Cuboidf entityBoxRel,
    Vec3d pos,
    TagSet semiporousTags)
  {
    Cuboidd cuboidd = this.tmpBox.SetAndTranslate(entityBoxRel, pos);
    int x1 = (int) cuboidd.X1;
    int num = (int) cuboidd.Y1 - 1;
    int z1 = (int) cuboidd.Z1;
    int x2 = (int) cuboidd.X2;
    int y2 = (int) cuboidd.Y2;
    int z2 = (int) cuboidd.Z2;
    cuboidd.Y1 = Math.Round(cuboidd.Y1, 5);
    BlockPos blockPos = this.blockPos;
    Vec3d blockPosVec = this.blockPosVec;
    for (int y = num; y <= y2; ++y)
    {
      blockPos.SetAndCorrectDimension(x1, y, z1);
      blockPosVec.Set(x1, y, z1);
      for (int index1 = x1; index1 <= x2; ++index1)
      {
        blockPos.X = index1;
        blockPosVec.X = index1;
        for (int index2 = z1; index2 <= z2; ++index2)
        {
          blockPos.Z = index2;
          Block block = blockAccessor.GetBlock(blockPos, 4);
          if ( ! semiporousTags.Overlaps(block.Tags) ) continue;
      
          if (block is BlockMultiblock multiblock)
          {
            Block multiblockpart = blockAccessor.GetBlock(multiblock.GetControlBlockPos(blockPos));
            if ( ! semiporousTags.Overlaps(multiblockpart.Tags)) continue;
          }
          
          Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, blockPos);
          if (collisionBoxes != null && collisionBoxes.Length != 0)
          {
            blockPosVec.Z = index2;
            for (int index3 = 0; index3 < collisionBoxes.Length; ++index3)
            {
              Cuboidf other = collisionBoxes[index3];
              if (other != null && cuboidd.Intersects(other, blockPosVec))
                return block;
            }
          }
        }
      }
    }
    return null;
  }
}
