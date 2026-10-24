using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeParcelHandle : IEquatable<SmokeParcelHandle>
{
    private const uint InvalidSlotId = uint.MaxValue;

    public static readonly SmokeParcelHandle Invalid = new SmokeParcelHandle(InvalidSlotId, 0);

    public uint SlotId { get; }
    public uint Generation { get; }

    internal SmokeParcelHandle(uint slotId, uint generation)
    {
        SlotId = slotId;
        Generation = generation;
    }

    public bool Equals(SmokeParcelHandle other)
    {
        return SlotId == other.SlotId && Generation == other.Generation;
    }

    public override bool Equals(object obj)
    {
        return obj is SmokeParcelHandle other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(SlotId, Generation);
    }
}

public readonly struct SmokeParcelState
{
    public FastVec3d Position { get; init; }
    public FastVec3d Velocity { get; init; }
    public FastVec3d PreviousPosition { get; init; }
    public float Amount { get; init; }
    public float Energy { get; init; }
    public float CarbonContent { get; init; }
    public float MoistureContent { get; init; }
    public float UnburntContent { get; init; }
    public float Lifetime { get; init; }
    public float SourceBlockHeight { get; init; }
    public int HighestBlockHeightReached { get; init; }
    public bool IsOutside { get; init; }
    public bool IsSemiporous { get; init; }
    public float EnvironmentTemperature { get; init; }
    public bool HasCollided { get; init; }
    public float TimeSinceDissipation { get; init; }
    public float TimeSinceSpread { get; init; }
    public long AnchoredAtStep { get; init; }
    public byte WindShelteredSteps { get; init; }

    public SmokeParcelState(FastVec3d position)
        : this(position, default, default, 0, 0, 0, 0, 0, 0, 0, 0, false, false)
    {
    }

    public SmokeParcelState(
        FastVec3d position,
        FastVec3d velocity,
        FastVec3d previousPosition,
        float amount,
        float energy,
        float carbonContent,
        float moistureContent,
        float unburntContent,
        float lifetime,
        float sourceBlockHeight,
        int highestBlockHeightReached,
        bool isOutside,
        bool isSemiporous,
        float environmentTemperature = 0,
        bool hasCollided = false,
        float timeSinceDissipation = 0,
        float timeSinceSpread = 0)
    {
        Position = position;
        Velocity = velocity;
        PreviousPosition = previousPosition;
        Amount = amount;
        Energy = energy;
        CarbonContent = carbonContent;
        MoistureContent = moistureContent;
        UnburntContent = unburntContent;
        Lifetime = lifetime;
        SourceBlockHeight = sourceBlockHeight;
        HighestBlockHeightReached = highestBlockHeightReached;
        IsOutside = isOutside;
        IsSemiporous = isSemiporous;
        EnvironmentTemperature = environmentTemperature;
        HasCollided = hasCollided;
        TimeSinceDissipation = timeSinceDissipation;
        TimeSinceSpread = timeSinceSpread;
    }
}

/// <summary>
/// Packed parcel storage. Position, velocity and previous position are stored as primitive
/// component arrays. <see cref="SmokeParcelState"/> is the boundary representation used by
/// <see cref="TryCreate"/>, <see cref="TryGet"/> and <see cref="TrySet"/>; it holds no heap
/// objects, so reading one never allocates. The dense-index component accessors below exist
/// so a per-step hot path can skip copying the whole state.
/// </summary>
public sealed class SmokeParcelStore
{
    private double[] positionsX;
    private double[] positionsY;
    private double[] positionsZ;
    private double[] velocitiesX;
    private double[] velocitiesY;
    private double[] velocitiesZ;
    private double[] previousPositionsX;
    private double[] previousPositionsY;
    private double[] previousPositionsZ;
    private float[] amounts;
    private float[] energies;
    private float[] carbonContents;
    private float[] moistureContents;
    private float[] unburntContents;
    private float[] lifetimes;
    private float[] sourceBlockHeights;
    private int[] highestBlockHeightsReached;
    private bool[] outsideStates;
    private bool[] semiporousStates;
    private float[] environmentTemperatures;
    private bool[] collisionStates;
    private float[] dissipationTimes;
    private float[] spreadTimes;
    private long[] anchoredAtSteps;
    private double[] anchorsX;
    private double[] anchorsY;
    private double[] anchorsZ;
    private short[] pinsX;
    private short[] pinsY;
    private short[] pinsZ;
    private byte[] stepsSincePinned;
    private byte[] windShelteredSteps;
    private int[] slotToDense;
    private int[] denseToSlot;
    private uint[] generations;
    private int[] freeSlots;
    private int freeSlotCount;

    public SmokeParcelStore(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        Capacity = capacity;
        positionsX = new double[capacity];
        positionsY = new double[capacity];
        positionsZ = new double[capacity];
        velocitiesX = new double[capacity];
        velocitiesY = new double[capacity];
        velocitiesZ = new double[capacity];
        previousPositionsX = new double[capacity];
        previousPositionsY = new double[capacity];
        previousPositionsZ = new double[capacity];
        amounts = new float[capacity];
        energies = new float[capacity];
        carbonContents = new float[capacity];
        moistureContents = new float[capacity];
        unburntContents = new float[capacity];
        lifetimes = new float[capacity];
        sourceBlockHeights = new float[capacity];
        highestBlockHeightsReached = new int[capacity];
        outsideStates = new bool[capacity];
        semiporousStates = new bool[capacity];
        environmentTemperatures = new float[capacity];
        collisionStates = new bool[capacity];
        dissipationTimes = new float[capacity];
        spreadTimes = new float[capacity];
        anchoredAtSteps = new long[capacity];
        anchorsX = new double[capacity];
        anchorsY = new double[capacity];
        anchorsZ = new double[capacity];
        pinsX = new short[capacity];
        pinsY = new short[capacity];
        pinsZ = new short[capacity];
        stepsSincePinned = new byte[capacity];
        windShelteredSteps = new byte[capacity];
        slotToDense = new int[capacity];
        denseToSlot = new int[capacity];
        generations = new uint[capacity];
        freeSlots = new int[capacity];
        Array.Fill(slotToDense, -1);

        for (int slotId = 0; slotId < capacity; slotId++)
        {
            freeSlots[slotId] = capacity - slotId - 1;
        }

        freeSlotCount = capacity;
        CapacityLimit = capacity;
    }

    public int Capacity { get; private set; }
    public int CapacityLimit { get; private set; }
    public int Count { get; private set; }

    public void EnsureCapacity(int capacity)
    {
        if (capacity <= Capacity) return;

        int oldCapacity = Capacity;
        Array.Resize(ref positionsX, capacity);
        Array.Resize(ref positionsY, capacity);
        Array.Resize(ref positionsZ, capacity);
        Array.Resize(ref velocitiesX, capacity);
        Array.Resize(ref velocitiesY, capacity);
        Array.Resize(ref velocitiesZ, capacity);
        Array.Resize(ref previousPositionsX, capacity);
        Array.Resize(ref previousPositionsY, capacity);
        Array.Resize(ref previousPositionsZ, capacity);
        Array.Resize(ref amounts, capacity);
        Array.Resize(ref energies, capacity);
        Array.Resize(ref carbonContents, capacity);
        Array.Resize(ref moistureContents, capacity);
        Array.Resize(ref unburntContents, capacity);
        Array.Resize(ref lifetimes, capacity);
        Array.Resize(ref sourceBlockHeights, capacity);
        Array.Resize(ref highestBlockHeightsReached, capacity);
        Array.Resize(ref outsideStates, capacity);
        Array.Resize(ref semiporousStates, capacity);
        Array.Resize(ref environmentTemperatures, capacity);
        Array.Resize(ref collisionStates, capacity);
        Array.Resize(ref dissipationTimes, capacity);
        Array.Resize(ref spreadTimes, capacity);
        Array.Resize(ref anchoredAtSteps, capacity);
        Array.Resize(ref anchorsX, capacity);
        Array.Resize(ref anchorsY, capacity);
        Array.Resize(ref anchorsZ, capacity);
        Array.Resize(ref pinsX, capacity);
        Array.Resize(ref pinsY, capacity);
        Array.Resize(ref pinsZ, capacity);
        Array.Resize(ref stepsSincePinned, capacity);
        Array.Resize(ref windShelteredSteps, capacity);
        Array.Resize(ref slotToDense, capacity);
        Array.Resize(ref denseToSlot, capacity);
        Array.Resize(ref generations, capacity);
        Array.Resize(ref freeSlots, capacity);
        Array.Fill(slotToDense, -1, oldCapacity, capacity - oldCapacity);
        for (int slotId = capacity - 1; slotId >= oldCapacity; slotId--)
        {
            freeSlots[freeSlotCount++] = slotId;
        }

        Capacity = capacity;
        CapacityLimit = capacity;
    }

    public int SetCapacityLimit(int capacity)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        EnsureCapacity(Math.Max(capacity, 1));
        CapacityLimit = capacity;
        return EvictSmallestDownTo(capacity);
    }

    private int EvictSmallestDownTo(int remainingCount)
    {
        int evictedCount = Math.Max(Count - remainingCount, 0);
        if (evictedCount == 0) return 0;

        int[] denseIndicesBySize = new int[Count];
        for (int denseIndex = 0; denseIndex < Count; denseIndex++) denseIndicesBySize[denseIndex] = denseIndex;
        Array.Sort(amounts[..Count], denseIndicesBySize);

        SmokeParcelHandle[] evicted = new SmokeParcelHandle[evictedCount];
        for (int rank = 0; rank < evictedCount; rank++) evicted[rank] = GetHandleAtDenseIndex(denseIndicesBySize[rank]);
        foreach (SmokeParcelHandle handle in evicted) Remove(handle);
        return evictedCount;
    }

    internal float[] Amounts => amounts;
    internal float[] Energies => energies;
    internal float[] CarbonContents => carbonContents;
    internal float[] MoistureContents => moistureContents;
    internal float[] UnburntContents => unburntContents;
    internal float[] Lifetimes => lifetimes;
    internal float[] SourceBlockHeights => sourceBlockHeights;
    internal int[] HighestBlockHeightsReached => highestBlockHeightsReached;
    internal bool[] OutsideStates => outsideStates;
    internal bool[] SemiporousStates => semiporousStates;
    internal float[] EnvironmentTemperatures => environmentTemperatures;
    internal bool[] CollisionStates => collisionStates;
    internal float[] DissipationTimes => dissipationTimes;
    internal float[] SpreadTimes => spreadTimes;
    internal long[] AnchoredAtSteps => anchoredAtSteps;
    internal byte[] StepsSincePinned => stepsSincePinned;
    internal byte[] WindShelteredSteps => windShelteredSteps;

    /// <summary>
    /// At the capacity limit, the smallest parcels are evicted to make room: a full store must
    /// never refuse an emitter, because refused smoke backs up until the fire is extinguished.
    /// </summary>
    public bool TryCreate(SmokeParcelState state, out SmokeParcelHandle handle)
    {
        handle = SmokeParcelHandle.Invalid;
        if (CapacityLimit == 0) return false;

        while (Count >= CapacityLimit)
        {
            Remove(GetHandleAtDenseIndex(DenseIndexOfSmallestAmount()));
        }

        if (freeSlotCount == 0) return false;

        int slotId = freeSlots[--freeSlotCount];
        int denseIndex = Count++;
        slotToDense[slotId] = denseIndex;
        denseToSlot[denseIndex] = slotId;
        WriteDense(denseIndex, state);
        Anchor(denseIndex, SmokeParcelStagnation.Unanchored);
        Pin(denseIndex);
        handle = new SmokeParcelHandle((uint)slotId, generations[slotId]);
        return true;
    }

    public bool Contains(SmokeParcelHandle handle)
    {
        return TryGetDenseIndex(handle, out _);
    }

    public bool TryGet(SmokeParcelHandle handle, out SmokeParcelState state)
    {
        if (!TryGetDenseIndex(handle, out int denseIndex))
        {
            state = default;
            return false;
        }

        state = ReadDense(denseIndex);
        return true;
    }

    public bool TryGetReplicationSource(SmokeParcelHandle handle, out SmokeParcelReplicationSource source)
    {
        if (!TryGetDenseIndex(handle, out int denseIndex))
        {
            source = default;
            return false;
        }

        source = new SmokeParcelReplicationSource(
            positionsX[denseIndex], positionsY[denseIndex], positionsZ[denseIndex],
            velocitiesX[denseIndex], velocitiesY[denseIndex], velocitiesZ[denseIndex],
            amounts[denseIndex], energies[denseIndex], carbonContents[denseIndex], moistureContents[denseIndex],
            unburntContents[denseIndex], outsideStates[denseIndex],
            environmentTemperatures[denseIndex], sourceBlockHeights[denseIndex], highestBlockHeightsReached[denseIndex],
            semiporousStates[denseIndex]);
        return true;
    }

    public bool TrySet(SmokeParcelHandle handle, SmokeParcelState state)
    {
        if (!TryGetDenseIndex(handle, out int denseIndex))
        {
            return false;
        }

        WriteDense(denseIndex, state);
        return true;
    }

    public bool Remove(SmokeParcelHandle handle)
    {
        if (!TryGetDenseIndex(handle, out int removedDenseIndex))
        {
            return false;
        }

        int removedSlotId = (int)handle.SlotId;
        int lastDenseIndex = --Count;
        if (removedDenseIndex != lastDenseIndex)
        {
            CopyDense(lastDenseIndex, removedDenseIndex);
            int movedSlotId = denseToSlot[lastDenseIndex];
            denseToSlot[removedDenseIndex] = movedSlotId;
            slotToDense[movedSlotId] = removedDenseIndex;
        }

        slotToDense[removedSlotId] = -1;
        generations[removedSlotId]++;
        if (generations[removedSlotId] != 0)
        {
            freeSlots[freeSlotCount++] = removedSlotId;
        }

        return true;
    }

    private int DenseIndexOfSmallestAmount()
    {
        int smallestIndex = 0;
        for (int denseIndex = 1; denseIndex < Count; denseIndex++)
        {
            if (amounts[denseIndex] < amounts[smallestIndex]) smallestIndex = denseIndex;
        }

        return smallestIndex;
    }

    internal SmokeParcelHandle GetHandleAtDenseIndex(int denseIndex)
    {
        CheckDenseIndex(denseIndex);
        int slotId = denseToSlot[denseIndex];
        return new SmokeParcelHandle((uint)slotId, generations[slotId]);
    }

    internal void GetPosition(int denseIndex, out double x, out double y, out double z)
    {
        CheckDenseIndex(denseIndex);
        x = positionsX[denseIndex];
        y = positionsY[denseIndex];
        z = positionsZ[denseIndex];
    }

    internal void SetPosition(int denseIndex, double x, double y, double z)
    {
        CheckDenseIndex(denseIndex);
        positionsX[denseIndex] = x;
        positionsY[denseIndex] = y;
        positionsZ[denseIndex] = z;
    }

    internal void GetVelocity(int denseIndex, out double x, out double y, out double z)
    {
        CheckDenseIndex(denseIndex);
        x = velocitiesX[denseIndex];
        y = velocitiesY[denseIndex];
        z = velocitiesZ[denseIndex];
    }

    internal void SetVelocity(int denseIndex, double x, double y, double z)
    {
        CheckDenseIndex(denseIndex);
        velocitiesX[denseIndex] = x;
        velocitiesY[denseIndex] = y;
        velocitiesZ[denseIndex] = z;
    }

    internal void UpdateAnchor(int denseIndex, long currentStep)
    {
        CheckDenseIndex(denseIndex);
        bool hasLeftAnchor = SmokeParcelStagnation.HasLeftAnchor(
            positionsX[denseIndex] - anchorsX[denseIndex],
            positionsY[denseIndex] - anchorsY[denseIndex],
            positionsZ[denseIndex] - anchorsZ[denseIndex]);
        if (anchoredAtSteps[denseIndex] == SmokeParcelStagnation.Unanchored || hasLeftAnchor)
        {
            Anchor(denseIndex, currentStep);
        }

        bool hasLeftPin = SmokeParcelStagnation.HasLeftPin(pinsX[denseIndex], pinsY[denseIndex], pinsZ[denseIndex],
            positionsX[denseIndex], positionsY[denseIndex], positionsZ[denseIndex]);
        if (hasLeftPin) Pin(denseIndex);
        else stepsSincePinned[denseIndex] = SmokeParcelStagnation.CountPinnedStep(stepsSincePinned[denseIndex]);
    }

    private void Pin(int denseIndex)
    {
        stepsSincePinned[denseIndex] = 0;
        pinsX[denseIndex] = SmokeParcelStagnation.PinCoordinate(positionsX[denseIndex]);
        pinsY[denseIndex] = SmokeParcelStagnation.PinCoordinate(positionsY[denseIndex]);
        pinsZ[denseIndex] = SmokeParcelStagnation.PinCoordinate(positionsZ[denseIndex]);
    }

    private void Anchor(int denseIndex, long anchoredAtStep)
    {
        anchoredAtSteps[denseIndex] = anchoredAtStep;
        anchorsX[denseIndex] = positionsX[denseIndex];
        anchorsY[denseIndex] = positionsY[denseIndex];
        anchorsZ[denseIndex] = positionsZ[denseIndex];
    }

    internal void SetPreviousPosition(int denseIndex, double x, double y, double z)
    {
        CheckDenseIndex(denseIndex);
        previousPositionsX[denseIndex] = x;
        previousPositionsY[denseIndex] = y;
        previousPositionsZ[denseIndex] = z;
    }

    internal bool TryGetPosition(SmokeParcelHandle handle, out double x, out double y, out double z)
    {
        if (!TryGetDenseIndex(handle, out int denseIndex))
        {
            x = 0;
            y = 0;
            z = 0;
            return false;
        }

        GetPosition(denseIndex, out x, out y, out z);
        return true;
    }

    internal bool TryGetAmount(SmokeParcelHandle handle, out float amount)
    {
        if (!TryGetDenseIndex(handle, out int denseIndex))
        {
            amount = 0;
            return false;
        }

        amount = amounts[denseIndex];
        return true;
    }

    private void CheckDenseIndex(int denseIndex)
    {
        if (denseIndex < 0 || denseIndex >= Count)
        {
            throw new ArgumentOutOfRangeException(nameof(denseIndex));
        }
    }

    internal bool TryGetDenseIndex(SmokeParcelHandle handle, out int denseIndex)
    {
        if (handle.SlotId >= Capacity)
        {
            denseIndex = -1;
            return false;
        }

        denseIndex = slotToDense[handle.SlotId];
        return denseIndex >= 0 && generations[handle.SlotId] == handle.Generation;
    }

    private SmokeParcelState ReadDense(int denseIndex)
    {
        return ReadDense(denseIndex,
            new FastVec3d(positionsX[denseIndex], positionsY[denseIndex], positionsZ[denseIndex]),
            new FastVec3d(velocitiesX[denseIndex], velocitiesY[denseIndex], velocitiesZ[denseIndex]),
            new FastVec3d(previousPositionsX[denseIndex], previousPositionsY[denseIndex], previousPositionsZ[denseIndex]));
    }

    internal SmokeParcelState ReadDense(int denseIndex, FastVec3d position, FastVec3d velocity, FastVec3d previousPosition)
    {
        return new SmokeParcelState(
            position,
            velocity,
            previousPosition,
            amounts[denseIndex],
            energies[denseIndex],
            carbonContents[denseIndex],
            moistureContents[denseIndex],
            unburntContents[denseIndex],
            lifetimes[denseIndex],
            sourceBlockHeights[denseIndex],
            highestBlockHeightsReached[denseIndex],
            outsideStates[denseIndex],
            semiporousStates[denseIndex],
            environmentTemperatures[denseIndex],
            collisionStates[denseIndex],
            dissipationTimes[denseIndex],
            spreadTimes[denseIndex])
        {
            AnchoredAtStep = anchoredAtSteps[denseIndex],
            WindShelteredSteps = windShelteredSteps[denseIndex]
        };
    }

    private void WriteDense(int denseIndex, SmokeParcelState state)
    {
        WriteVector(positionsX, positionsY, positionsZ, denseIndex, state.Position);
        WriteVector(velocitiesX, velocitiesY, velocitiesZ, denseIndex, state.Velocity);
        WriteVector(previousPositionsX, previousPositionsY, previousPositionsZ, denseIndex, state.PreviousPosition);
        amounts[denseIndex] = state.Amount;
        energies[denseIndex] = state.Energy;
        carbonContents[denseIndex] = state.CarbonContent;
        moistureContents[denseIndex] = state.MoistureContent;
        unburntContents[denseIndex] = state.UnburntContent;
        lifetimes[denseIndex] = state.Lifetime;
        sourceBlockHeights[denseIndex] = state.SourceBlockHeight;
        highestBlockHeightsReached[denseIndex] = state.HighestBlockHeightReached;
        outsideStates[denseIndex] = state.IsOutside;
        semiporousStates[denseIndex] = state.IsSemiporous;
        environmentTemperatures[denseIndex] = state.EnvironmentTemperature;
        collisionStates[denseIndex] = state.HasCollided;
        dissipationTimes[denseIndex] = state.TimeSinceDissipation;
        spreadTimes[denseIndex] = state.TimeSinceSpread;
        anchoredAtSteps[denseIndex] = state.AnchoredAtStep;
        windShelteredSteps[denseIndex] = state.WindShelteredSteps;
    }

    private void CopyDense(int sourceDenseIndex, int destinationDenseIndex)
    {
        positionsX[destinationDenseIndex] = positionsX[sourceDenseIndex];
        positionsY[destinationDenseIndex] = positionsY[sourceDenseIndex];
        positionsZ[destinationDenseIndex] = positionsZ[sourceDenseIndex];
        velocitiesX[destinationDenseIndex] = velocitiesX[sourceDenseIndex];
        velocitiesY[destinationDenseIndex] = velocitiesY[sourceDenseIndex];
        velocitiesZ[destinationDenseIndex] = velocitiesZ[sourceDenseIndex];
        previousPositionsX[destinationDenseIndex] = previousPositionsX[sourceDenseIndex];
        previousPositionsY[destinationDenseIndex] = previousPositionsY[sourceDenseIndex];
        previousPositionsZ[destinationDenseIndex] = previousPositionsZ[sourceDenseIndex];
        amounts[destinationDenseIndex] = amounts[sourceDenseIndex];
        energies[destinationDenseIndex] = energies[sourceDenseIndex];
        carbonContents[destinationDenseIndex] = carbonContents[sourceDenseIndex];
        moistureContents[destinationDenseIndex] = moistureContents[sourceDenseIndex];
        unburntContents[destinationDenseIndex] = unburntContents[sourceDenseIndex];
        lifetimes[destinationDenseIndex] = lifetimes[sourceDenseIndex];
        sourceBlockHeights[destinationDenseIndex] = sourceBlockHeights[sourceDenseIndex];
        highestBlockHeightsReached[destinationDenseIndex] = highestBlockHeightsReached[sourceDenseIndex];
        outsideStates[destinationDenseIndex] = outsideStates[sourceDenseIndex];
        semiporousStates[destinationDenseIndex] = semiporousStates[sourceDenseIndex];
        environmentTemperatures[destinationDenseIndex] = environmentTemperatures[sourceDenseIndex];
        collisionStates[destinationDenseIndex] = collisionStates[sourceDenseIndex];
        dissipationTimes[destinationDenseIndex] = dissipationTimes[sourceDenseIndex];
        spreadTimes[destinationDenseIndex] = spreadTimes[sourceDenseIndex];
        anchoredAtSteps[destinationDenseIndex] = anchoredAtSteps[sourceDenseIndex];
        anchorsX[destinationDenseIndex] = anchorsX[sourceDenseIndex];
        anchorsY[destinationDenseIndex] = anchorsY[sourceDenseIndex];
        anchorsZ[destinationDenseIndex] = anchorsZ[sourceDenseIndex];
        pinsX[destinationDenseIndex] = pinsX[sourceDenseIndex];
        pinsY[destinationDenseIndex] = pinsY[sourceDenseIndex];
        pinsZ[destinationDenseIndex] = pinsZ[sourceDenseIndex];
        stepsSincePinned[destinationDenseIndex] = stepsSincePinned[sourceDenseIndex];
        windShelteredSteps[destinationDenseIndex] = windShelteredSteps[sourceDenseIndex];
    }

    private static void WriteVector(double[] xComponents, double[] yComponents, double[] zComponents, int denseIndex, FastVec3d value)
    {
        xComponents[denseIndex] = value.X;
        yComponents[denseIndex] = value.Y;
        zComponents[denseIndex] = value.Z;
    }
}
