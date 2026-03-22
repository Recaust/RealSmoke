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
    // using a larger collision box prevents the entity from hugging walls
    private static readonly Vec3d ZERO_VECTOR = new Vec3d(0, 0, 0);
    private const float collisionPadding = 0.1f;
    private const float TICK_WAIT = 0.1f; // seconds between physics updates
    private const float windSpeedFreq = 1f; // seconds between wind speed checks
    private float sinceLastWindSpeed = 0f;
    private Vec3d lastWindSpeed = new Vec3d();
    private Vec3d newPos = new Vec3d();
    private Vec3d _lastPosition = new Vec3d();
    private float _distanceTraveled = 0;
    private float sinceLastTick = 0;
    private bool Deactivated = false;
    private RSCollisionTester customCollisionTester;
    private static TagSet porousTags = TagSet.Empty;
    private static TagSet semiporousTags = TagSet.Empty;

    public EntityBehaviorGasPhysics(EntityGasBase entity) : base(entity) { }

    public override void Initialize(EntityProperties properties, JsonObject attributes)
    {
        Init();
        if (entity.Api is ICoreServerAPI coreServerAPI)
        {
            if (porousTags.IsEmpty)
            {
                porousTags = sapi.CollectibleTagRegistry.CreateTagSet("porous");
            }

            if (semiporousTags.IsEmpty)
            {
                semiporousTags = sapi.CollectibleTagRegistry.CreateTagSet("semiporous");
            }
            customCollisionTester = new RSCollisionTester();
            coreServerAPI.Server.AddPhysicsTickable(this);
        }
    }

    public void Deactivate()
    {
        entity.Pos.Motion.Set(0,0,0);
        entity.CollidedHorizontally = false;
        entity.CollidedVertically = false;
        lastWindSpeed.Set(0,0,0);
        _lastPosition.Set(0,0,0);
        _distanceTraveled = 0;
        sinceLastWindSpeed = 0;
        sinceLastTick = 0;
        Deactivated = true;
    }

    public void Activate()
    {
        Deactivated = false;
    }
    
    Vec3d motionBeforeCollide = new Vec3d();
    
    public void OnPhysicsTick(float dt)
    {
        if (Deactivated) return;

        sinceLastTick += dt;
        if (sinceLastTick < TICK_WAIT) return;
        dt = sinceLastTick;
        sinceLastTick = 0;

        EntityPos entityPosition = entity.Pos;
        Vec3d motion = entityPosition.Motion;

        motion.Y += VerticalAcceleration(dt);
        motion.Y += RandomMovement(dt);
        motion.X += RandomMovement(dt);
        motion.Z += RandomMovement(dt);
        ApplyDrag(ref motion, dt);

        motionBeforeCollide.Set(motion.X, motion.Y, motion.Z);

        var teleported = false;
        if ( ! ((EntityGasBase)entity).InSemiporousBlock ) {
            if (_lastPosition != ZERO_VECTOR && _distanceTraveled < 0.03)
            {
                motion.X += RandomMovement(dt * 1.5f);
                motion.Z += RandomMovement(dt * 1.5f);
                if (_distanceTraveled < 0.01)
                {
                    motion.X = RandomMovement(dt * 1.5f);
                    motion.Y = RandomMovement(dt);
                    motion.Z = RandomMovement(dt * 1.5f);
                    teleported = PreventTrapping(entityPosition, ref motion);
                }
            }
            else if (entity.Collided)
            {
                PostCollisionMove(entityPosition, ref motion);
            }
            else
            {
                ApplyWind(ref motion, dt);
            }
        }
        else
        {
            ApplyWind(ref motion, dt);
        }

        if ( ! teleported )
        {
            ((EntityGasBase)entity).InSemiporousBlock = customCollisionTester.IsCollidingWithSemiporousBlock(entity.World.BlockAccessor, entity.CollisionBox, newPos, semiporousTags);
            if (((EntityGasBase)entity).InSemiporousBlock)
            {
                motion.X = GameMath.Clamp(motion.X, -0.2, 0.2);
                motion.Y = GameMath.Clamp(motion.Y, -0.03, 0.06);
                motion.Z = GameMath.Clamp(motion.Z, -0.2, 0.2);
            }
            
            entityPosition.Motion.Set(motion);
            entity.CollisionBox.OmniGrowBy(collisionPadding);
            customCollisionTester.ApplyMovement(entity, entityPosition, dt, ref newPos, porousTags, semiporousTags, 0.1f, 1f);
            entity.CollisionBox.ShrinkBy(collisionPadding);
        }
        else
        {
            entityPosition.Motion.Set(motion);
            entity.CollidedVertically = false;
            entity.CollidedHorizontally = false;
        }
        
        // keep some vertical momentum even if collided
        if (Math.Abs(motion.Y) < Math.Abs(motionBeforeCollide.Y))
        {
            entityPosition.Motion.Y = GameMath.Clamp(motionBeforeCollide.Y, -0.5, 1);
        }
        
        entity.Pos.SetFrom(newPos);
        
        if (_lastPosition != null)
        {
            _distanceTraveled = _lastPosition.DistanceTo(entity.Pos.XYZ);
        }
        _lastPosition = entity.Pos.XYZ;
        
    }
    
    private Cuboidd probableCollisionCheckCuboid = new Cuboidd();
    public bool ProbableCollision(Vec3d testPos, float radius = EntityGasBase.CollisionSize + collisionPadding)
    {
        Cuboidf expandedCollisionBox = entity.CollisionBox.Clone();
        expandedCollisionBox.OmniGrowBy(radius);
        return customCollisionTester.GetCollidingCollisionBox(
            entity.World.BlockAccessor,
            expandedCollisionBox,
            testPos,
            ref probableCollisionCheckCuboid,
            porousTags,
            semiporousTags,
            true
        );
    }

    private Cuboidd collidesCheckCuboid = new Cuboidd();
    private bool Collides(List<Cuboidf> candidates, Vec3d probePoint, float probeRadius = EntityGasBase.CollisionSize + collisionPadding)
    {
        collidesCheckCuboid.Set(
            probePoint.X - probeRadius,
            probePoint.Y - probeRadius,
            probePoint.Z - probeRadius,
            probePoint.X + probeRadius,
            probePoint.Y + probeRadius,
            probePoint.Z + probeRadius
        );

        for (int i = 0; i < candidates.Count; i++)
        {
            if (collidesCheckCuboid.IntersectsOrTouches(candidates[i], 0, 0, 0))
            {
                return true;
            }
        }

        return false;
    }
    
    
    BlockPos gncb_BlockPos = new BlockPos(3);
    Vec3d gncb_Offset = new Vec3d();
    private List<Cuboidf> GatherNearbyCollisionBoxes(IBlockAccessor blockAccessor, EntityPos pos, double radius)
    {
        List<Cuboidf> results = new List<Cuboidf>();
        int minX = (int)Math.Floor(pos.X - radius);
        int maxX = (int)Math.Ceiling(pos.X + radius);
        int minY = (int)Math.Floor(pos.Y - 1 - radius);
        int maxY = (int)Math.Ceiling(pos.Y + 1 + radius);
        int minZ = (int)Math.Floor(pos.Z - radius);
        int maxZ = (int)Math.Ceiling(pos.Z + radius);


        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    gncb_BlockPos.Set(x, y, z);
                    gncb_Offset.Set(x, y, z);
                    
                    Block currentBlock = blockAccessor.GetBlock(gncb_BlockPos, 4);
                    if (porousTags.Overlaps(currentBlock.Tags)) continue;
                    
                    Cuboidf[] boxes = currentBlock.GetCollisionBoxes(blockAccessor, gncb_BlockPos);
                    if (boxes == null) continue;

                    for (int i = 0; i < boxes.Length; i++)
                    {
                        Cuboidf b = boxes[i];
                        if (b == null) continue;

                        // Translate once into world space
                        results.Add(b.Clone().Translate(gncb_BlockPos));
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
        return ((EntityGasBase)entity).Buoyancy() * 0.005f * dt;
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
        
        BlockPos pos = entity.Pos.AsBlockPos;
        if (sinceLastWindSpeed > windSpeedFreq)
        {
            lastWindSpeed.X = 0;
            lastWindSpeed.Z = 0;
            int distanceToRainFall = entity.World.BlockAccessor.GetDistanceToRainFall(pos, 6, 1);
            if (distanceToRainFall < 10)
            {
                ((EntityGasBase)entity).Outside = true;
                Vec3d windSpeed = entity.World.BlockAccessor.GetWindSpeedAt(pos);
                if (double.IsNaN(windSpeed.X) || double.IsNaN(windSpeed.Z)) return;
            
                lastWindSpeed.X = windSpeed.X;
                lastWindSpeed.Z = windSpeed.Z;
            }
            
            // don't needlessly set Outside as this would mark it dirty
            bool outside = distanceToRainFall < 2; 
            if ( ((EntityGasBase)entity).Outside != outside ) ((EntityGasBase)entity).Outside = outside;
            
            sinceLastWindSpeed = 0;
        }
        
        currentMotion.X += lastWindSpeed.X * deltaTime * 0.5f;
        currentMotion.Z += lastWindSpeed.Z * deltaTime * 0.5f;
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
    
    
    private Vec3d pcm_tempPos = new Vec3d();
    private Vec3d pcm_collisionSum = new Vec3d();
    private Vec3d pcm_redirection = new Vec3d();
    private void PostCollisionMove(EntityPos pos, ref Vec3d motion)
    {
        const float probeDistance = EntityGasBase.CollisionSize + collisionPadding;
        const float momentumShift = 0.3f;
        var candidates = GatherNearbyCollisionBoxes(entity.World.BlockAccessor, pos, probeDistance + 0.1);
   
        int xPosCollisions = 0, xNegCollisions = 0;
        int zPosCollisions = 0, zNegCollisions = 0;
        int topCollisions = 0, bottomCollisions = 0;

        pcm_tempPos.Set(0, 0, 0);

        for (int i = 0; i < 4; i++)
        {
            var edgeCenter = _topEdgeCenters[i];
            
            pcm_tempPos.Set(
                pos.X + edgeCenter.X * (1 + probeDistance),
                pos.Y + edgeCenter.Y * (1 + probeDistance),
                pos.Z + edgeCenter.Z * (1 + probeDistance)
            );
            
            if (Collides(candidates, pcm_tempPos))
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
            
            pcm_tempPos.Set(
                pos.X + edgeCenter.X * (1 + probeDistance),
                pos.Y + edgeCenter.Y * (1 + probeDistance),
                pos.Z + edgeCenter.Z * (1 + probeDistance)
            );
            
            if (Collides(candidates, pcm_tempPos))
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
        pcm_collisionSum.Set(
            xPosCollisions - xNegCollisions,
            topCollisions - bottomCollisions,
            zPosCollisions - zNegCollisions
        );
        
        if (pcm_collisionSum.LengthSq() < 0.001) return;

        Vec3d collisionNormal = pcm_collisionSum.Clone();
        collisionNormal.Normalize();
        pcm_redirection.Set(-collisionNormal.X, -collisionNormal.Y, -collisionNormal.Z);
        
        double blockedMomentum = 0;
        if (pcm_collisionSum.X != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.X);
            if (pcm_collisionSum.X > 1 || pcm_collisionSum.X < -1)
            {
                motion.X = motion.X > 0
                    ? Math.Min(-motion.X * momentumShift, -0.05)
                    : Math.Max(-motion.X * momentumShift,  0.05);
            }
        }
        if (pcm_collisionSum.Y != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.Y);
            if (pcm_collisionSum.Y > 2 || pcm_collisionSum.Y < -2)
            {
                motion.Y = motion.Y > 0
                    ? -0.05
                    : 0.05;
            }
        }
        if (pcm_collisionSum.Z != 0) 
        {
            blockedMomentum += 0.1 + Math.Abs(motion.Z);
            if (pcm_collisionSum.Z > 1 || pcm_collisionSum.Z < -1)
            {
                motion.Z = motion.Z > 0
                    ? Math.Min(-motion.Z * momentumShift, -0.05)
                    : Math.Max(-motion.Z * momentumShift,  0.05);
            }
        }
        
        // Shift momentum to open axes according to redirect direction
        if (blockedMomentum > 0.001)
        {
            motion.X += pcm_redirection.X * blockedMomentum * momentumShift;
            motion.Y += pcm_redirection.Y * blockedMomentum * momentumShift * 0.5; // less vertical shift
            motion.Z += pcm_redirection.Z * blockedMomentum * momentumShift;
        }
    }
    
    
    private Vec3d[] probe_directions = new Vec3d[7]; // size must match usage in UpdateProbeDirections()
    private bool PreventTrapping(EntityPos currentPosition, ref Vec3d motion)
    {
        const float probeDistance = EntityGasBase.CollisionSize;
        var nearbyCollisionBoxes = GatherNearbyCollisionBoxes(entity.World.BlockAccessor, currentPosition, probeDistance + 0.1);
        
        // If no motion, nothing to do
        if (motion.LengthSq() < 1e-6f)
            return false;
        
        // Normalize motion for direction probing
        Vec3d motionDir = motion.Normalize();
        Vec3d probePosition = currentPosition.XYZ + motionDir * probeDistance;
        
        // Check if there's a collision in the direction of motion
        if ( ! Collides(nearbyCollisionBoxes, probePosition))
            return false;
        
        // Collision detected - find escape directions
        Vec3d bestEscapeDir = Vec3d.Zero;
        float bestDotProduct = -2.0f;
        
        // Also check for wall avoidance (side collisions)
        Vec3d wallAvoidanceForce = CalculateWallAvoidance(nearbyCollisionBoxes, currentPosition, motionDir);
        
        // Define probe directions prioritizing motion preservation
        UpdateProbeDirections(motionDir, wallAvoidanceForce);
        
        foreach (Vec3d dir in probe_directions)
        {
            Vec3d testPos = currentPosition.XYZ + dir * probeDistance;
            Vec3d farTestPos = currentPosition.XYZ + dir * probeDistance * 3;
            
            if ( ! Collides(nearbyCollisionBoxes, testPos))
            {
                if ( ! Collides(nearbyCollisionBoxes, farTestPos))
                {
                    if (((EntityGasBase)entity).Buoyancy() > 0 && dir.Y > 0.5f)
                        break;
                    
                    float dotProduct = (float) dir.Dot(motionDir);
                
                    if (dotProduct > bestDotProduct)
                    {
                        bestDotProduct = dotProduct;
                        bestEscapeDir = dir;
                    
                        // if we found a good direction, stop searching
                        if (dotProduct > 0.7f)
                        {
                            break;
                        }
                    }
                    
                }
            }
        }
        
        if (bestEscapeDir != Vec3d.Zero)
        {
            this.newPos = currentPosition.XYZ + bestEscapeDir * probeDistance;
            return true;
        }
        return false;
    }

    private Vec3d back = new Vec3d();
    private static readonly Vec3d yPositive = new Vec3d(0, 1, 0);
    
    // Create probe directions that favor getting unstuck
    private void UpdateProbeDirections(Vec3d motionDir, Vec3d wallAvoidanceForce = default)
    {
        // Get perpendicular directions
        Vec3d right = GetPerpendicularVector(motionDir);
        back.Set(-motionDir.X, -motionDir.Y, -motionDir.Z);
        
        // Prefer directions based on Y velocity and wall avoidance
        bool favorLeft = wallAvoidanceForce.LengthSq() > 0 && wallAvoidanceForce.Dot(right) > 0;
        bool favorUpward = ((EntityGasBase)entity).Buoyancy() > 0;
        
        if (favorLeft)
        {
            if (favorUpward)
            {
                probe_directions[0] = yPositive;
                // Prioritize left and upward directions
                probe_directions[1] = (back + yPositive + right * -1).Normalize();
                probe_directions[2] = (back + yPositive + right).Normalize();
                probe_directions[3] = (back + yPositive * -1 + right * -1).Normalize();
                probe_directions[4] = (back + yPositive * -1 + right).Normalize();
            }
            else
            {
                probe_directions[0] = yPositive * -1;
                // Prioritize left and downward directions
                probe_directions[1] = (back + yPositive * -1 + right * -1).Normalize();
                probe_directions[2] = (back + yPositive + right * -1).Normalize();
                probe_directions[3] = (back + yPositive * -1 + right).Normalize();
                probe_directions[4] = (back + yPositive + right).Normalize();
            }
            probe_directions[5] = right * -1;
            probe_directions[6] = right;
        }
        else
        {
            if (favorUpward)
            {
                probe_directions[0] = yPositive;
                // Prioritize right and upward directions
                probe_directions[1] = (back + yPositive + right).Normalize();         
                probe_directions[2] = (back + yPositive + right * -1).Normalize();    
                probe_directions[3] = (back + yPositive * -1 + right).Normalize();
                probe_directions[4] = (back + yPositive * -1 + right * -1).Normalize();
            }
            else
            {
                probe_directions[0] = yPositive * -1;
                // Prioritize right and downward directions
                probe_directions[1] = (back + yPositive * -1 + right).Normalize();
                probe_directions[2] = (back + yPositive + right).Normalize();         
                probe_directions[3] = (back + yPositive * -1 + right * -1).Normalize();
                probe_directions[4] = (back + yPositive + right * -1).Normalize();    
            }
            probe_directions[5] = right;
            probe_directions[6] = right * -1;
        }
    }
    
    
    private Vec3d gpv_absVec = new Vec3d();
    private static readonly Vec3d xPositive = new Vec3d(1, 0, 0);
    private static readonly Vec3d zPositive = new Vec3d(0, 0, 1);

    private Vec3d GetPerpendicularVector(Vec3d vector)
    {
        // Find a vector perpendicular to the input vector
        gpv_absVec.Set(Math.Abs(vector.X), Math.Abs(vector.Y), Math.Abs(vector.Z));
        
        if (gpv_absVec.X <= gpv_absVec.Y && gpv_absVec.X <= gpv_absVec.Z)
            return vector.Cross(xPositive).Normalize();
        else if (gpv_absVec.Y <= gpv_absVec.Z)
            return vector.Cross(yPositive).Normalize();
        else
            return vector.Cross(zPositive).Normalize();
    }

    private Vec3d CalculateWallAvoidance(List<Cuboidf> nearbyCollisionBoxes, EntityPos currentPosition, Vec3d motionDir)
    {
        // Get perpendicular vector to check sides only
        Vec3d right = GetPerpendicularVector(motionDir);
        const float checkDistance = EntityGasBase.CollisionSize + collisionPadding;
        
        Vec3d avoidanceForce = Vec3d.Zero;
        
        // Check right side
        Vec3d rightPos = currentPosition.XYZ + right * checkDistance;
        
        if ( ! Collides(nearbyCollisionBoxes, rightPos))
        {
            avoidanceForce -= right; // Push away from right wall
        }
        
        // Check left side
        Vec3d leftPos = currentPosition.XYZ - right * checkDistance;
        
        if ( ! Collides(nearbyCollisionBoxes, leftPos))
        {
            avoidanceForce += right; // Push away from left wall
        }
        
        return avoidanceForce; // Return unnormalized - will be normalized when used
    }

}