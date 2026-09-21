using System;
using RealSmoke.Config;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RealSmoke;

public class EntitySmoke : EntityGasBase
{
    // constants
    public override float Density => 1.3f;
    public override float SpecificHeat => 1.5f;
    public override float DragCoefficient => 0.2f;
    
    private const int MAX_TEMP = 350;
    private const int VHIGH_TEMP = 250;
    private const int SINK_THRESHOLD = 70;
    private const int DISSIPATION_THRESHOLD = 3;

    // sphere particles
    private const float DISC_SPREAD = 0.12f;
    private const float DISC_SPAWN_SPREAD = 0.4f;
    private const float DISC_AXIS_TILT = 0.5f;
    private const float DISC_BUOYANCY_SCALE = 1 / 2200f;
    private const float OPACITY_VARIANCE_DIVISOR = 6f;
    
    // ticking
    private static readonly float TICK_WAIT = 0.5f; // seconds between ticks
    private float sinceLastTick = 0;
    private static readonly float BASE_TICK_WAIT = 0.1f; // base entity ticks (essentially physics ticks)
    private float sinceLastServerBaseTick = 0;
    private float sinceLastClientBaseTick = 0;
    private static readonly float particleFrequency = 0.8f;
    protected float sinceLastParticles = 0.65f;
    private float sinceLastDissipation = 0;
    private float sinceLastSpread = 0;
    
    // client
    private float _clientLastKnownLifetime = 0;
    private int _noServerUpdateCount = 0;
    private bool _clientDespawned = false;
    
    // other variables
    public EntitySmoke LastAffectedSmokeEntity = null;
    
    public float SourceBlockHeight
    {
        get => WatchedAttributes.GetFloat("sourceBlockHeight", 0);
        protected set => WatchedAttributes.SetFloat("sourceBlockHeight", value);
    }

    public int HighestBlockHeightReached
    {
        get => WatchedAttributes.GetInt("highestBlockHeightReached", 0);
        protected set => WatchedAttributes.SetInt("highestBlockHeightReached", value);
    }
    
    public float CarbonContent
    {
        get => WatchedAttributes.GetFloat("carbonContent", 0);
        protected set => WatchedAttributes.SetFloat("carbonContent", GameMath.Clamp(value, 0, 1));
    }

    public float MoistureContent
    {
        get => WatchedAttributes.GetFloat("moistureContent", 0);
        protected set => WatchedAttributes.SetFloat("moistureContent", GameMath.Clamp(value, 0, 1));
    }

    public float UnburntContent
    {
        get => WatchedAttributes.GetFloat("unburntContent", 0);
        protected set => WatchedAttributes.SetFloat("unburntContent", GameMath.Clamp(value, 0, 1));
    }

    public bool Despawning
    {
        get => WatchedAttributes.GetBool("despawning", false);
        protected set => WatchedAttributes.SetBool("despawning", value);
    }

    public float Lifetime
    {
        get => WatchedAttributes.GetFloat("lifetime", 0);
        protected set => WatchedAttributes.SetFloat("lifetime", value);
    }

    private ICoreServerAPI _sapi;
    private ICoreClientAPI _capi;
    
    public EntitySmoke()
    {
        Code = new AssetLocation("realsmoke:smoke");
    }
    
    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        Properties = properties;
        
        base.Initialize(properties, api, InChunkIndex3d);

        CollisionBox = new Cuboidf(-0.005f, 0f, -0.005f, 0.005f, 0.01f, 0.005f);
        SelectionBox = new Cuboidf(-0.5f, 0f, -0.5f, 0.5f, 1f, 0.5f);
        
        _sapi = api as ICoreServerAPI;
        if (api is ICoreServerAPI)
        {
            SmokeUtils.SmokeEntityCount++;
            SimulationRange = RealSmokeConfig.Instance.MaxSmokeDistanceToPlayer;
            
        }
        _capi = api as ICoreClientAPI;
    }
    
    public override void Activate()
    {
        sinceLastTick = 0;
        sinceLastClientBaseTick = 0;
        sinceLastParticles = 0.75f;
        sinceLastDissipation = 0;
        sinceLastSpread = 0;
        LastAffectedSmokeEntity = null;
        CarbonContent = 0;
        MoistureContent = 0;
        UnburntContent = 0;
        Despawning = false;
        Lifetime = 0;
        SourceBlockHeight = 0;
        HighestBlockHeightReached = 0;
        base.Activate();
    }

    public override void Deactivate()
    {
        GasEntityPool<EntitySmoke>.Shared.Add(this);
        base.Deactivate();
    }
    
    public void SetPosition(Vec3d entityPosition, double sourceHeight, int highestBlockHeight)
    {
        Pos.SetFrom(entityPosition);
        SourceBlockHeight = (float) sourceHeight;
        HighestBlockHeightReached = highestBlockHeight;
    }

    // Called every 1/75 second
    public override void OnGameTick(float deltaTime)
    {
        if (Api.Side == EnumAppSide.Server)
        {
            if ( ! RealSmokeConfig.Instance.Enabled)
            {
                Despawn();
                return;
            }

            if (Deactivated)
            {
                DeactivatedTime += deltaTime;
                if (DeactivatedTime > 0.5f)
                {
                    Despawn();
                }

                return;
            }
            
            sinceLastServerBaseTick += deltaTime;
            if (sinceLastServerBaseTick > BASE_TICK_WAIT)
            {
                base.OnGameTick(sinceLastServerBaseTick);   
                sinceLastServerBaseTick = 0;
            }
            
            sinceLastTick += deltaTime;
            if (sinceLastTick < TICK_WAIT) return;
            deltaTime = sinceLastTick;
            sinceLastTick = 0;
            sinceLastDissipation += deltaTime;
            sinceLastSpread += deltaTime;
            Lifetime += deltaTime;
            
            if (Dissipate())
            {
                return;
            };

            // climate could be null because the entity is ticking while outside the loaded world
            ClimateCondition climate = World.BlockAccessor.GetClimateAt(Pos.AsBlockPos);
            if ( climate != null )
            {
                EnvironmentTemperature = climate.Temperature;
            }
            
            ApplyEnvironmentalHeatOrCold(deltaTime);

            LoseCarbon(InSemiporousBlock ? deltaTime * 2 : deltaTime);

            AffectOtherSmoke();

            int highest = (int) Math.Max(HighestBlockHeightReached, Pos.Y);
            if (highest > HighestBlockHeightReached) HighestBlockHeightReached = highest;

            if (LastAffectedSmokeEntity != null)
            {
                sinceLastSpread = 0;
            } else {
                Spread();
            }
        }
        else if (Api.Side == EnumAppSide.Client)
        {
            if ( ! RealSmokeConfig.Instance.Enabled || _clientDespawned || Deactivated) return; 
            
            sinceLastClientBaseTick += deltaTime;
            if (sinceLastClientBaseTick > BASE_TICK_WAIT)
            {
                base.OnGameTick(sinceLastClientBaseTick);   
                sinceLastClientBaseTick = 0;
            }
            
            sinceLastParticles += deltaTime;
        }
    }

    public override void OnAsyncParticleTick(float deltaTime, IAsyncParticleManager manager)
    {
        if (sinceLastParticles > particleFrequency)
        {
            SpawnSmokeParticles((World.Rand.NextDouble() - 0.5) * 0.3, manager);
            sinceLastParticles = 0;
        
            // indicates that the entity is no longer known to the server
            if (Math.Abs(Lifetime - _clientLastKnownLifetime) < 0.0001)
            {
                _noServerUpdateCount++;
                if (_noServerUpdateCount > 5)
                {
                    _clientDespawned = true;
                }
            }
            else
            {
                _noServerUpdateCount = 0;
            }
        
            _clientLastKnownLifetime = Lifetime;
        }
    }

    private bool AffectOtherSmoke()
    {
        if (LastAffectedSmokeEntity != null)
        {
            if ( ! LastAffectedSmokeEntity.Despawning
                 && ! LastAffectedSmokeEntity.Deactivated
                 && _sapi.World.IsFullyLoadedChunk(LastAffectedSmokeEntity.Pos.AsBlockPos)
                 && MergeOrRepel(LastAffectedSmokeEntity, false))
            {
                LastAffectedSmokeEntity.LastAffectedSmokeEntity = this;
                return true;
            }

            LastAffectedSmokeEntity = null;
        }
        
        EntitySmoke nearest = (EntitySmoke) SmokeUtils.GetNearbySmokeEntity(
            _sapi.World, Pos.XYZ, SmokeUtils.SMOKE_INFLUENCE_RANGE, SmokeUtils.SMOKE_INFLUENCE_RANGE,
            e => e is EntitySmoke smoke && smoke != this && ! smoke.Despawning && ! smoke.Deactivated
        );
        
        if (nearest != null && _sapi.World.IsFullyLoadedChunk(nearest.Pos.AsBlockPos))
        {
            MergeOrRepel(nearest, AllowedToMerge() && nearest.AllowedToMerge());
            LastAffectedSmokeEntity = nearest;
            nearest.LastAffectedSmokeEntity = this;
            return true;
        }

        return false;
    }
    
    protected bool MergeOrRepel(EntitySmoke other, bool allowedToMerge)
    {
        if (other == null) return false;
        
        var myPos = Pos.XYZ;
        var otherPos = other.Pos.XYZ;

        // Direction vector
        double dx = otherPos.X - myPos.X;
        double dy = otherPos.Y - myPos.Y;
        double dz = otherPos.Z - myPos.Z;

        double distanceSq = dx * dx + dy * dy + dz * dz;
        double distance = Math.Sqrt(distanceSq);
        if (distance > 1) return false;
        
        if (allowedToMerge && Amount + other.Amount <= MaxAmount && ! Obstructed(other))
        {
            Merge(other);
        }
        else
        {
            Repel(other);
        }
    
        return true;
    }
    
    protected void Merge(EntitySmoke other)
    {
        int totalAmount = this.Amount + other.Amount; 
        this.Pos.Motion = (Pos.Motion * Amount + other.Pos.Motion * other.Amount) / totalAmount;
        this.Pos.SetFrom((Pos.XYZ * Amount + other.Pos.XYZ * Amount) / totalAmount);
        this.Amount += other.Amount;
        this.Energy += other.Energy;
        this.SourceBlockHeight = Math.Min(this.SourceBlockHeight, other.SourceBlockHeight);
        this.HighestBlockHeightReached = Math.Max(this.HighestBlockHeightReached, other.HighestBlockHeightReached);
        
        other.RemoveGas(other.Amount);
        
        ExplosionCheck();
    }

    private void LoseCarbon(float deltaTime)
    {
        // loses carbon faster when temperature is lower, since carbon drops away from the smoke
        float priorCarbon = CarbonContent;
        CarbonContent /= (MathF.Pow(
            1 + 0.15f * GameMath.Clamp(Temperature, SINK_THRESHOLD, MAX_TEMP) / MAX_TEMP,
            deltaTime));
        UnburntContent = 0.95f * UnburntContent +
                         (priorCarbon - CarbonContent) * Math.Min(0.7f, 0.7f - Temperature / 600);
    }

    private void Spread()
    {
        if ( ! InSemiporousBlock && (sinceLastSpread < 3 || ! Outside)) return;

        bool resetLastSpread = false;
        while (Amount > DISSIPATION_THRESHOLD * 3 && World.Rand.NextDouble() * sinceLastSpread * Amount / MaxAmount > 0.6)
        {
            int amountToTransfer = Amount / 3;
            EntitySmoke targetEntity = SmokeUtils.GetSmokeEntity(_sapi);
            targetEntity.SetPosition(this.Pos.XYZ, SourceBlockHeight, HighestBlockHeightReached);
            RemoveGas(targetEntity.TransferGas(ref amountToTransfer, Temperature));
            targetEntity.Lifetime = Lifetime;
            targetEntity.CarbonContent = CarbonContent;
            targetEntity.MoistureContent = MoistureContent;
            targetEntity.sinceLastSpread = sinceLastSpread;
            
            Repel(targetEntity);
            
            targetEntity.WatchedAttributes.MarkAllDirty();
            
            resetLastSpread = true;
        }
        
        if (resetLastSpread) sinceLastSpread = 0;
    }
    
    private bool Dissipate()
    {
        if (Amount < DISSIPATION_THRESHOLD)
        {
            Deactivate();
            return true;
        }

        if (SmokeUtils.SmokeEntityCount < 0.8 * RealSmokeConfig.Instance.MaxSmokeEntities)
        {
            if (World.BlockAccessor.GetDistanceToRainFall(this.Pos.AsBlockPos, 2, 1) > 0 && World.Rand.NextDouble() < 0.7)
                return false;

            if (LastAffectedSmokeEntity != null && World.Rand.NextDouble() < 0.7)
                return false;

            if ((this.Pos.Motion.Length() - 0.05f) * World.Rand.NextDouble() * sinceLastDissipation * RealSmokeConfig.Instance.DissipationRate < 0.25)
                return false;
        }
        
        sinceLastDissipation = 0;
        float allowedEntityRatio = SmokeUtils.SmokeEntityCount / (float) RealSmokeConfig.Instance.MaxSmokeEntities;
        int excessiveSmokeReduction = (int)Math.Ceiling((Math.Exp(allowedEntityRatio) - 1));
        
        RemoveGas(1 + excessiveSmokeReduction);
        
        return false;
    }
    
    public bool AllowedToMerge()
    {
        return Amount < 32 && sinceLastSpread > 3 && ! Outside;
    }
    
    public int TransferGas(ref int receivable, float temperature, float carbonContent, float moistureContent, float unburntContent)
    {
        int transferAmount = TransferGas(ref receivable, temperature);
        MixInArrivingContent(transferAmount, carbonContent, moistureContent, unburntContent);

        return transferAmount;
    }
    
    public int TransferGasLimited(ref int receivable, int temperature, int limit, float carbonContent, float moistureContent, float unburntContent)
    {
        int transferAmount = TransferGasLimited(ref receivable, temperature, limit);
        MixInArrivingContent(transferAmount, carbonContent, moistureContent, unburntContent);
        
        return transferAmount;
    }

    private void MixInArrivingContent(int arrivedAmount, float carbonContent, float moistureContent, float unburntContent)
    {
        if (arrivedAmount <= 0) return;

        CarbonContent = WeightedByArrivingAmount(CarbonContent, carbonContent, arrivedAmount);
        MoistureContent = WeightedByArrivingAmount(MoistureContent, moistureContent, arrivedAmount);
        UnburntContent = WeightedByArrivingAmount(UnburntContent, unburntContent, arrivedAmount);
    }

    private float WeightedByArrivingAmount(float presentContent, float arrivingContent, int arrivedAmount)
    {
        return (arrivingContent * arrivedAmount + presentContent * (Amount - arrivedAmount)) / Amount;
    }

    public void Despawn()
    {
        if (Deactivated)
        {
            GasEntityPool<EntitySmoke>.Shared.Remove(this);
        }
        Despawning = true;
        _sapi.World.DespawnEntity(this, new EntityDespawnData());
    }
    
    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        // repeating what's in Despawn(), in case something else despawns the entity
        if (Deactivated)
        {
            GasEntityPool<EntitySmoke>.Shared.Remove(this);
        }
        Despawning = true;
        if (_sapi != null)
        {
            SmokeUtils.SmokeEntityCount = Math.Max(0, SmokeUtils.SmokeEntityCount - 1);
        }
        base.OnEntityDespawn(despawn);
    }
    
    private void SpawnSmokeParticles(double variance, IAsyncParticleManager manager)
    {
        if (double.IsNaN(Pos.Motion.X) || double.IsNaN(Pos.Motion.Y) || double.IsNaN(Pos.Motion.Z))
        {
            return;
        }
        Vec3d motion = Pos.Motion;
        float temperature = Temperature;
        float envTemperature = EnvironmentTemperature;
        int amount = Amount;
        
        int randomizedTemp = GameMath.Clamp((int)(temperature * (1 + variance)), 0, MAX_TEMP);
        float buoyancy = Buoyancy(temperature, envTemperature, Density);
        
        // Too large a size will result in particles spawning within adjacent blocks
        float sizeModifier = GameMath.Clamp(5000 / (300 + temperature) * ((float) Math.Pow(amount, 0.5) / MaxAmount), 0.25f, 0.5f);
        float sizeEvolveModifier = 0.5f + GameMath.Clamp((HighestBlockHeightReached - 1 - SourceBlockHeight) / 16f, 0f, 1.75f);
        if ( ! Outside ) sizeEvolveModifier *= 0.7f;
        

        AdvancedParticleProperties[] emberParticles = null;

        if (InSemiporousBlock)
        {
            buoyancy *= 0.1f;
            sizeEvolveModifier = GameMath.Min(sizeEvolveModifier + 0.45f, 0.8f);
        }
        else
        {
            NatFloat emberHue = NatFloat.createUniform(27f * randomizedTemp / MAX_TEMP, 12);
            NatFloat emberQuantity = NatFloat.createUniform(-0.2f + (0.003f * (randomizedTemp - VHIGH_TEMP)), 0.19f);
            emberParticles = EmberParticles.Create(motion, buoyancy, emberHue, emberQuantity);
        }
        
        float smokeThickness = RealSmokeClientConfig.Instance.ClientSmokeThickness / 1.6f;

        if (emberParticles != null)
        {
            AdvancedParticleProperties embers = emberParticles[0];
            embers.basePos.Set(Pos.X, Pos.Y, Pos.Z);
            manager.Spawn(embers);
        }

        SpawnSmokeSpheres(motion, buoyancy, temperature, amount, sizeModifier, sizeEvolveModifier, smokeThickness);
    }

    private void SpawnSmokeSpheres(
        Vec3d motion,
        float buoyancy,
        float temperature,
        int amount,
        float sizeModifier,
        float sizeEvolveModifier,
        float smokeThickness)
    {
        SphereParticleSystem spheres = Api.ModLoader.GetModSystem<SphereParticleSystem>();
        if (spheres == null) return;

        int sphereCount = SphereSmokeParticles.SphereCount(amount, smokeThickness);
        Random rand = World.Rand;

        for (int sphere = 0; sphere < sphereCount; sphere++)
        {
            SphereSmokeFlavour flavour = SphereSmokeParticles.PickFlavour(
                MoistureContent, CarbonContent, UnburntContent, rand.NextDouble());

            SmokeSphereAppearance appearance = SphereSmokeParticles.Describe(
                flavour, CarbonContent, temperature, sizeModifier, sizeEvolveModifier);

            appearance.ToRgb(out byte red, out byte green, out byte blue);
            float spread = (float)(rand.NextDouble() - 0.5) * DISC_SPREAD;
            float radius = SphereSmokeParticles.Vary(appearance.Radius, appearance.RadiusVariance, rand.NextDouble());
            float lifeLength = SphereSmokeParticles.Vary(appearance.LifeLength, appearance.LifeVariance, rand.NextDouble());
            float peakOpacity = SphereSmokeParticles.Vary(
                appearance.PeakOpacity, appearance.PeakOpacity / OPACITY_VARIANCE_DIVISOR, rand.NextDouble());

            spheres.Spawn(new SphereParticleSpawn
            {
                Position = new Vec3d(
                    Pos.X + (rand.NextDouble() - 0.5) * DISC_SPAWN_SPREAD,
                    Pos.Y + (rand.NextDouble() - 0.5) * DISC_SPAWN_SPREAD,
                    Pos.Z + (rand.NextDouble() - 0.5) * DISC_SPAWN_SPREAD),
                Velocity = SphereSmokeParticles.Velocity(motion, buoyancy, Outside, spread),
                SpinAxis = new Vec3f(
                    (float)(rand.NextDouble() - 0.5) * DISC_AXIS_TILT,
                    1f,
                    (float)(rand.NextDouble() - 0.5) * DISC_AXIS_TILT),
                SpinRate = appearance.SpinRate * (float)(rand.NextDouble() * 2 - 1),
                Radius = radius,
                GrowthRate = appearance.GrowthRate,
                PeakOpacity = peakOpacity,
                Buoyancy = buoyancy * DISC_BUOYANCY_SCALE,
                Bounciness = appearance.Bounciness,
                LifeLength = lifeLength,
                ColorRed = red,
                ColorGreen = green,
                ColorBlue = blue,
                ColorAlpha = 0
            });
        }
    }

}
