using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeCollisionResolver
{
    private const float CollisionPadding = 0.1f;
    private const float CollisionBoxHalfWidth = 0.005f;
    private const float CollisionBoxHeight = 0.01f;
    private const float StepHeight = 0.1f;
    private const float VerticalSearchExtra = 1f;
    private const double MinimumObstructionDistance = 0.2;
    private const double ObstructionProbeSpacing = 0.2;
    private const float ObstructionProbeRadius = 0.105f;

    private readonly IBlockAccessor blockAccessor;
    private readonly RSCollisionTester collisionTester = new RSCollisionTester();
    private readonly TagSet porousTags;
    private readonly TagSet semiporousTags;
    private readonly Cuboidf collisionBox = new Cuboidf(
        -CollisionBoxHalfWidth,
        0,
        -CollisionBoxHalfWidth,
        CollisionBoxHalfWidth,
        CollisionBoxHeight,
        CollisionBoxHalfWidth);
    private readonly Cuboidf expandedCollisionBox;
    private readonly Vec3d positionScratch = new Vec3d();
    private readonly Vec3d velocityScratch = new Vec3d();
    private readonly Cuboidf obstructionProbe = new Cuboidf(
        -ObstructionProbeRadius, -ObstructionProbeRadius, -ObstructionProbeRadius,
        ObstructionProbeRadius, ObstructionProbeRadius, ObstructionProbeRadius);
    private Cuboidd obstructionScratch = new Cuboidd();
    private Vec3d resolvedPosition = new Vec3d();

    public SmokeCollisionResolver(ICoreServerAPI serverApi)
    {
        if (serverApi == null)
        {
            throw new ArgumentNullException(nameof(serverApi));
        }

        blockAccessor = serverApi.World.BlockAccessor;
        porousTags = serverApi.CollectibleTagRegistry.CreateTagSet("porous");
        semiporousTags = serverApi.CollectibleTagRegistry.CreateTagSet("semiporous");
        expandedCollisionBox = collisionBox.Clone();
        expandedCollisionBox.OmniGrowBy(CollisionPadding);
    }

    /// <summary>
    /// Reads position and velocity from the store, resolves collision against block geometry, and
    /// writes the result back in place. This is engine-bound — it calls the world block accessor —
    /// so it has no unit test; it is validated in game, per the testing boundary in AGENTS.md.
    /// </summary>
    public void Resolve(SmokeParcelStore store, int denseIndex, float deltaTime)
    {
        store.GetPosition(denseIndex, out double positionX, out double positionY, out double positionZ);
        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        if (!float.IsFinite(deltaTime) || deltaTime <= 0
            || !double.IsFinite(positionX) || !double.IsFinite(positionY) || !double.IsFinite(positionZ)
            || !double.IsFinite(velocityX) || !double.IsFinite(velocityY) || !double.IsFinite(velocityZ))
        {
            return;
        }

        positionScratch.Set(positionX, positionY, positionZ);
        bool isSemiporous = collisionTester.IsCollidingWithSemiporousBlock(
            blockAccessor,
            collisionBox,
            positionScratch,
            semiporousTags);

        double collisionVelocityX = velocityX;
        double collisionVelocityY = velocityY;
        double collisionVelocityZ = velocityZ;
        if (isSemiporous)
        {
            SmokeCollisionRules.ClampSemiporousVelocity(ref collisionVelocityX, ref collisionVelocityY, ref collisionVelocityZ);
        }

        velocityScratch.Set(collisionVelocityX, collisionVelocityY, collisionVelocityZ);
        collisionTester.ApplyParcelMovement(
            blockAccessor,
            expandedCollisionBox,
            positionScratch,
            velocityScratch,
            deltaTime,
            porousTags,
            semiporousTags,
            ref resolvedPosition,
            out bool collidedHorizontally,
            out bool collidedVertically,
            StepHeight,
            VerticalSearchExtra);
        double resolvedVelocityY = SmokeCollisionRules.PreserveVerticalMomentum(collisionVelocityY, velocityY);

        store.SetPreviousPosition(denseIndex, positionX, positionY, positionZ);
        store.SetPosition(denseIndex, resolvedPosition.X, resolvedPosition.Y, resolvedPosition.Z);
        store.SetVelocity(denseIndex, collisionVelocityX, resolvedVelocityY, collisionVelocityZ);
        store.SemiporousStates[denseIndex] = isSemiporous;
        store.CollisionStates[denseIndex] = collidedHorizontally || collidedVertically;
    }

    public bool IsObstructed(Vec3d first, Vec3d second)
    {
        double distance = first.DistanceTo(second);
        if (!double.IsFinite(distance) || distance < MinimumObstructionDistance) return false;

        int probeCount = Math.Max(1, (int)Math.Ceiling(distance / ObstructionProbeSpacing));
        for (int probeIndex = 1; probeIndex < probeCount; probeIndex++)
        {
            double fraction = (double)probeIndex / probeCount;
            positionScratch.Set(
                first.X + (second.X - first.X) * fraction,
                first.Y + (second.Y - first.Y) * fraction,
                first.Z + (second.Z - first.Z) * fraction);
            if (collisionTester.GetCollidingCollisionBox(
                blockAccessor, obstructionProbe, positionScratch, ref obstructionScratch,
                porousTags, semiporousTags, true))
            {
                return true;
            }
        }

        return false;
    }
}
