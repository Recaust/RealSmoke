using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// Every particle a parcel releases in one batch shares the parcel's position, so the room around it is
// measured once from one pass over the nearby collision boxes and then dealt out particle by particle.
public sealed class SphereSpawnSites
{
    private const int SitesPerAxis = 3;
    private const int SiteCount = SitesPerAxis * SitesPerAxis * SitesPerAxis;
    private const int CenterSiteOffset = SitesPerAxis / 2;
    private const int BoundsPerObstacle = 6;
    public const double MinimumSiteSpacing = 1 / SphereParticleOcclusion.VoxelsPerBlock;

    private readonly List<double> obstacleBounds = new List<double>();
    private readonly double[] siteRooms = new double[SiteCount];
    private readonly Vec3d parcelPosition = new Vec3d();
    private readonly Vec3d siteScratch = new Vec3d();
    private double roomCap;
    private double siteSpacing;

    public double Reach => siteSpacing * CenterSiteOffset + roomCap;

    private double MaximumSpawnOffset => siteSpacing / 2;

    public void Begin(Vec3d parcel, float largestRadius, double siteSpacing)
    {
        parcelPosition.Set(parcel);
        this.siteSpacing = double.IsFinite(siteSpacing) && siteSpacing > 0 ? siteSpacing : MinimumSiteSpacing;
        roomCap = float.IsFinite(largestRadius) ? Math.Max(largestRadius, 0f) + MaximumSpawnOffset : 0;
        obstacleBounds.Clear();
    }

    public void AddObstacle(Cuboidf box, int blockX, int blockY, int blockZ)
    {
        obstacleBounds.Add(box.X1 + blockX);
        obstacleBounds.Add(box.Y1 + blockY);
        obstacleBounds.Add(box.Z1 + blockZ);
        obstacleBounds.Add(box.X2 + blockX);
        obstacleBounds.Add(box.Y2 + blockY);
        obstacleBounds.Add(box.Z2 + blockZ);
    }

    public void Measure()
    {
        for (int site = 0; site < SiteCount; site++)
        {
            double room = RoomAt(SitePosition(site, siteScratch));
            siteRooms[site] = room >= SphereParticleOcclusion.MinimumSpawnRadius ? room : 0;
        }
    }

    // A shrunk particle already touches the geometry around it, and growing would push it through
    // walls the occlusion mask cannot clip. It still carries all its matter, packed tighter.
    public bool TryPlace(ref SphereParticleSpawn request, Random random)
    {
        float requestedRadius = request.Radius;
        if (!TryTake(requestedRadius, random, out request.PositionX, out request.PositionY, out request.PositionZ,
                out request.Radius)) return false;

        if (request.Radius < requestedRadius)
        {
            request.GrowthRate = 0f;
            request.PersistentDepth = SphereParticleMotion.ConservedDepth(request.PersistentDepth, requestedRadius, request.Radius);
            request.SteamDepth = SphereParticleMotion.ConservedDepth(request.SteamDepth, requestedRadius, request.Radius);
        }

        return true;
    }

    public bool TryTake(float requestedRadius, Random random, out double positionX, out double positionY,
        out double positionZ, out float radius)
    {
        positionX = positionY = positionZ = 0;
        radius = 0f;
        bool radiusIsValid = float.IsFinite(requestedRadius) && requestedRadius > 0f;
        int site = radiusIsValid ? PickSite(requestedRadius, random) : -1;
        if (site < 0) return false;

        double room = siteRooms[site];
        radius = RadiusWithin(Math.Min(requestedRadius, room));
        double offsetLimit = Math.Min(room - radius, MaximumSpawnOffset);
        Vec3d center = SitePosition(site, siteScratch);
        positionX = center.X + SpawnOffset(random, offsetLimit);
        positionY = center.Y + SpawnOffset(random, offsetLimit);
        positionZ = center.Z + SpawnOffset(random, offsetLimit);
        return true;
    }

    // A random site among those the particle fits whole, so a batch spreads out; failing that the
    // one with the most clearance, so the particle is shrunk as little as possible.
    private int PickSite(float requestedRadius, Random random)
    {
        int fullFitCount = 0;
        int siteWithMostClearance = -1;
        for (int site = 0; site < SiteCount; site++)
        {
            if (siteRooms[site] >= requestedRadius) fullFitCount++;
            if (siteRooms[site] > 0 && (siteWithMostClearance < 0 || siteRooms[site] > siteRooms[siteWithMostClearance])) siteWithMostClearance = site;
        }

        if (fullFitCount == 0) return siteWithMostClearance;

        int remaining = random.Next(fullFitCount);
        for (int site = 0; site < SiteCount; site++)
        {
            if (siteRooms[site] < requestedRadius) continue;
            if (remaining-- == 0) return site;
        }

        return siteWithMostClearance;
    }

    private double RoomAt(Vec3d site)
    {
        double room = roomCap;
        for (int bound = 0; bound < obstacleBounds.Count && room > 0; bound += BoundsPerObstacle)
        {
            room = Math.Min(room, SphereParticleOcclusion.SpawnRoom(
                obstacleBounds[bound], obstacleBounds[bound + 1], obstacleBounds[bound + 2],
                obstacleBounds[bound + 3], obstacleBounds[bound + 4], obstacleBounds[bound + 5],
                parcelPosition, site));
        }

        return room;
    }

    private Vec3d SitePosition(int site, Vec3d into)
    {
        return into.Set(
            parcelPosition.X + SiteOffset(site % SitesPerAxis),
            parcelPosition.Y + SiteOffset(site / SitesPerAxis % SitesPerAxis),
            parcelPosition.Z + SiteOffset(site / (SitesPerAxis * SitesPerAxis)));
    }

    private static float RadiusWithin(double room)
    {
        float radius = (float)room;
        return radius > room ? MathF.BitDecrement(radius) : radius;
    }

    private double SiteOffset(int index) => (index - CenterSiteOffset) * siteSpacing;

    private static double SpawnOffset(Random random, double limit) => (random.NextDouble() * 2 - 1) * limit;
}
