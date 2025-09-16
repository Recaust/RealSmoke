using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public class EntityBehaviorGasPhysics : PhysicsBehaviorBase, IPhysicsTickable
{
    public bool Ticking { get; set; }
    public Entity Entity => entity;
    private const float collisionPadding = 0.03f;
    protected Vec3d newPos = new Vec3d();
    private static float windSpeedFreq = 0.5f;
    private float sinceLastWindSpeed = 0.49f;
    public Vec3d lastWindSpeed = new Vec3d();
    private Vec3d _lastPosition = new Vec3d();
    private float _distanceTraveled = 0;
    private static Vec3d ZERO_VECTOR = new Vec3d(0, 0, 0);
    private float sinceLastTick = 0;
    private const float TICK_WAIT = 0.1f; // seconds between physics updates

    public EntityBehaviorGasPhysics(EntityGasBase entity) : base(entity) { }

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        Init();
        if (entity.Api is ICoreServerAPI coreServerAPI)
        {
            coreServerAPI.Server.AddPhysicsTickable(this);
        }
    }

    public void OnPhysicsTick(float dt)
    {
        sinceLastTick += dt;
        if (sinceLastTick < TICK_WAIT) return;
        dt = sinceLastTick;
        sinceLastTick = 0;
        
        EntityPos entityPosition = entity.SidedPos;
        Vec3d motion = entityPosition.Motion;
        
        motion.Y += VerticalAcceleration(dt);
        motion.Y += RandomMovement(dt);
        motion.X += RandomMovement(dt);
        motion.Z += RandomMovement(dt);
        ApplyDrag(ref motion, dt);

        Vec3d motionBeforeCollide = new Vec3d();
        motionBeforeCollide.Set(motion.X, motion.Y, motion.Z);
        
        if (_lastPosition != ZERO_VECTOR && _distanceTraveled < 0.04)
        {
            motion.X += RandomMovement(dt * 1.5f);
            motion.Z += RandomMovement(dt * 1.5f);
            if (_distanceTraveled < 0.01)
            {
                motion.X = RandomMovement(dt * 1.5f);
                motion.Y = RandomMovement(dt);
                motion.Z = RandomMovement(dt * 1.5f);
                PreventTrapping(entityPosition, ref motion);
            }
        }
        else if ( entity.Collided )
        {
            PostCollisionMove(entityPosition, ref motion);
        }
        else
        {
            ApplyWind(ref motion, dt);
        }
        
        // using a larger collision box prevents the entity from hugging walls
        entity.CollisionBox.OmniGrowBy(EntityGasBase.CollisionSize);
        collisionTester.ApplyTerrainCollision(entity, entityPosition, dt, ref newPos, 0.05f, 1f);
        entity.CollisionBox.ShrinkBy(EntityGasBase.CollisionSize);
        
        entityPosition.Motion.Set(motion);
        
        // keep some vertical momentum even if collided
        if (Math.Abs(motion.Y) < Math.Abs(motionBeforeCollide.Y))
        {
            entityPosition.Motion.Y = GameMath.Clamp(motionBeforeCollide.Y, -0.5, 1);
        }
        
        entity.SidedPos.SetFrom(newPos);
        
        if (_lastPosition != null)
        {
            _distanceTraveled = _lastPosition.DistanceTo(entity.SidedPos.XYZ);
        }
        _lastPosition = entity.SidedPos.XYZ;
        
    }
    
    public bool ProbableCollision(Vec3d testPos, float radius = EntityGasBase.CollisionSize + collisionPadding)
    {
        Cuboidd tempCuboid = new Cuboidd();
        Cuboidf expandedCollisionBox = entity.CollisionBox.Clone();
        expandedCollisionBox.OmniGrowBy(radius);
        return collisionTester.GetCollidingCollisionBox(
            entity.World.BlockAccessor,
            expandedCollisionBox,
            testPos,
            ref tempCuboid,
            true
        );
    }
    
    private bool Collides(List<Cuboidf> candidates, Vec3d probePoint, float probeRadius = EntityGasBase.CollisionSize + collisionPadding)
    {
        Cuboidd box = new Cuboidd(
            probePoint.X - probeRadius,
            probePoint.Y - probeRadius,
            probePoint.Z - probeRadius,
            probePoint.X + probeRadius,
            probePoint.Y + probeRadius,
            probePoint.Z + probeRadius
        );

        Vec3d offset = new Vec3d();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (box.IntersectsOrTouches(candidates[i], offset))
            {
                return true;
            }
        }

        return false;
    }

    private List<Cuboidf> GatherNearbyCollisionBoxes(IBlockAccessor blockAccessor, EntityPos pos, double radius)
    {
        List<Cuboidf> results = new List<Cuboidf>();

        int minX = (int)Math.Floor(pos.X - radius);
        int maxX = (int)Math.Ceiling(pos.X + radius);
        int minY = (int)Math.Floor(pos.Y - 1 - radius);
        int maxY = (int)Math.Ceiling(pos.Y + 1 + radius);
        int minZ = (int)Math.Floor(pos.Z - radius);
        int maxZ = (int)Math.Ceiling(pos.Z + radius);

        BlockPos blockPos = new BlockPos(3);
        Vec3d offset = new Vec3d();

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    blockPos.Set(x, y, z);
                    offset.Set(x, y, z);

                    Cuboidf[] boxes = blockAccessor.GetBlock(blockPos, 4).GetCollisionBoxes(blockAccessor, blockPos);
                    if (boxes == null) continue;

                    for (int i = 0; i < boxes.Length; i++)
                    {
                        Cuboidf b = boxes[i];
                        if (b == null) continue;

                        // Translate once into world space
                        results.Add(b.Clone().Translate(blockPos));
                    }
                }
            }
        }

        return results;
    }
    
    public void AfterPhysicsTick(float dt)
    {
        entity.AfterPhysicsTick?.Invoke();
    }

    public override string PropertyName()
    {
        return "entitygasphysics";
    }
    
    private float VerticalAcceleration(float dt)
    {
        return ((EntityGasBase)entity).Buoyancy() * 0.0065f * dt;
    }

    private double RandomMovement(float dt)
    {
        return (entity.World.Rand.NextDouble() - 0.5) * dt;
    }

    private void ApplyDrag(ref Vec3d motion, double deltaTime)
    {
        double speed = motion.Length();
    
        if (speed < 0.00001) return; // Avoid division by zero
    
        double drag = ((EntityGasBase)entity).DragCoefficient * speed * speed;
    
        // Don't let drag reverse direction - clamp to zero
        double speedReduction = Math.Min(drag * deltaTime, speed);
        double newSpeed = speed - speedReduction;
    
        // Scale motion vector to new speed
        motion *= (newSpeed / speed);
    }
    
    private void ApplyWind(ref Vec3d currentMotion, float deltaTime)
    {
        sinceLastWindSpeed += deltaTime;
        
        BlockPos pos = entity.SidedPos.AsBlockPos;
        if (sinceLastWindSpeed > windSpeedFreq)
        {
            ((EntityGasBase)entity).Outside = false;
            lastWindSpeed.X = 0;
            lastWindSpeed.Z = 0;
            if (entity.World.BlockAccessor.GetDistanceToRainFall(pos, 6, 1) < 20)
            {
                ((EntityGasBase)entity).Outside = true;
                Vec3d windSpeed = entity.World.BlockAccessor.GetWindSpeedAt(pos);
            
                lastWindSpeed.X = windSpeed.X;
                lastWindSpeed.Z = windSpeed.Z;
            }
            
            sinceLastWindSpeed = 0;
        }
        
        currentMotion.X += lastWindSpeed.X * deltaTime;
        currentMotion.Z += lastWindSpeed.Z * deltaTime;
    }
    
    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        if (sapi != null)
        {
            sapi.Server.RemovePhysicsTickable(this);
        }
    }

    private static readonly Vec3d[] _topEdgeCenters = new Vec3d[4]
    {
        new Vec3d(0, .5, .5),    
        new Vec3d(0, .5, -.5),    
        new Vec3d(.5, .5, 0),    
        new Vec3d(-.5, .5, 0)     
    };

    private static readonly Vec3d[] _bottomEdgeCenters = new Vec3d[4]
    {
        new Vec3d(0, -.5, .5),    
        new Vec3d(0, -.5, -.5),    
        new Vec3d(.5, -.5, 0),    
        new Vec3d(-.5, -.5, 0)
    };
    
    private void PostCollisionMove(EntityPos pos, ref Vec3d motion)
    {
        const float probeDistance = EntityGasBase.CollisionSize;
        const float momentumShift = 0.2f;
        var candidates = GatherNearbyCollisionBoxes(entity.World.BlockAccessor, pos, probeDistance + 0.1);
   
        int xPosCollisions = 0, xNegCollisions = 0;
        int zPosCollisions = 0, zNegCollisions = 0;
        int topCollisions = 0, bottomCollisions = 0;
        
        var tempPos = new Vec3d();

        for (int i = 0; i < 4; i++)
        {
            var edgeCenter = _topEdgeCenters[i];
            
            tempPos.Set(
                pos.X + edgeCenter.X * (1 + probeDistance),
                pos.Y + edgeCenter.Y * (1 + probeDistance),
                pos.Z + edgeCenter.Z * (1 + probeDistance)
            );
            
            // if (ProbableCollision(tempPos))
            if (Collides(candidates, tempPos))
            {
                topCollisions++;
                
                switch (i)
                {
                    case 0: zPosCollisions++; break;
                    case 1: zNegCollisions++; break;
                    case 2: xPosCollisions++; break;
                    case 3: xNegCollisions++; break;
                }
            }
        }
        
        for (int i = 0; i < 4; i++)
        {
            var edgeCenter = _bottomEdgeCenters[i];
            
            tempPos.Set(
                pos.X + edgeCenter.X * (1 + probeDistance),
                pos.Y + edgeCenter.Y * (1 + probeDistance),
                pos.Z + edgeCenter.Z * (1 + probeDistance)
            );
            
            // if (ProbableCollision(tempPos))
            if (Collides(candidates, tempPos))
            {
                bottomCollisions++;
                
                switch (i)
                {
                    case 0: zPosCollisions++; break;
                    case 1: zNegCollisions++; break;
                    case 2: xPosCollisions++; break;
                    case 3: xNegCollisions++; break;
                }
            }
        }

        // Sum collision coordinates
        Vec3d collisionSum = new Vec3d(
            xPosCollisions - xNegCollisions,
            topCollisions - bottomCollisions,
            zPosCollisions - zNegCollisions
        );
        
        if (collisionSum.LengthSq() < 0.001) return;

        Vec3d collisionNormal = collisionSum.Clone();
        collisionNormal.Normalize();
        Vec3d redirection = new Vec3d(-collisionNormal.X, -collisionNormal.Y, -collisionNormal.Z);
        
        double blockedMomentum = 0;
        if (collisionSum.X != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.X);
            if (collisionSum.X > 1 || collisionSum.X < -1)
            {
                motion.X = motion.X > 0
                    ? Math.Min(-motion.X * momentumShift, -0.05)
                    : Math.Max(-motion.X * momentumShift,  0.05);
            }
        }
        if (collisionSum.Y != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.Y);
            if (collisionSum.Y > 2 || collisionSum.Y < -2)
            {
                motion.Y = motion.Y > 0
                    ? -0.05
                    : 0.05;
            }
        }
        if (collisionSum.Z != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.Z);
            if (collisionSum.Z > 1 || collisionSum.Z < -1)
            {
                motion.Z = motion.Z > 0
                    ? Math.Min(-motion.Z * momentumShift, -0.05)
                    : Math.Max(-motion.Z * momentumShift,  0.05);
            }
        }
        
        // Shift momentum to open axes according to redirect direction
        if (blockedMomentum > 0.001)
        {
            motion.X += redirection.X * blockedMomentum * momentumShift;
            motion.Y += redirection.Y * blockedMomentum * momentumShift * 0.5; // less vertical shift
            motion.Z += redirection.Z * blockedMomentum * momentumShift;
        }
    }
    
    private void PreventTrapping(EntityPos currentPosition, ref Vec3d motion)
    {
        const float probeDistance = EntityGasBase.CollisionSize;
        var nearbyCollisionBoxes = GatherNearbyCollisionBoxes(entity.World.BlockAccessor, currentPosition, probeDistance + 0.1);
        
        // If no motion, nothing to do
        if (motion.LengthSq() < 1e-6f)
            return;
        
        // Normalize motion for direction probing
        Vec3d motionDir = motion.Normalize();
        Vec3d probePosition = currentPosition.XYZ + motionDir * probeDistance;
        
        // Check if there's a collision in the direction of motion
        // if ( ! ProbableCollision(probePosition, collisionPadding))
        if ( ! Collides(nearbyCollisionBoxes, probePosition))
            return;
        
        // Collision detected - find escape directions
        Vec3d bestEscapeDir = Vec3d.Zero;
        float bestDotProduct = -2.0f;
        
        // Also check for wall avoidance (side collisions)
        Vec3d wallAvoidanceForce = CalculateWallAvoidance(nearbyCollisionBoxes, currentPosition, motionDir);
        
        // Define probe directions prioritizing motion preservation
        Vec3d[] probeDirections = GetOptimalProbeDirections(motionDir, wallAvoidanceForce);
        
        foreach (Vec3d dir in probeDirections)
        {
            Vec3d testPos = currentPosition.XYZ + dir * probeDistance;
            
            // if ( ! ProbableCollision(testPos, collisionPadding))
            if ( ! Collides(nearbyCollisionBoxes, testPos))
            {
                // Calculate how well this direction preserves original motion
                float dotProduct = (float) dir.Dot(motionDir);
                
                if (dotProduct > bestDotProduct)
                {
                    bestDotProduct = dotProduct;
                    bestEscapeDir = dir;
                    
                    // if we found a good direction, stop searching
                    if (dotProduct > 0.7f)
                        break;
                }
            }
        }
        
        // Modify motion vector if escape direction found
        if (bestEscapeDir.LengthSq() > 0)
        {
            float originalSpeed = (float) motion.Length();
            
            // Blend original motion with escape direction
            // Higher blend factor preserves more momentum
            float momentumPreservation = Math.Max(0.5f, bestDotProduct);
            
            // Combine escape direction with wall avoidance
            Vec3d combinedAvoidance = bestEscapeDir;
            if (wallAvoidanceForce.LengthSq() > 0)
            {
                // combinedAvoidance = (bestEscapeDir + wallAvoidanceForce.Normalize() * 0.7f).Normalize();
                combinedAvoidance = (bestEscapeDir * 0.8f + wallAvoidanceForce * 0.2f).Normalize();
            }
            
            Vec3d newDirection = (motion * momentumPreservation + combinedAvoidance * originalSpeed * (1.0f - momentumPreservation)).Normalize();
            
            // Apply speed reduction due to maneuvering
            float speedReduction = 0.55f + (bestDotProduct * 0.3f);
            
            motion = newDirection * originalSpeed * speedReduction;
        }
        else
        {
            // No direct escape found, but check if wall avoidance can help
            if (wallAvoidanceForce.LengthSq() > 0)
            {
                float originalSpeed = (float) motion.Length();
                Vec3d normalizedWallForce = wallAvoidanceForce.Normalize();
                Vec3d newDirection = (motionDir + normalizedWallForce * 0.5f).Normalize();
                motion = newDirection * originalSpeed * 0.7f;
            }
            else
            {
                motion *= 0.5f;
            }
        }
    }

    private Vec3d[] GetOptimalProbeDirections(Vec3d motionDir, Vec3d wallAvoidanceForce = default)
    {
        // Create probe directions that favor getting out of corners
        Vec3d[] directions = new Vec3d[7];
        
        // Get perpendicular directions
        Vec3d right = GetPerpendicularVector(motionDir);
        Vec3d worldUp = new Vec3d(0, 1, 0); // World Y-axis up
        Vec3d back = new Vec3d(-motionDir.X, -motionDir.Y, -motionDir.Z);
        
        // Prefer directions based on Y velocity and wall avoidance
        bool favorLeft = wallAvoidanceForce.LengthSq() > 0 && wallAvoidanceForce.Dot(right) > 0;
        bool favorUpward = ((EntityGasBase)entity).Buoyancy() > 0;
        
        if (favorLeft)
        {
            if (favorUpward)
            {
                directions[0] = worldUp;
                // Prioritize left and upward directions
                directions[1] = (back + worldUp + right * -1).Normalize();
                directions[2] = (back + worldUp + right).Normalize();
                directions[3] = (back + worldUp * -1 + right * -1).Normalize();
                directions[4] = (back + worldUp * -1 + right).Normalize();
            }
            else
            {
                directions[0] = worldUp * -1;
                // Prioritize left and downward directions
                directions[1] = (back + worldUp * -1 + right * -1).Normalize();
                directions[2] = (back + worldUp + right * -1).Normalize();
                directions[3] = (back + worldUp * -1 + right).Normalize();
                directions[4] = (back + worldUp + right).Normalize();
            }
            directions[5] = right * -1;
            directions[6] = right;
        }
        else
        {
            if (favorUpward)
            {
                directions[0] = worldUp;
                // Prioritize right and upward directions
                directions[1] = (back + worldUp + right).Normalize();         
                directions[2] = (back + worldUp + right * -1).Normalize();    
                directions[3] = (back + worldUp * -1 + right).Normalize();
                directions[4] = (back + worldUp * -1 + right * -1).Normalize();
            }
            else
            {
                directions[0] = worldUp * -1;
                // Prioritize right and downward directions
                directions[1] = (back + worldUp * -1 + right).Normalize();
                directions[2] = (back + worldUp + right).Normalize();         
                directions[3] = (back + worldUp * -1 + right * -1).Normalize();
                directions[4] = (back + worldUp + right * -1).Normalize();    
            }
            directions[5] = right;
            directions[6] = right * -1;
        }
        
        return directions;
    }

    private Vec3d GetPerpendicularVector(Vec3d vector)
    {
        // Find a vector perpendicular to the input vector
        Vec3d absVec = new Vec3d(Math.Abs(vector.X), Math.Abs(vector.Y), Math.Abs(vector.Z));
        
        if (absVec.X <= absVec.Y && absVec.X <= absVec.Z)
            return vector.Cross(new Vec3d(1, 0, 0)).Normalize();
        else if (absVec.Y <= absVec.Z)
            return vector.Cross(new Vec3d(0, 1, 0)).Normalize();
        else
            return vector.Cross(new Vec3d(0, 0, 1)).Normalize();
    }

    private Vec3d CalculateWallAvoidance(List<Cuboidf> nearbyCollisionBoxes, EntityPos currentPosition, Vec3d motionDir)
    {
        // Get perpendicular vector to check sides only
        Vec3d right = GetPerpendicularVector(motionDir);
        const float checkDistance = 0.08f;
        
        Vec3d avoidanceForce = Vec3d.Zero;
        
        // Check right side
        Vec3d rightPos = currentPosition.XYZ + right * checkDistance;
        
        // if (ProbableCollision(rightPos, collisionRadius))
        if ( ! Collides(nearbyCollisionBoxes, rightPos))
        {
            avoidanceForce -= right; // Push away from right wall
        }
        
        // Check left side
        Vec3d leftPos = currentPosition.XYZ - right * checkDistance;
        
        // if (ProbableCollision(leftPos, collisionRadius))
        if ( ! Collides(nearbyCollisionBoxes, leftPos))
        {
            avoidanceForce += right; // Push away from left wall
        }
        
        return avoidanceForce; // Return unnormalized - will be normalized when used
    }

}