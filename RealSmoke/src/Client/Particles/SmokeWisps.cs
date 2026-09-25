using System;
using Vintagestory.API.Client;
using Vintagestory.API.Util;

namespace RealSmoke;

public readonly record struct SmokeWispShape(int Count, float Height, float Spread, float OriginX, float OriginY, float OriginZ)
{
    public const int MaximumWispsPerFire = 8;
    public const float ShortestVisibleHeight = 0.1f;

    public static SmokeWispShape Create(int count, float height, float spread, float originX, float originY, float originZ)
    {
        bool canRise = float.IsFinite(height) && height >= ShortestVisibleHeight;
        int drawnCount = canRise ? Math.Clamp(count, 0, MaximumWispsPerFire) : 0;
        float usableSpread = float.IsFinite(spread) && spread > 0 ? spread : 0;
        return new SmokeWispShape(drawnCount, height, usableSpread, originX, originY, originZ);
    }

    public SmokeWispShape ClippedTo(float clearHeight) =>
        Create(Count, float.IsNaN(clearHeight) ? 0 : Math.Min(Height, clearHeight), Spread, OriginX, OriginY, OriginZ);
}

// Each wisp is one instance of a shared ribbon; the vertex shader bends and animates it, so the
// CPU only says where each ribbon starts and how it is proportioned.
public static class SmokeWisps
{
    public const int FloatsPerInstance = 11;
    public static readonly int[] FloatInterleaveSizes = [3, 4, 4];
    public static readonly int[] FloatInterleaveOffsets = [0, 12, 28];

    private const int MinimumSegments = 1;
    private const int IndicesPerSegment = 6;
    private const int QuarterTurnsPerCircle = 4;
    private const float LeftEdge = -1f;
    private const float RightEdge = 1f;

    private const float WidthPerHeight = 0.08f;
    public const float WidenTowardTip = 1.0f;
    public const float SwayAmplitudePerHeight = 0.12f;
    public const float SwayWavelengthsAlongWisp = 0.5f;
    public const float SecondarySwayShare = 0.3f;
    public const float SecondarySwayRatio = 2.0f;
    public const float DepthSwayRatio = 0.8f;
    private const float HeightVariance = 0.35f;
    private const float StrengthVariance = 0.5f;
    // Wisps take evenly spaced bearings around the fire, each nudged within this share of its slot,
    // and keep at least this share of the spread from the centre, so none leaves a side bare.
    private const float BearingJitterShare = 0.2f;
    private const float InnermostSpreadShare = 0.5f;
    private const float LightChannelScale = 1f / 255f;

    public static float WidestHalfWidthPerHeight => 0.5f * WidthPerHeight * (1 + WidenTowardTip);

    // The centre line is height * a^2 * amplitude * sin(k a) per sway term, for a from 0 to 1.
    // Its curvature is at most |r''| / |r'|^2, and r' always climbs by one height, so the radius
    // is bounded below by one height over the sum of each term's largest second derivative.
    public static float TightestBendRadiusPerHeight
    {
        get
        {
            float primaryWavenumber = SwayWavelengthsAlongWisp * MathF.Tau;
            return 1f / (LargestSwayCurvature(SwayAmplitudePerHeight, primaryWavenumber)
                         + LargestSwayCurvature(SwayAmplitudePerHeight * SecondarySwayShare, primaryWavenumber * SecondarySwayRatio)
                         + LargestSwayCurvature(SwayAmplitudePerHeight, primaryWavenumber * DepthSwayRatio));
        }
    }

    public static MeshData BuildRibbon(int segments)
    {
        int segmentCount = Math.Max(segments, MinimumSegments);
        int vertexCount = (segmentCount + 1) * 2;
        MeshData ribbon = new MeshData(vertexCount, segmentCount * IndicesPerSegment,
            withNormals: false, withUv: false, withRgba: false, withFlags: false);

        for (int step = 0; step <= segmentCount; step++)
        {
            float alongRibbon = (float)step / segmentCount;
            AddRibbonVertex(ribbon, LeftEdge, alongRibbon);
            AddRibbonVertex(ribbon, RightEdge, alongRibbon);
        }

        for (int segment = 0; segment < segmentCount; segment++)
        {
            int lowerLeft = segment * 2;
            ribbon.AddIndices(lowerLeft, lowerLeft + 1, lowerLeft + 3, lowerLeft, lowerLeft + 3, lowerLeft + 2);
        }

        return ribbon;
    }

    // Origins are authored for a block facing north, as vanilla authors its models; each facing
    // turns them as far as the blocktype turns its shape.
    public static (float X, float Z) RotateToFacing(float x, float z, string facing) => facing switch
    {
        "west" => RotateQuarterTurns(x, z, 1),
        "south" => RotateQuarterTurns(x, z, 2),
        "east" => RotateQuarterTurns(x, z, 3),
        _ => (x, z)
    };

    public static (float X, float Z) RotateQuarterTurns(float x, float z, int quarterTurns)
    {
        int turnsWithinCircle = (quarterTurns % QuarterTurnsPerCircle + QuarterTurnsPerCircle) % QuarterTurnsPerCircle;
        return turnsWithinCircle switch
        {
            1 => (z, 1 - x),
            2 => (1 - x, 1 - z),
            3 => (1 - z, x),
            _ => (x, z)
        };
    }

    public static int TrailingNumber(string text)
    {
        if (string.IsNullOrEmpty(text)) return -1;
        int digitsStart = text.Length;
        while (digitsStart > 0 && char.IsAsciiDigit(text[digitsStart - 1])) digitsStart--;
        return digitsStart < text.Length && int.TryParse(text.AsSpan(digitsStart), out int number) ? number : -1;
    }

    public static T FirstMatch<T>((string Pattern, T Value)[] candidates, string code, T fallback)
    {
        if (code == null) return fallback;
        foreach ((string pattern, T value) in candidates)
        {
            if (WildcardUtil.Match(pattern, code)) return value;
        }
        return fallback;
    }

    public static float Seed(int blockX, int blockY, int blockZ, int wisp)
    {
        uint hash = unchecked((uint)blockX * 0x8DA6B343u ^ (uint)blockY * 0xD8163841u
                              ^ (uint)blockZ * 0xCB1AB31Fu ^ (uint)wisp * 0x165667B1u);
        hash ^= hash >> 15;
        hash = unchecked(hash * 0x2C1B3C6Du);
        hash ^= hash >> 12;
        hash = unchecked(hash * 0x297A2D39u);
        hash ^= hash >> 15;
        return (hash >> 8) * (1f / (1 << 24));
    }

    public static bool IsInRange(double dx, double dy, double dz, float rangeBlocks) =>
        dx * dx + dy * dy + dz * dz <= (double)rangeBlocks * rangeBlocks;

    // firstWispOrdinal numbers the wisps of every shape in one block apart, so separate wicks there
    // take separate seeds.
    public static int Write(float[] instances, int written, int capacity, in SmokeWispShape shape, int firstWispOrdinal,
        int blockX, int blockY, int blockZ, double eyeX, double eyeY, double eyeZ, int lightRgbs)
    {
        for (int wisp = 0; wisp < shape.Count && written < capacity; wisp++, written++)
        {
            int ordinal = firstWispOrdinal + wisp;
            float animationSeed = Seed(blockX, blockY, blockZ, ordinal * 2);
            float placementSeed = Seed(blockX, blockY, blockZ, ordinal * 2 + 1);
            float angle = Bearing(wisp, shape.Count, Seed(blockX, blockY, blockZ, -1 - firstWispOrdinal), animationSeed);
            float radius = shape.Spread * (InnermostSpreadShare + (1 - InnermostSpreadShare) * placementSeed);
            float height = shape.Height * (1 - HeightVariance * placementSeed);

            int slot = written * FloatsPerInstance;
            instances[slot] = (float)(blockX - eyeX) + shape.OriginX + radius * MathF.Cos(angle);
            instances[slot + 1] = (float)(blockY - eyeY) + shape.OriginY;
            instances[slot + 2] = (float)(blockZ - eyeZ) + shape.OriginZ + radius * MathF.Sin(angle);
            instances[slot + 3] = height;
            instances[slot + 4] = height * WidthPerHeight;
            instances[slot + 5] = animationSeed;
            instances[slot + 6] = 1 - StrengthVariance * animationSeed;
            WriteLight(instances, slot + 7, lightRgbs);
        }

        return written;
    }

    private static float Bearing(int wisp, int wispCount, float fireTurn, float wispSeed)
    {
        float jitter = (wispSeed - 0.5f) * 2 * BearingJitterShare;
        return (wisp + fireTurn + jitter) / wispCount * MathF.Tau;
    }

    private static float LargestSwayCurvature(float amplitude, float wavenumber) =>
        amplitude * (2 + 4 * wavenumber + wavenumber * wavenumber);

    private static void AddRibbonVertex(MeshData ribbon, float edge, float alongRibbon)
    {
        int slot = ribbon.VerticesCount * 3;
        ribbon.xyz[slot] = edge;
        ribbon.xyz[slot + 1] = alongRibbon;
        ribbon.xyz[slot + 2] = 0;
        ribbon.VerticesCount++;
    }

    private static void WriteLight(float[] instances, int slot, int lightRgbs)
    {
        for (int channel = 0; channel < 4; channel++)
        {
            instances[slot + channel] = ((lightRgbs >> (channel * 8)) & 0xFF) * LightChannelScale;
        }
    }
}
