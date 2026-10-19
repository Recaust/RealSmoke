using System;

namespace RealSmoke;

// Past a few layers a stack of puffs is already opaque, so each further puff adds overdraw and
// simulation cost but no visible density; a spawn is refused once its neighborhood is that deep.
public sealed class SphereParticleCrowding
{
    public const float MaximumStackedLayers = 14f;
    // Below this a puff still costs a whole particle to simulate however little volume it fills.
    public const float SmallestCountedRadius = 0.5f;

    private const int NeighborhoodReach = 1;
    private const int NeighborhoodWidth = 2 * NeighborhoodReach + 1;
    private const float NeighborhoodVolume = NeighborhoodWidth * NeighborhoodWidth * NeighborhoodWidth;
    private const int CellTableBits = 18;
    private const int CellTableSize = 1 << CellTableBits;
    private const int CellKeyBits = 21;
    private const long CellKeyMask = (1L << CellKeyBits) - 1;
    // splitmix64's finalizer; a plain prime-XOR hash folded regular puff lattices onto a few slots.
    private const ulong MixMultiplierA = 0xBF58476D1CE4E5B9UL;
    private const ulong MixMultiplierB = 0x94D049BB133111EBUL;

    // ponytail: cells that share a slot add together, which only ever refuses a spawn early;
    // enlarge the table if crowding shows up where no smoke is dense.
    private readonly float[] puffVolumeByCell = new float[CellTableSize];
    // Each slot is listed once, when it first fills, so the list can never outgrow the table.
    private readonly int[] filledSlots = new int[CellTableSize];
    private int filledSlotCount;

    public void Clear()
    {
        for (int filled = 0; filled < filledSlotCount; filled++) puffVolumeByCell[filledSlots[filled]] = 0f;
        filledSlotCount = 0;
    }

    public void Add(double x, double y, double z, float radius, float presence = 1f)
    {
        if (!IsUsable(x, y, z, radius) || !(presence > 0f)) return;

        int slot = CellSlot(Cell(x), Cell(y), Cell(z));
        if (puffVolumeByCell[slot] == 0f) filledSlots[filledSlotCount++] = slot;
        puffVolumeByCell[slot] += CountedVolume(radius) * Math.Min(presence, 1f);
    }

    // Counted at its growing size, a room's cloud fell under the limit only as a whole generation
    // died, so the next was born together; a fixed size and a fade-out discount keep turnover steady.
    public void AddLive(double x, double y, double z, float countedRadius, float ageFraction, float opacityMultiplier) =>
        Add(x, y, z, countedRadius,
            SphereParticleMotion.FadeOutRemaining(ageFraction) * SphereParticleMotion.UnitShare(opacityMultiplier));

    public bool IsCrowded(double x, double y, double z, float countedRadius)
    {
        if (!IsUsable(x, y, z, countedRadius)) return true;

        int cellX = Cell(x), cellY = Cell(y), cellZ = Cell(z);
        float neighborhoodPuffVolume = CountedVolume(countedRadius);
        for (int offsetX = -NeighborhoodReach; offsetX <= NeighborhoodReach; offsetX++)
        for (int offsetY = -NeighborhoodReach; offsetY <= NeighborhoodReach; offsetY++)
        for (int offsetZ = -NeighborhoodReach; offsetZ <= NeighborhoodReach; offsetZ++)
        {
            neighborhoodPuffVolume += puffVolumeByCell[CellSlot(cellX + offsetX, cellY + offsetY, cellZ + offsetZ)];
        }

        return neighborhoodPuffVolume > MaximumStackedLayers * NeighborhoodVolume;
    }

    // Mean volume over the life, since final size counts a puff growing 0.5 to 2 about three times over.
    public static float CountedRadius(float startRadius, float growthRate, float lifeSeconds)
    {
        double start = SphereParticleMotion.RadiusAt(startRadius, 0f, 0f);
        double growth = float.IsNaN(growthRate) ? 0 : Math.Max(growthRate, 0f);
        if (growth == 0 || !(lifeSeconds > 0)) return (float)start;
        if (double.IsPositiveInfinity(growth) || float.IsPositiveInfinity(lifeSeconds)) return SphereParticleMotion.MaximumRadius;

        double full = SphereParticleMotion.MaximumRadius;
        double secondsGrowing = Math.Min(lifeSeconds, (full - start) / growth);
        double end = start + growth * secondsGrowing;
        double growingVolumeSeconds = (Math.Pow(end, 4) - Math.Pow(start, 4)) / (4 * growth);
        double fullVolumeSeconds = full * full * full * (lifeSeconds - secondsGrowing);
        double meanCubedRadius = (growingVolumeSeconds + fullVolumeSeconds) / lifeSeconds;
        return (float)Math.Clamp(Math.Cbrt(meanCubedRadius), start, full);
    }

    private static bool IsUsable(double x, double y, double z, float radius) =>
        double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) && float.IsFinite(radius) && radius >= 0f;

    private static float CountedVolume(float radius)
    {
        float countedRadius = Math.Max(radius, SmallestCountedRadius);
        return 4f / 3f * MathF.PI * countedRadius * countedRadius * countedRadius;
    }

    private static int Cell(double coordinate) => (int)Math.Floor(coordinate);

    private static int CellSlot(int cellX, int cellY, int cellZ)
    {
        ulong key = (ulong)((cellX & CellKeyMask) | (cellY & CellKeyMask) << CellKeyBits
            | (cellZ & CellKeyMask) << (2 * CellKeyBits));
        key = (key ^ (key >> 30)) * MixMultiplierA;
        key = (key ^ (key >> 27)) * MixMultiplierB;
        return (int)((key ^ (key >> 31)) >> (64 - CellTableBits));
    }
}
