using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public class SphereParticle : ParticleBase
{
    public const int FloatsPerInstance = 10;
    public const int BytesPerInstance = 8;

    public static readonly int[] FloatInterleaveSizes = [3, 3, 4];
    public static readonly int[] FloatInterleaveOffsets = [0, 12, 24];
    public static readonly int[] ByteInterleaveSizes = [4, 4];
    public static readonly int[] ByteInterleaveOffsets = [0, 4];

    private const byte SlowTickInterval = 2;
    private static readonly Vec3f UprightAxis = new Vec3f(0, 1, 0);

    public readonly Vec3f SpinAxis = new Vec3f(0, 1, 0);
    public readonly Vec3f RollReferenceAxis = new Vec3f(0, 1, 0);
    public float SpinAngle;
    public float RollMultiplier;
    public float Radius = SphereParticleMesh.UnitRadius;
    public float StartRadius = SphereParticleMesh.UnitRadius;
    public float GrowthRate;
    public float PeakOpacity = SphereParticleMotion.MaximumOpacity;
    public float Buoyancy;
    public float NoiseSeed;
    public int OcclusionMask;

    private readonly BlockPos maskedBlock = new BlockPos(0);
    private readonly BlockPos neighbourBlock = new BlockPos(0);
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
        PeakOpacity = SphereParticleMotion.MaximumOpacity;
        LifeLength = lifeLength;
        SecondsAlive = 0;
        SpinAngle = 0;
        SpinAxis.Set(UprightAxis);
        RollReferenceAxis.Set(UprightAxis);
        NoiseSeed = 0;
        OcclusionMask = 0;
        hasMaskedBlock = false;
        hasOcclusionMask = false;
        prevPosDeltaX = prevPosDeltaY = prevPosDeltaZ = 0;
        prevPosAdvance = 0;
        accum = 0;
        tickCount = 0;
        Alive = true;
    }

    public void OnSpawned(ParticlePhysics physicsSim)
    {
        SlowTick(physicsSim);
    }

    public override void TickNow(float dt, float physicsdt, ICoreClientAPI api, ParticlePhysics physicsSim)
    {
        SecondsAlive += dt;
        if (SecondsAlive >= LifeLength)
        {
            Alive = false;
            return;
        }

        float ageFraction = SphereParticleMotion.AgeFraction(SecondsAlive, LifeLength);
        Radius = SphereParticleMotion.RadiusAt(StartRadius, GrowthRate, ageFraction);
        ColorAlpha = (byte)SphereParticleMotion.OpacityAt(PeakOpacity, ageFraction);

        Velocity.Y += Buoyancy * dt;

        double previousX = Position.X;
        double previousY = Position.Y;
        double previousZ = Position.Z;
        motion.Set(Velocity.X * dt, Velocity.Y * dt, Velocity.Z * dt);
        updatePositionWithCollision(dt, api, physicsSim, SphereParticleMotion.CollisionSize);
        motion.Set((float)(Position.X - previousX), (float)(Position.Y - previousY), (float)(Position.Z - previousZ));
        SpinAngle = SphereParticleMotion.AdvanceRoll(SpinAngle, motion.Length(), Radius, RollMultiplier, dt);
        SphereParticleMotion.RollAxis(motion, RollReferenceAxis, SpinAxis);

        tickCount++;
        if (tickCount > SlowTickInterval)
        {
            SlowTick(physicsSim);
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

        // A sphere scales uniformly, so one of the three scale channels carries the whole size and
        // the other two carry what would otherwise need floats of their own: the noise seed, and the
        // mask of solid neighbours the fragment shader clips the puff against.
        instanceFloats[posPosition++] = SphereParticleMotion.RenderDiameter(Radius);
        instanceFloats[posPosition++] = NoiseSeed;
        instanceFloats[posPosition++] = SphereParticleOcclusion.EncodeMask(OcclusionMask);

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

        buffer.Flags[flagPosition++] = VertexFlags;
    }

    private void SlowTick(ParticlePhysics physicsSim)
    {
        tickCount = 0;

        int blockX = (int)Math.Floor(Position.X);
        int blockY = (int)Math.Floor(Position.Y);
        int blockZ = (int)Math.Floor(Position.Z);

        lightrgbs = physicsSim.BlockAccess.GetLightRGBsAsInt(blockX, blockY, blockZ);

        if (physicsSim.BlockAccess.GetBlock(neighbourBlock.Set(blockX, blockY, blockZ),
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

            if (CentreHasSunkIntoTerrain(physicsSim))
            {
                Alive = false;
                return;
            }
        }

        // A puff too small to cross out of its own cell is clipped by none of its neighbours, and
        // reading them costs a block lookup each. Puffs are released far smaller than a block, so
        // deferring this until one has grown is what keeps eighteen lookups off every spawn.
        if (hasOcclusionMask
            || !SphereParticleOcclusion.ReachesNeighbouringCell(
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
    // on through the world. It is buried where no one can see it, so it is retired instead.
    private bool CentreHasSunkIntoTerrain(ParticlePhysics physicsSim)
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

                    neighbourBlock.Set(maskedBlock.X + dx, maskedBlock.Y + dy, maskedBlock.Z + dz);
                    Block block = physicsSim.BlockAccess.GetBlock(neighbourBlock, BlockLayersAccess.MostSolid);

                    if (SphereParticleOcclusion.FillsWholeCell(
                            block?.GetParticleCollisionBoxes(physicsSim.BlockAccess, neighbourBlock)))
                    {
                        mask = SphereParticleOcclusion.WithSolid(mask, dx, dy, dz);
                    }
                }
            }
        }

        OcclusionMask = mask;
    }

    private void WriteSpinAxis(float[] instanceFloats, ref int posPosition)
    {
        float axisLength = SpinAxis.Length();
        bool axisIsUsable = float.IsFinite(axisLength) && axisLength > float.Epsilon;
        Vec3f axis = axisIsUsable ? SpinAxis : UprightAxis;

        instanceFloats[posPosition++] = axis.X;
        instanceFloats[posPosition++] = axis.Y;
        instanceFloats[posPosition++] = axis.Z;
    }
}
