using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

// Queries take regions as generic struct parameters, so each shape's Contains is inlined rather
// than called through the interface.
public interface ISmokeQueryRegion
{
    double MinX { get; }
    double MinY { get; }
    double MinZ { get; }
    double MaxX { get; }
    double MaxY { get; }
    double MaxZ { get; }
    double CenterX { get; }
    double CenterZ { get; }
    bool Contains(double x, double y, double z);
}

public readonly struct SmokeQueryCylinder : ISmokeQueryRegion
{
    private readonly double centerY;
    private readonly double horizontalRange;
    private readonly double horizontalRangeSquared;
    private readonly double verticalRange;

    public SmokeQueryCylinder(Vec3d center, double horizontalRange, double verticalRange)
    {
        if (horizontalRange < 0 || verticalRange < 0)
        {
            throw new ArgumentOutOfRangeException(horizontalRange < 0 ? nameof(horizontalRange) : nameof(verticalRange));
        }

        CenterX = center.X;
        centerY = center.Y;
        CenterZ = center.Z;
        this.horizontalRange = horizontalRange;
        horizontalRangeSquared = horizontalRange * horizontalRange;
        this.verticalRange = verticalRange;
    }

    public double MinX => CenterX - horizontalRange;
    public double MinY => centerY - verticalRange;
    public double MinZ => CenterZ - horizontalRange;
    public double MaxX => CenterX + horizontalRange;
    public double MaxY => centerY + verticalRange;
    public double MaxZ => CenterZ + horizontalRange;
    public double CenterX { get; }
    public double CenterZ { get; }

    public bool Contains(double x, double y, double z)
    {
        double xDistance = x - CenterX;
        double zDistance = z - CenterZ;
        return xDistance * xDistance + zDistance * zDistance <= horizontalRangeSquared
            && Math.Abs(y - centerY) <= verticalRange;
    }
}

public readonly struct SmokeQueryBox : ISmokeQueryRegion
{
    public SmokeQueryBox(double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
    {
        MinX = minX;
        MinY = minY;
        MinZ = minZ;
        MaxX = maxX;
        MaxY = maxY;
        MaxZ = maxZ;
    }

    public double MinX { get; }
    public double MinY { get; }
    public double MinZ { get; }
    public double MaxX { get; }
    public double MaxY { get; }
    public double MaxZ { get; }
    public double CenterX => (MinX + MaxX) / 2;
    public double CenterZ => (MinZ + MaxZ) / 2;

    public bool Contains(double x, double y, double z)
    {
        return x >= MinX && x <= MaxX
            && y >= MinY && y <= MaxY
            && z >= MinZ && z <= MaxZ;
    }
}

public readonly struct SmokeQuerySphere : ISmokeQueryRegion
{
    private readonly double centerY;
    private readonly double radius;
    private readonly double radiusSquared;

    public SmokeQuerySphere(double centerX, double centerY, double centerZ, double radius)
    {
        if (radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));

        CenterX = centerX;
        this.centerY = centerY;
        CenterZ = centerZ;
        this.radius = radius;
        radiusSquared = radius * radius;
    }

    public double MinX => CenterX - radius;
    public double MinY => centerY - radius;
    public double MinZ => CenterZ - radius;
    public double MaxX => CenterX + radius;
    public double MaxY => centerY + radius;
    public double MaxZ => CenterZ + radius;
    public double CenterX { get; }
    public double CenterZ { get; }

    public bool Contains(double x, double y, double z)
    {
        double xDistance = x - CenterX;
        double yDistance = y - centerY;
        double zDistance = z - CenterZ;
        return xDistance * xDistance + yDistance * yDistance + zDistance * zDistance <= radiusSquared;
    }
}
