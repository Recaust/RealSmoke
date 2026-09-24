using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RealSmoke;

public class RSCollisionTester
{
  private const double MotionMargin = 0.0001;
  public CachedCuboidListFaster CollisionBoxList = new CachedCuboidListFaster();
  public Cuboidd entityBox = new Cuboidd();
  public BlockPos tmpPos = new BlockPos(0);
  public BlockPos minPos = new BlockPos(0);
  public BlockPos maxPos = new BlockPos(0);
  public Vec3d pos = new Vec3d();
  private readonly Cuboidd tmpBox = new Cuboidd();
  private readonly BlockPos blockPos = new BlockPos(3);
  private readonly Vec3d blockPosVec = new Vec3d();
  private readonly BlockPos controlPos = new BlockPos(0);
  private readonly Action<Block, int, int, int> addWalkedBlock;
  private IBlockAccessor walkAccessor;
  private TagSet walkPorousTags;
  private TagSet walkSemiporousTags;

  public RSCollisionTester() => addWalkedBlock = AddWalkedBlock;
  
  public void ApplyParcelMovement(
    IBlockAccessor blockAccessor,
    Cuboidf parcelCollisionBox,
    Vec3d parcelPosition,
    Vec3d parcelVelocity,
    float deltaTime,
    TagSet porousTags,
    TagSet semiporousTags,
    ref Vec3d newPosition,
    out bool collidedHorizontally,
    out bool collidedVertically,
    float stepHeight = 0.1f,
    float yExtra = 1f)
  {
    this.minPos.SetDimension(0);
    Vec3d position = this.pos;
    Cuboidd parcelBox = this.entityBox;
    position.Set(parcelPosition);
    parcelBox.SetAndTranslate(parcelCollisionBox, position.X, position.Y, position.Z);
    double xMagnitude = parcelVelocity.X * deltaTime;
    double yMagnitude = parcelVelocity.Y * deltaTime;
    double zMagnitude = parcelVelocity.Z * deltaTime;
    double xMargin = MotionMarginFor(xMagnitude);
    double yMargin = MotionMarginFor(yMagnitude);
    double zMargin = MotionMarginFor(zMagnitude);
    double motionX = xMagnitude + xMargin;
    double motionY = yMagnitude + yMargin;
    double motionZ = zMagnitude + zMargin;
    GenerateCollisionBoxList(blockAccessor, motionX, motionY, motionZ, stepHeight, yExtra, porousTags, semiporousTags);

    EnumPushDirection direction = EnumPushDirection.None;
    collidedVertically = false;
    int count = CollisionBoxList.Count;
    Cuboidd[] cuboids = CollisionBoxList.cuboids;
    double originalMotionY = motionY;
    for (int index = 0; index < cuboids.Length && index < count; index++)
    {
      motionY = cuboids[index].pushOutY(parcelBox, motionY, ref direction);
      collidedVertically |= direction != EnumPushDirection.None;
    }

    parcelBox.Translate(0.0, motionY, 0.0);
    if (collidedVertically && Math.Abs(motionY - originalMotionY) > MotionMargin)
      motionY += yMargin;

    ResolveParcelHorizontalMotion(parcelBox, cuboids, count, ref motionX, ref motionZ, out collidedHorizontally);

    newPosition.Set(position.X + motionX - xMargin, position.Y + motionY - yMargin, position.Z + motionZ - zMargin);
  }

  private static double MotionMarginFor(double magnitude)
  {
    if (magnitude > MotionMargin) return MotionMargin;
    if (magnitude < -MotionMargin) return -MotionMargin;
    return 0;
  }

  private static void ResolveParcelHorizontalMotion(Cuboidd parcelBox, Cuboidd[] obstacles, int obstacleCount,
    ref double motionX, ref double motionZ, out bool collided)
  {
    double movedX = 0;
    double movedZ = 0;
    double remainingX = motionX;
    double remainingZ = motionZ;
    collided = false;

    for (int pass = 0; pass < 3 && (remainingX != 0 || remainingZ != 0); pass++)
    {
      double firstContact = 1;
      bool hitX = false;
      bool hitZ = false;

      for (int index = 0; index < obstacleCount; index++)
      {
        Cuboidd obstacle = obstacles[index];
        if (parcelBox.Y1 >= obstacle.Y2 || parcelBox.Y2 <= obstacle.Y1) continue;

        if (obstacle.Intersects(parcelBox))
        {
          double parcelCenterX = (parcelBox.X1 + parcelBox.X2) / 2;
          double parcelCenterZ = (parcelBox.Z1 + parcelBox.Z2) / 2;
          bool enteringX = parcelCenterX <= obstacle.X1 && remainingX > 0
            || parcelCenterX >= obstacle.X2 && remainingX < 0;
          bool enteringZ = parcelCenterZ <= obstacle.Z1 && remainingZ > 0
            || parcelCenterZ >= obstacle.Z2 && remainingZ < 0;
          if (enteringX || enteringZ)
          {
            firstContact = 0;
            hitX |= enteringX;
            hitZ |= enteringZ;
          }
          continue;
        }

        if (!SweepAxis(parcelBox.X1, parcelBox.X2, obstacle.X1, obstacle.X2, remainingX,
              out double enterX, out double leaveX)
            || !SweepAxis(parcelBox.Z1, parcelBox.Z2, obstacle.Z1, obstacle.Z2, remainingZ,
              out double enterZ, out double leaveZ)) continue;

        double contact = Math.Max(enterX, enterZ);
        if (contact < 0 || contact > firstContact || contact > Math.Min(leaveX, leaveZ)) continue;

        if (contact < firstContact)
        {
          firstContact = contact;
          hitX = false;
          hitZ = false;
        }
        hitX |= enterX >= enterZ;
        hitZ |= enterZ >= enterX;
      }

      double stepX = remainingX * firstContact;
      double stepZ = remainingZ * firstContact;
      parcelBox.Translate(stepX, 0, stepZ);
      movedX += stepX;
      movedZ += stepZ;
      if (!hitX && !hitZ) break;

      collided = true;
      remainingX = hitX ? 0 : remainingX * (1 - firstContact);
      remainingZ = hitZ ? 0 : remainingZ * (1 - firstContact);
    }

    motionX = movedX;
    motionZ = movedZ;
  }

  private static bool SweepAxis(double boxStart, double boxEnd, double obstacleStart, double obstacleEnd,
    double motion, out double enter, out double leave)
  {
    if (motion == 0)
    {
      enter = double.NegativeInfinity;
      leave = double.PositiveInfinity;
      return boxStart < obstacleEnd && boxEnd > obstacleStart;
    }

    double first = (obstacleStart - boxEnd) / motion;
    double second = (obstacleEnd - boxStart) / motion;
    enter = Math.Min(first, second);
    leave = Math.Max(first, second);
    return true;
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
    walkAccessor = blockAccessor;
    walkPorousTags = porousTags;
    walkSemiporousTags = semiporousTags;
    blockAccessor.WalkBlocks(this.minPos, this.maxPos, addWalkedBlock, true);
  }

  private void AddWalkedBlock(Block block, int x, int y, int z)
  {
    this.tmpPos.Set(x, y, z);
    if (IsPorous(walkAccessor, block, this.tmpPos, walkPorousTags, walkSemiporousTags)) return;

    Cuboidf[] collisionBoxes = block.GetCollisionBoxes(walkAccessor, this.tmpPos);
    if (collisionBoxes == null) return;

    this.CollisionBoxList.Add(collisionBoxes, x, y, z, block);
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
    Cuboidd probeBox = this.tmpBox.SetAndTranslate(entityBoxRel, pos);
    probeBox.Y1 = Math.Round(probeBox.Y1, 5);
    int minX = (int) probeBox.X1;
    int minY = (int) (probeBox.Y1 - 1.0);
    int minZ = (int) probeBox.Z1;
    int maxX = (int) Math.Ceiling(probeBox.X2);
    int maxY = (int) Math.Ceiling(probeBox.Y2);
    int maxZ = (int) Math.Ceiling(probeBox.Z2);
    BlockPos checkPos = this.blockPos;
    Vec3d checkOrigin = this.blockPosVec;
    checkPos.SetDimension(dimension);
    for (int y = minY; y <= maxY; ++y)
    {
      for (int x = minX; x <= maxX; ++x)
      {
        for (int z = minZ; z <= maxZ; ++z)
        {
          checkPos.Set(x, y, z);
          Block checkBlock = blockAccessor.GetBlock(checkPos, BlockLayersAccess.MostSolid);
          if (IsPorous(blockAccessor, checkBlock, checkPos, porousTags, semiporousTags)) continue;

          Cuboidf[] collisionBoxes = checkBlock.GetCollisionBoxes(blockAccessor, checkPos);
          if (collisionBoxes == null) continue;

          checkOrigin.Set(x, y, z);
          foreach (Cuboidf collisionBox in collisionBoxes)
          {
            if (collisionBox == null) continue;
            bool colliding = alsoCheckTouch
              ? probeBox.IntersectsOrTouches(collisionBox, checkOrigin)
              : probeBox.Intersects(collisionBox, checkOrigin);
            if (!colliding) continue;

            intoCuboid.Set(collisionBox).Translate(checkPos);
            return true;
          }
        }
      }
    }
    return false;
  }

  private bool IsPorous(IBlockAccessor blockAccessor, Block block, BlockPos position, TagSet porousTags,
    TagSet semiporousTags)
  {
    if (HasAnyTag(block, porousTags, semiporousTags)) return true;
    return block is BlockMultiblock multiblock
           && HasAnyTag(ControlBlockOf(blockAccessor, multiblock, position), porousTags, semiporousTags);
  }

  private static bool HasAnyTag(Block block, TagSet first, TagSet second) =>
    first.Overlaps(block.Tags) || second.Overlaps(block.Tags);

  private Block ControlBlockOf(IBlockAccessor blockAccessor, BlockMultiblock multiblock, BlockPos partPosition)
  {
    controlPos.Set(partPosition.X, partPosition.Y, partPosition.Z).Add(multiblock.OffsetInv);
    controlPos.SetDimension(partPosition.dimension);
    return blockAccessor.GetBlock(controlPos);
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
            Block multiblockpart = ControlBlockOf(blockAccessor, multiblock, blockPos);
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
