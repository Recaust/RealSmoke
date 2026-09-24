using System;
using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace RealSmoke;

// Every puff a parcel releases in one batch shares the parcel's position, so the room around it is
// measured once from one pass over the nearby collision boxes and then dealt out puff by puff.
public sealed class SphereSpawnSites
{
    public const double SiteSpacing = SphereParticleOcclusion.SpawnOpeningVoxels / SphereParticleOcclusion.VoxelsPerBlock;
    public const double MaximumNudge = SiteSpacing / 2;

    private const int SitesPerAxis = 3;
    private const int SiteCount = SitesPerAxis * SitesPerAxis * SitesPerAxis;
    private const int CentreSiteOffset = SitesPerAxis / 2;
    private const int BoundsPerObstacle = 6;

    private readonly List<double> obstacleBounds = new List<double>();
    private readonly double[] siteRooms = new double[SiteCount];
    private readonly Vec3d parcelPosition = new Vec3d();
    private readonly Vec3d siteScratch = new Vec3d();
    private double roomCap;

    public double Reach => SiteSpacing * CentreSiteOffset + roomCap;

    public void Begin(Vec3d parcel, float largestRadius)
    {
        parcelPosition.Set(parcel);
        roomCap = float.IsFinite(largestRadius) ? Math.Max(largestRadius, 0f) + MaximumNudge : 0;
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

    // A shrunk puff already touches the geometry around it, and growing would push it through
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
        bool radiusIsUsable = float.IsFinite(requestedRadius) && requestedRadius > 0f;
        int site = radiusIsUsable ? PickSite(requestedRadius, random) : -1;
        if (site < 0) return false;

        double room = siteRooms[site];
        radius = RadiusWithin(Math.Min(requestedRadius, room));
        double nudge = Math.Min(room - radius, MaximumNudge);
        Vec3d centre = SitePosition(site, siteScratch);
        positionX = centre.X + Nudge(random, nudge);
        positionY = centre.Y + Nudge(random, nudge);
        positionZ = centre.Z + Nudge(random, nudge);
        return true;
    }

    // A random site among those the puff fits whole, so a batch spreads out; failing that the
    // roomiest, so the puff is shrunk as little as possible.
    private int PickSite(float requestedRadius, Random random)
    {
        int fullFitCount = 0;
        int roomiestSite = -1;
        for (int site = 0; site < SiteCount; site++)
        {
            if (siteRooms[site] >= requestedRadius) fullFitCount++;
            if (siteRooms[site] > 0 && (roomiestSite < 0 || siteRooms[site] > siteRooms[roomiestSite])) roomiestSite = site;
        }

        if (fullFitCount == 0) return roomiestSite;

        int remaining = random.Next(fullFitCount);
        for (int site = 0; site < SiteCount; site++)
        {
            if (siteRooms[site] < requestedRadius) continue;
            if (remaining-- == 0) return site;
        }

        return roomiestSite;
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

    private static double SiteOffset(int index) => (index - CentreSiteOffset) * SiteSpacing;

    private static double Nudge(Random random, double limit) => (random.NextDouble() * 2 - 1) * limit;
}
