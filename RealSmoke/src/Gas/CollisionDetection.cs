using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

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
  
  public void ApplyTerrainCollision(
    Entity entity,
    EntityPos entityPos,
    float dtFactor,
    ref Vec3d newPosition,
    BlockTagArray porousTags,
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
    double xMagnitude = entityPos.Motion.X * (double) dtFactor;
    double yMagnitude = entityPos.Motion.Y * (double) dtFactor;
    double zMagnitude = entityPos.Motion.Z * (double) dtFactor;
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
    this.GenerateCollisionBoxList(world.BlockAccessor, motionX, motionY, motionZ, stepHeight, yExtra, entityPos.Dimension, porousTags);
    bool flag1 = false;
    int count = this.CollisionBoxList.Count;
    Cuboidd[] cuboids = this.CollisionBoxList.cuboids;
    double num11 = motionY;
    this.collBlockPos.SetDimension(entityPos.Dimension);
    for (int index = 0; index < cuboids.Length && index < count; ++index)
    {
      motionY = cuboids[index].pushOutY(entityBox, motionY, ref direction);
      if (direction != EnumPushDirection.None)
      {
        flag1 = true;
        this.collBlockPos.Set(this.CollisionBoxList.positions[index]);
        this.CollisionBoxList.blocks[index].OnEntityCollide(world, entity, this.collBlockPos, direction == EnumPushDirection.Negative ? BlockFacing.UP : BlockFacing.DOWN, this.tmpPosDelta.Set(motionX, motionY, motionZ), !entity.CollidedVertically);
      }
    }
    entityBox.Translate(0.0, motionY, 0.0);
    entity.CollidedVertically = flag1;
    if (flag1 && Math.Abs(motionY - num11) > marginOfError)
      motionY += yMargin;
    bool flag2 = false;
    entityBox.Translate(motionX, 0.0, motionZ);
    foreach (Cuboidd collisionBox in this.CollisionBoxList)
    {
      if (collisionBox.Intersects(entityBox))
      {
        flag2 = true;
        break;
      }
    }
    entityBox.Translate(-motionX, 0.0, -motionZ);
    bool flag3 = false;
    if (flag2)
    {
      for (int index = 0; index < cuboids.Length && index < count; ++index)
      {
        motionX = cuboids[index].pushOutX(entityBox, motionX, ref direction);
        if (direction != EnumPushDirection.None)
        {
          flag3 = true;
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
          flag3 = true;
          this.collBlockPos.Set(this.CollisionBoxList.positions[index]);
          this.CollisionBoxList.blocks[index].OnEntityCollide(world, entity, this.collBlockPos, direction == EnumPushDirection.Negative ? BlockFacing.SOUTH : BlockFacing.NORTH, this.tmpPosDelta.Set(motionX, motionY, motionZ), !entity.CollidedHorizontally);
        }
      }
    }
    entity.CollidedHorizontally = flag3;
    if (motionY > 0.0 && entity.CollidedVertically)
      motionY -= entity.LadderFixDelta;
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
    int dimension,
    BlockTagArray porousTags)
  {
    int num1 = this.minPos.SetAndEquals((int) (this.entityBox.X1 + Math.Min(0.0, motionX)), (int) (this.entityBox.Y1 + Math.Min(0.0, motionY) - (double) yExtra), (int) (this.entityBox.Z1 + Math.Min(0.0, motionZ))) ? 1 : 0;
    double num2 = Math.Max(this.entityBox.Y1 + (double) stepHeight, this.entityBox.Y2);
    int num3 = this.maxPos.SetAndEquals((int) (this.entityBox.X2 + Math.Max(0.0, motionX)), (int) (num2 + Math.Max(0.0, motionY)), (int) (this.entityBox.Z2 + Math.Max(0.0, motionZ))) ? 1 : 0;
    if ((num1 & num3) != 0)
      return;
    this.CollisionBoxList.Clear();
    blockAccessor.WalkBlocks(this.minPos, this.maxPos, (Action<Block, int, int, int>) ((block, x, y, z) =>
    {
      if ( block.Tags.ContainsAll(porousTags) ) return;
      Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, this.tmpPos.Set(x, y, z));
      if (collisionBoxes == null) return;
      this.CollisionBoxList.Add(collisionBoxes, x, y, z, block);
    }), true);
  }
  
  public bool GetCollidingCollisionBox(
    IBlockAccessor blockAccessor,
    Cuboidf entityBoxRel,
    Vec3d pos,
    ref Cuboidd intoCuboid,
    BlockTagArray porousTags,
    bool alsoCheckTouch = true,
    int dimension = 0)
  {
    BlockPos blockPos = new BlockPos(dimension);
    Vec3d offset = new Vec3d();
    Cuboidd cuboidd = entityBoxRel.ToDouble().Translate((IVec3) pos);
    cuboidd.Y1 = Math.Round(cuboidd.Y1, 5);
    int num1 = (int) ((double) entityBoxRel.X1 + pos.X);
    int num2 = (int) ((double) entityBoxRel.Y1 + pos.Y - 1.0);
    int z = (int) ((double) entityBoxRel.Z1 + pos.Z);
    int num3 = (int) Math.Ceiling((double) entityBoxRel.X2 + pos.X);
    int num4 = (int) Math.Ceiling((double) entityBoxRel.Y2 + pos.Y);
    int num5 = (int) Math.Ceiling((double) entityBoxRel.Z2 + pos.Z);
    Block checkBlock; 
    for (int y = num2; y <= num4; ++y)
    {
      for (int x = num1; x <= num3; ++x)
      {
        blockPos.Set(x, y, z);
        offset.Set((double) x, (double) y, (double) z);
        for (int index1 = z; index1 <= num5; ++index1)
        {
          blockPos.Z = index1;
          checkBlock = blockAccessor.GetBlock(blockPos, 4);
          if ( checkBlock.Tags.ContainsAll(porousTags) ) continue;
          Cuboidf[] collisionBoxes = checkBlock.GetCollisionBoxes(blockAccessor, blockPos);
          if (collisionBoxes != null)
          {
            offset.Z = (double) index1;
            for (int index2 = 0; index2 < collisionBoxes.Length; ++index2)
            {
              Cuboidf cuboidf = collisionBoxes[index2];
              if (cuboidf != null && (alsoCheckTouch ? (cuboidd.IntersectsOrTouches(cuboidf, offset) ? 1 : 0) : (cuboidd.Intersects(cuboidf, offset) ? 1 : 0)) != 0)
              {
                intoCuboid.Set(cuboidf).Translate((IVec3) blockPos);
                return true;
              }
            }
          }
        }
      }
    }
    return false;
  }
}
