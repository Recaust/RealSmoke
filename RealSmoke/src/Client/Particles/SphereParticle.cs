using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public class SphereParticle : ParticleBase
{
    public const int FloatsPerInstance = 11;
    public const int BytesPerInstance = 12;

    public static readonly int[] FloatInterleaveSizes = [3, 4, 4];
    public static readonly int[] FloatInterleaveOffsets = [0, 12, 28];
    public static readonly int[] ByteInterleaveSizes = [4, 4, 4];
    public static readonly int[] ByteInterleaveOffsets = [0, 4, 8];

    private const byte SlowTickInterval = SphereParticleSlowSchedule.TickInterval - 1;
    private const double CollisionTravelShare = 0.999;
    private static readonly Vec3f UprightAxis = new Vec3f(0, 1, 0);

    public readonly Vec3f SpinAxis = new Vec3f(0, 1, 0);
    public float SpinAngle;
    public float RollMultiplier;
    public float Radius = SphereParticleMesh.UnitRadius;
    public float StartRadius = SphereParticleMesh.UnitRadius;
    public float GrowthRate;
    public float PersistentDepth;
    public float SteamDepth;
    public float SteamEvaporationSeconds;
    public byte HighlightRed;
    public byte HighlightGreen;
    public byte HighlightBlue;
    public byte HighlightShare;
    public float Buoyancy;
    public float NoiseSeed;
    public byte ContentLayer;
    public int OcclusionMask;
    public bool IsDrawn;
    public SphereParticleFollowing Following;

    private readonly BlockPos maskedBlock = new BlockPos(0);
    private readonly BlockPos neighborBlock = new BlockPos(0);
    private bool hasMaskedBlock;
    private bool hasOcclusionMask;

    public void Reset(double positionX, double positionY, double positionZ,
        float velocityX, float velocityY, float velocityZ, float radius, float lifeLength)
    {
        Position.Set(positionX, positionY, positionZ);
        Velocity.Set(velocityX, velocityY, velocityZ);
        Radius = radius;
        StartRadius = radius;
        GrowthRate = 0;
        Buoyancy = 0;
        PersistentDepth = 0;
        SteamDepth = 0;
        SteamEvaporationSeconds = 0;
        HighlightRed = HighlightGreen = HighlightBlue = HighlightShare = 0;
        LifeLength = lifeLength;
        SecondsAlive = 0;
        SpinAngle = 0;
        SpinAxis.Set(UprightAxis);
        NoiseSeed = 0;
        ContentLayer = 0;
        OcclusionMask = 0;
        IsDrawn = false;
        Following = default;
        hasMaskedBlock = false;
        hasOcclusionMask = false;
        prevPosDeltaX = prevPosDeltaY = prevPosDeltaZ = 0;
        prevPosAdvance = 0;
        accum = 0;
        tickCount = 0;
        Alive = true;
    }

    public void OnSpawned(ParticlePhysics physicsSim, long spawnOrdinal)
    {
        try
        {
            SlowTick(physicsSim);
        }
        catch (Exception)
        {
            Alive = false;
        }
        tickCount = SphereParticleSlowSchedule.InitialCounter(spawnOrdinal);
    }

    public void TickFollowing(in SphereParticleFollowStep step, SphereParcelSnapshot parcels, float snapshotAge,
        ICoreClientAPI api, ParticlePhysics physicsSim)
    {
        float nextRadius = SphereParticleMotion.RadiusAt(StartRadius, GrowthRate, SecondsAlive + step.Seconds);
        Following.Advance(parcels, snapshotAge, Position, nextRadius, step, Velocity);
        TickNow(step.Seconds, step.Seconds, api, physicsSim);
    }

    // This runs on the particle thread, but the collision boxes of doors, trapdoors and rotatable
    // blocks come from block entities that the main thread replaces as chunks load and doors swing,
    // so a read can land mid-change and throw. Losing one particle is invisible; an exception
    // escaping this thread takes the whole client down.
    public override void TickNow(float dt, float physicsdt, ICoreClientAPI api, ParticlePhysics physicsSim)
    {
        try
        {
            Advance(dt, api, physicsSim);
        }
        catch (Exception)
        {
            Alive = false;
        }
    }

    public override void UpdateBuffers(
        MeshData buffer, Vec3d cameraPos, ref int posPosition, ref int rgbaPosition, ref int flagPosition)
    {
        float interpolationBack = 1f - prevPosAdvance;
        float[] instanceFloats = buffer.CustomFloats.Values;

        instanceFloats[posPosition++] = (float)(Position.X - prevPosDeltaX * interpolationBack - cameraPos.X);
        instanceFloats[posPosition++] = (float)(Position.Y - prevPosDeltaY * interpolationBack - cameraPos.Y);
        instanceFloats[posPosition++] = (float)(Position.Z - prevPosDeltaZ * interpolationBack - cameraPos.Z);

        // A sphere scales uniformly, so one of the four scale channels carries the whole size and
        // the others carry what would otherwise need floats of their own: the noise seed, the mask
        // of solid neighbors the fragment shader clips the particle against, and the smoke content
        // whose noise layer shapes it.
        instanceFloats[posPosition++] = SphereParticleMotion.RenderDiameter(Radius);
        instanceFloats[posPosition++] = NoiseSeed;
        instanceFloats[posPosition++] = SphereParticleOcclusion.EncodeMask(OcclusionMask);
        instanceFloats[posPosition++] = ContentLayer;

        WriteSpinAxis(instanceFloats, ref posPosition);
        instanceFloats[posPosition++] = SpinAngle;

        byte[] instanceBytes = buffer.CustomBytes.Values;
        instanceBytes[rgbaPosition++] = (byte)lightrgbs;
        instanceBytes[rgbaPosition++] = (byte)(lightrgbs >> 8);
        instanceBytes[rgbaPosition++] = (byte)(lightrgbs >> 16);
        instanceBytes[rgbaPosition++] = (byte)(lightrgbs >> 24);
        instanceBytes[rgbaPosition++] = ColorBlue;
        instanceBytes[rgbaPosition++] = ColorGreen;
        instanceBytes[rgbaPosition++] = ColorRed;
        instanceBytes[rgbaPosition++] = ColorAlpha;
        instanceBytes[rgbaPosition++] = HighlightBlue;
        instanceBytes[rgbaPosition++] = HighlightGreen;
        instanceBytes[rgbaPosition++] = HighlightRed;
        instanceBytes[rgbaPosition++] = HighlightShare;

        buffer.Flags[flagPosition++] = VertexFlags;
    }

    private void Advance(float dt, ICoreClientAPI api, ParticlePhysics physicsSim)
    {
        SecondsAlive += dt;
        if (SecondsAlive >= LifeLength || Following.OpacityMultiplier <= 0)
        {
            Alive = false;
            return;
        }

        float ageFraction = SphereParticleMotion.AgeFraction(SecondsAlive, LifeLength);
        Radius = SphereParticleMotion.RadiusAt(StartRadius, GrowthRate, SecondsAlive);
        float depth = SphereParticleMotion.OpticalDepth(PersistentDepth, RemainingSteamDepth(), StartRadius, Radius);
        float opacity = SphereParticleMotion.OpacityAt(depth, ageFraction) * Following.OpacityMultiplier;
        IsDrawn = SphereParticleMotion.ShouldDraw(IsDrawn, opacity);
        ColorAlpha = SphereParticleMotion.DrawnAlpha(IsDrawn, opacity);

        if (!Following.IsAttached) Velocity.Y += Buoyancy * dt;

        double previousX = Position.X;
        double previousY = Position.Y;
        double previousZ = Position.Z;
        motion.Set(Velocity.X * dt, Velocity.Y * dt, Velocity.Z * dt);
        if (Following.IsAttached)
        {
            if (!Following.IsStopped) MoveWithParcelCollision(physicsSim, dt);
        }
        else
        {
            updatePositionWithCollision(dt, api, physicsSim, SphereParticleMotion.CollisionSize);
        }
        motion.Set((float)(Position.X - previousX), (float)(Position.Y - previousY), (float)(Position.Z - previousZ));
        SpinAngle = SphereParticleMotion.AdvanceRoll(SpinAngle, motion.Length(), Radius, RollMultiplier, dt);

        tickCount++;
        if (tickCount > SlowTickInterval)
        {
            SlowTick(physicsSim);
        }
    }

    private void MoveWithParcelCollision(ParticlePhysics physicsSim, float dt)
    {
        float requestedX = motion.X, requestedY = motion.Y, requestedZ = motion.Z;
        flags = physicsSim.UpdateMotion(Position, motion, SphereParticleMotion.CollisionSize);
        Position.X += motion.X * CollisionTravelShare;
        Position.Y += motion.Y * CollisionTravelShare;
        Position.Z += motion.Z * CollisionTravelShare;
        if (flags == 0)
        {
            Following.RecordCollisionSquared(0, 0, false, dt);
            return;
        }

        double requestedLengthSquared = (double)requestedX * requestedX
            + (double)requestedY * requestedY + (double)requestedZ * requestedZ;
        double removedX = requestedX - motion.X, removedY = requestedY - motion.Y, removedZ = requestedZ - motion.Z;
        double removedLengthSquared = removedX * removedX + removedY * removedY + removedZ * removedZ;
        Following.RecordCollisionSquared(requestedLengthSquared, removedLengthSquared, true, dt);
    }

    private void SlowTick(ParticlePhysics physicsSim)
    {
        tickCount = 0;

        int blockX = (int)Math.Floor(Position.X);
        int blockY = (int)Math.Floor(Position.Y);
        int blockZ = (int)Math.Floor(Position.Z);

        lightrgbs = physicsSim.BlockAccess.GetLightRGBsAsInt(blockX, blockY, blockZ);

        if (physicsSim.BlockAccess.GetBlock(neighborBlock.Set(blockX, blockY, blockZ),
                BlockLayersAccess.Fluid).IsLiquid())
        {
            Alive = false;
            return;
        }

        bool sameCellAsLastTime = hasMaskedBlock
                                  && maskedBlock.X == blockX
                                  && maskedBlock.Y == blockY
                                  && maskedBlock.Z == blockZ;

        if (!sameCellAsLastTime)
        {
            maskedBlock.Set(blockX, blockY, blockZ);
            hasMaskedBlock = true;
            hasOcclusionMask = false;
            OcclusionMask = 0;

            if (CenterHasSunkIntoTerrain(physicsSim))
            {
                Alive = false;
                return;
            }
        }

        // A particle too small to cross out of its own cell is clipped by none of its neighbors, and
        // reading them costs a block lookup each. Particles are released far smaller than a block, so
        // deferring this until one has grown is what keeps eighteen lookups off every spawn.
        if (hasOcclusionMask
            || !SphereParticleOcclusion.ReachesNeighboringCell(
                Radius,
                SphereParticleOcclusion.OffsetWithinBlock(Position.X),
                SphereParticleOcclusion.OffsetWithinBlock(Position.Y),
                SphereParticleOcclusion.OffsetWithinBlock(Position.Z)))
        {
            return;
        }

        RebuildOcclusionMask(physicsSim);
        hasOcclusionMask = true;
    }

    // Nothing pushes a particle back out of a block it is already inside, so one that spawned in
    // terrain, was overtaken by a placed block, or crossed a thin one in a single step would sail
    // on through the world. It is buried where no one can see it, so it is killed instead.
    private bool CenterHasSunkIntoTerrain(ParticlePhysics physicsSim)
    {
        Block block = physicsSim.BlockAccess.GetBlock(maskedBlock, BlockLayersAccess.MostSolid);

        return SphereParticleOcclusion.ContainsPoint(
            block?.GetParticleCollisionBoxes(physicsSim.BlockAccess, maskedBlock),
            SphereParticleOcclusion.OffsetWithinBlock(Position.X),
            SphereParticleOcclusion.OffsetWithinBlock(Position.Y),
            SphereParticleOcclusion.OffsetWithinBlock(Position.Z));
    }

    private void RebuildOcclusionMask(ParticlePhysics physicsSim)
    {
        int mask = 0;

        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (SphereParticleOcclusion.BitFor(dx, dy, dz) == SphereParticleOcclusion.NoCell)
                    {
                        continue;
                    }

                    neighborBlock.Set(maskedBlock.X + dx, maskedBlock.Y + dy, maskedBlock.Z + dz);
                    Block block = physicsSim.BlockAccess.GetBlock(neighborBlock, BlockLayersAccess.MostSolid);

                    if (SphereParticleOcclusion.FillsWholeCell(
                            block?.GetParticleCollisionBoxes(physicsSim.BlockAccess, neighborBlock)))
                    {
                        mask = SphereParticleOcclusion.WithSolid(mask, dx, dy, dz);
                    }
                }
            }
        }

        OcclusionMask = mask;
    }

    private float RemainingSteamDepth()
    {
        return SteamDepth * SphereParticleMotion.SteamRemaining(SecondsAlive, SteamEvaporationSeconds);
    }

    private void WriteSpinAxis(float[] instanceFloats, ref int posPosition)
    {
        float axisLength = SpinAxis.Length();
        bool axisIsValid = float.IsFinite(axisLength) && axisLength > float.Epsilon;
        Vec3f axis = axisIsValid ? SpinAxis : UprightAxis;

        instanceFloats[posPosition++] = axis.X;
        instanceFloats[posPosition++] = axis.Y;
        instanceFloats[posPosition++] = axis.Z;
    }
}

public static class SphereParticleSlowSchedule
{
    public const byte TickInterval = 3;

    public static byte InitialCounter(long spawnOrdinal) => (byte)(spawnOrdinal % TickInterval);
}
