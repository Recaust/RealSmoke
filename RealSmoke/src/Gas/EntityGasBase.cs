using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public abstract class EntityGasBase: Entity
{
    public const float CollisionSize = 0.05f;
    
    public static readonly int MaxAmount = 64;
    public virtual float DragCoefficient => 0.5f; // Must be between 0 and 1
    public virtual float Density => 1; // Must not be zero; would cause crashes
    public virtual float SpecificHeat => 1; // Must not be zero; would cause crashes
    
    protected float DeactivatedTime = 0;
    
    public virtual void Activate()
    {
        EnvironmentTemperature = 0;
        Outside = false;
        Amount = 0;
        Energy = 0;
        Volume = 1;
        DeactivatedTime = 0;
        this.GetBehavior<EntityBehaviorGasPhysics>().Activate();
        Deactivated = false;
    }

    public virtual void Deactivate()
    {
        this.GetBehavior<EntityBehaviorGasPhysics>().Deactivate();
        Deactivated = true;
    }
    
    public bool Deactivated
    {
        get { return WatchedAttributes.GetBool("deactivated", false); }
        set
        {
            WatchedAttributes.SetBool("deactivated", value);
            WatchedAttributes.MarkAllDirty();
        }
    }
    
    public bool Outside
    {
        get
        {
            return WatchedAttributes.GetBool("outside", false);
        }
        set
        {
           WatchedAttributes.SetBool("outside", value);
           WatchedAttributes.MarkPathDirty("outside");
        }
    }

    public float EnvironmentTemperature
    {
        get { return WatchedAttributes.GetFloat("environmentTemperature", 0); }
        protected set
        {
            WatchedAttributes.SetFloat("environmentTemperature", value);
            WatchedAttributes.MarkPathDirty("environmentTemperature");
        }
    }

    public int Amount
    {
        get { return WatchedAttributes.GetInt("amount", 0); }
        protected set
        {
            WatchedAttributes.SetInt("amount", GameMath.Clamp(value, 1, MaxAmount));
            WatchedAttributes.MarkPathDirty("amount");
        }
    }
    public float Energy
    {
        get { return WatchedAttributes.GetFloat("energy", 0f); }
        protected set
        {
            WatchedAttributes.SetFloat("energy", value);
            WatchedAttributes.MarkPathDirty("energy");
        }
    }
    public float Volume
    {
        get { return WatchedAttributes.GetFloat("volume", 1f); }
        protected set
        {
            WatchedAttributes.SetFloat("volume", value);
            WatchedAttributes.MarkPathDirty("volume");
        }
    }
    
    private float _temperatureKelvin =>
        Amount <= 0
        ? 0.0001f
        : Energy / (Amount * SpecificHeat);

    public float Temperature
    {
        get => FromKelvin(_temperatureKelvin);
        set => Energy = ToKelvin(value) * Amount * SpecificHeat;
    }

    public void Compress(float newVolume)
    {
        Volume = newVolume;
        
        ExplosionCheck();
    }
    
    // pressure = amount * temperature [kelvin] / volume
    protected float _pressure => Volume >= 1 ? 0 : Amount * _temperatureKelvin / (1 - Volume);
    public float Pressure  { get => _pressure; }
    
    public void Decompress()
    {
        Volume = 1;
    }
    
    public float Diffusion()
    {
        return Temperature / Density;
    }

    // Prefer this way of applying heating/cooling if source is not atmospheric
    public void ApplyWattsHeatOrCold(float deltaTime, float watts)
    {
        while (deltaTime >= 0)
        {
            AddEnergy(0.1f * watts);
            deltaTime -= 0.1f;
        }
        
        ExplosionCheck();
    }

    // Only use this if the heat / cold source is atmospheric
    public void ApplyEnvironmentalHeatOrCold(float deltaTime)
    {
        float factor = (float)Math.Exp(-0.05 * deltaTime);

        Temperature = EnvironmentTemperature + (Temperature - EnvironmentTemperature) * factor;
        
        ExplosionCheck();
    }

    public void AddEnergy(float energy)
    {
        Energy += energy;
        
        ExplosionCheck();
    }
    
    public int TransferGas(ref int receivable, float temperature)
    {
        int transferAmount = Math.Min(receivable, MaxAmount - Amount);
        if (transferAmount > 0)
        {
            Amount += transferAmount;
            Energy += ToKelvin(temperature) * transferAmount * SpecificHeat;
            receivable -= transferAmount;
        }
        

        return transferAmount;
    }
    
    
    public int TransferGasLimited(ref int receivable, int temperature, int limit)
    {
        int transferAmount = Math.Min(Math.Min(receivable, MaxAmount - Amount), limit);
        if (transferAmount > 0)
        {
            Amount += transferAmount;
            Energy += ToKelvin(temperature) * transferAmount * SpecificHeat;
            receivable -= transferAmount;
        }
        

        return transferAmount;
    }

    public void RemoveGas(int amount)
    {
        int amountToRemove = Math.Min(Amount, amount);
        Energy -= amountToRemove * _temperatureKelvin * SpecificHeat;
        Amount -= amountToRemove;
    }

    public virtual void Dissipate()
    {
        this.Amount -= 1;
    }

    public bool MergeOrRepel(EntityGasBase other, bool allowedToMerge)
    {
        if (other == null) return false;
        
        var myPos = ServerPos.XYZ;
        var otherPos = other.ServerPos.XYZ;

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
    
    public void Merge(EntityGasBase other)
    {
        int totalAmount = this.Amount + other.Amount; 
        this.ServerPos.Motion = (ServerPos.Motion * Amount + other.ServerPos.Motion * other.Amount) / totalAmount;
        this.ServerPos.SetFrom((ServerPos.XYZ * Amount + other.ServerPos.XYZ * Amount) / totalAmount);
        this.Amount += other.Amount;
        this.Energy += other.Energy;
        
        other.RemoveGas(other.Amount);
        
        WatchedAttributes.MarkAllDirty();
        
        ExplosionCheck();
    }

    public void Repel(EntityGasBase other)
    {
        // Vector from this to the other
        Vec3d delta = other.ServerPos.XYZ - this.ServerPos.XYZ;
        float distSq = (float) Math.Max(0.1, delta.LengthSq());

        float dist = MathF.Sqrt(distSq);
        
        // if they are on the same axis, send them in opposite directions
        // larger gas will tend to move toward the positive X and Z directions;
        // its buoyancy will also dictate the Y direction
        if (    this.Amount <  other.Amount
            || (this.Amount == other.Amount && this.ServerPos.Y < other.ServerPos.Y))
        {
            if (Math.Abs(delta.X) < 0.1) delta.X = 0.1;
            delta.Y = Math.Sign(Buoyancy()) * 5;
            if (Math.Abs(delta.Z) < 0.1) delta.Z = 0.1;
        }
        else
        {
            if (Math.Abs(delta.X) < 0.1) delta.X = -0.1;
            delta.Y = -Math.Sign(Buoyancy()) * 5;
            if (Math.Abs(delta.Z) < 0.1) delta.Z = -0.1;
        }
        
        Vec3d direction = delta / dist;

        // Repulsion strength ~ inverse square, scaled by amount
        float strength = (this.Amount * other.Amount * 0.001f) / distSq;

        // Apply impulses (like a momentum exchange)
        Vec3d impulse = direction * strength;

        double thisXModifier = GameMath.Clamp(impulse.X / this.Amount, -.25, .25);
        double thisYModifier = GameMath.Clamp(impulse.Y / this.Amount, -.15, .3);
        double thisZModifier = GameMath.Clamp(impulse.Z / this.Amount, -.25, .25);
        double otherXModifier = GameMath.Clamp(impulse.X / other.Amount, -.25, .25);
        double otherYModifier = GameMath.Clamp(impulse.Y / other.Amount, -.3, .15);
        double otherZModifier = GameMath.Clamp(impulse.Z / other.Amount, -.25, .25);

        void ApplyMotionIfValid(ref double motion, double modifier)
        {
            // don't allow motion to be modified if it would push it further past the speed limit
            if (motion < -0.5)
            {
                if (modifier > 0) motion = motion + modifier;
            } 
            else if (motion > 0.5) {
                if (modifier < 0) motion = motion + modifier;
            }
            else
            {
                motion = GameMath.Clamp(motion + modifier, -0.5, 0.5);
            }
        }
        
        ApplyMotionIfValid(ref this.ServerPos.Motion.X, -thisXModifier);
        ApplyMotionIfValid(ref this.ServerPos.Motion.Y, -thisYModifier);
        ApplyMotionIfValid(ref this.ServerPos.Motion.Z, -thisZModifier);
        
        ApplyMotionIfValid(ref other.ServerPos.Motion.X, otherXModifier);
        ApplyMotionIfValid(ref other.ServerPos.Motion.Y, otherYModifier);
        ApplyMotionIfValid(ref other.ServerPos.Motion.Z, otherZModifier);
    }
    
    public bool Obstructed(EntityGasBase other)
    {
        var myPos = this.ServerPos.XYZ;
        var otherPos = other.ServerPos.XYZ;

        // Direction vector
        double dx = otherPos.X - myPos.X;
        double dy = otherPos.Y - myPos.Y;
        double dz = otherPos.Z - myPos.Z;

        double distanceSq = dx * dx + dy * dy + dz * dz;
        double distance = Math.Sqrt(distanceSq);
        if (distance < 0.2) return false; // too close to be obstructed
        double invLen = 1.0 / distance;

        // Normalized direction
        dx *= invLen;
        dy *= invLen;
        dz *= invLen;

        // Step setup
        int steps = (int)(distance * 4.0); // checks per block
        if (steps < 1) steps = 1;

        double stepSize = distance / steps;

        double x = myPos.X;
        double y = myPos.Y;
        double z = myPos.Z;
        
        
        Vec3d midPoint = new Vec3d(myPos.X + dx / 2, myPos.Y + dy / 2, myPos.Z + dz / 2);
        
        if (GetBehavior<EntityBehaviorGasPhysics>()
            .ProbableCollision(midPoint, (float) (distance / 2 - 0.1)))
        {
            return true;
        }

        for (int i = 1; i < steps; i++)
        {
            x += dx * stepSize;
            y += dy * stepSize;
            z += dz * stepSize;

            if (GetBehavior<EntityBehaviorGasPhysics>()
                .ProbableCollision(new Vec3d(x, y, z)))
            {
                return true;
            }
        }

        return false;
    }

    public override void Ignite()
    {
        return;
    }

    public virtual bool Explosive()
    {
        return false;
    }

    public void ExplosionCheck()
    {
    }

    public float Corrosion()
    {
        return 0;
    }

    public float Asphyxiating()
    {
        return 0;
    }

    public virtual void OnEntityTouch(Entity entity)
    {
    }

    public virtual void OnBlockTouch(Block block)
    {
    }

    protected float FromKelvin(float kelvin)
    {
        return kelvin + 273.15f;
    }

    protected float ToKelvin(float celsius)
    {
        return celsius - 273.15f;
    }

    public float Buoyancy()
    {
        return Buoyancy(Temperature, EnvironmentTemperature, Density);
    }
    
    public static float Buoyancy(float temperature, float environmentTemperature, float density)
    {
        float tempDiff = temperature - environmentTemperature;
        
        return tempDiff / density;
    }

    public override bool IsInteractable
    {
        get { return false; }
    }
    
}