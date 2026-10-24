using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class SphereParticleMesh
{
    public const float UnitRadius = 0.5f;

    private const int WhiteVertexColor = unchecked((int)0xFFFFFFFF);
    private const int CornersPerTriangle = 3;

    private static readonly float GoldenRatio = (1f + MathF.Sqrt(5f)) / 2f;

    public static MeshData BuildParticle(int subdivisions)
    {
        if (subdivisions < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(subdivisions), subdivisions,
                "a particle cannot be coarser than the icosahedron it is subdivided from");
        }

        List<Vec3f> directions = IcosahedronDirections();
        List<int> triangles = IcosahedronTriangles(directions);

        for (int pass = 0; pass < subdivisions; pass++)
        {
            triangles = SubdivideOnce(directions, triangles);
        }

        return Assemble(directions, triangles);
    }

    private static MeshData Assemble(List<Vec3f> directions, List<int> triangles)
    {
        MeshData particle = new MeshData(directions.Count, triangles.Count,
            withNormals: false, withUv: true, withRgba: true, withFlags: false);

        foreach (Vec3f direction in directions)
        {
            particle.AddVertex(
                direction.X * UnitRadius, direction.Y * UnitRadius, direction.Z * UnitRadius,
                Azimuth(direction), Inclination(direction),
                WhiteVertexColor);
        }

        foreach (int corner in triangles) particle.AddIndex(corner);

        return particle;
    }

    private static float Azimuth(Vec3f direction)
    {
        return MathF.Atan2(direction.Z, direction.X) / MathF.Tau + 0.5f;
    }

    private static float Inclination(Vec3f direction)
    {
        return MathF.Acos(Math.Clamp(direction.Y, -1f, 1f)) / MathF.PI;
    }

    // The icosahedron's twelve corners are the corners of three mutually perpendicular golden
    // rectangles, which is what makes them all the same distance from the center.
    private static List<Vec3f> IcosahedronDirections()
    {
        List<Vec3f> directions = new List<Vec3f>();

        foreach (int longSign in new[] { -1, 1 })
        {
            foreach (int shortSign in new[] { -1, 1 })
            {
                directions.Add(Normalized(shortSign, longSign * GoldenRatio, 0));
                directions.Add(Normalized(0, shortSign, longSign * GoldenRatio));
                directions.Add(Normalized(longSign * GoldenRatio, 0, shortSign));
            }
        }

        return directions;
    }

    private static List<int> IcosahedronTriangles(List<Vec3f> directions)
    {
        List<int> triangles = new List<int>();

        float edgeLength = ShortestSeparation(directions);

        for (int first = 0; first < directions.Count; first++)
        {
            for (int second = first + 1; second < directions.Count; second++)
            {
                if (!Adjacent(directions, first, second, edgeLength)) continue;

                for (int third = second + 1; third < directions.Count; third++)
                {
                    if (!Adjacent(directions, first, third, edgeLength)) continue;
                    if (!Adjacent(directions, second, third, edgeLength)) continue;

                    AddOutwardFacing(triangles, directions, first, second, third);
                }
            }
        }

        return triangles;
    }

    private static float ShortestSeparation(List<Vec3f> directions)
    {
        float shortest = float.MaxValue;

        for (int first = 0; first < directions.Count; first++)
        {
            for (int second = first + 1; second < directions.Count; second++)
            {
                shortest = MathF.Min(shortest, (directions[second] - directions[first]).Length());
            }
        }

        return shortest;
    }

    private static bool Adjacent(List<Vec3f> directions, int first, int second, float edgeLength)
    {
        const float SeparationTolerance = 1.01f;
        return (directions[second] - directions[first]).Length() <= edgeLength * SeparationTolerance;
    }

    private static void AddOutwardFacing(List<int> triangles, List<Vec3f> directions, int first, int second, int third)
    {
        Vec3f a = directions[first], b = directions[second], c = directions[third];
        bool windsOutward = (b - a).Cross(c - a).Dot(a + b + c) > 0;

        triangles.Add(first);
        triangles.Add(windsOutward ? second : third);
        triangles.Add(windsOutward ? third : second);
    }

    private static List<int> SubdivideOnce(List<Vec3f> directions, List<int> triangles)
    {
        Dictionary<(int, int), int> midpoints = new Dictionary<(int, int), int>();
        List<int> finer = new List<int>(triangles.Count * 4);

        for (int corner = 0; corner < triangles.Count; corner += CornersPerTriangle)
        {
            int first = triangles[corner];
            int second = triangles[corner + 1];
            int third = triangles[corner + 2];

            int firstSplit = Midpoint(directions, midpoints, first, second);
            int secondSplit = Midpoint(directions, midpoints, second, third);
            int thirdSplit = Midpoint(directions, midpoints, third, first);

            finer.AddRange([first, firstSplit, thirdSplit]);
            finer.AddRange([second, secondSplit, firstSplit]);
            finer.AddRange([third, thirdSplit, secondSplit]);
            finer.AddRange([firstSplit, secondSplit, thirdSplit]);
        }

        return finer;
    }

    private static int Midpoint(List<Vec3f> directions, Dictionary<(int, int), int> midpoints, int from, int to)
    {
        (int, int) edge = from < to ? (from, to) : (to, from);
        if (midpoints.TryGetValue(edge, out int existing)) return existing;

        Vec3f between = directions[from] + directions[to];
        directions.Add(Normalized(between.X, between.Y, between.Z));

        midpoints[edge] = directions.Count - 1;
        return midpoints[edge];
    }

    private static Vec3f Normalized(float x, float y, float z)
    {
        float length = MathF.Sqrt(x * x + y * y + z * z);
        return new Vec3f(x / length, y / length, z / length);
    }

    public static MeshData CreateInstanceBuffer(int poolSize)
    {
        MeshData buffer = new MeshData(initialiseArrays: true);
        buffer.CustomFloats = InstanceFloats(poolSize);
        buffer.CustomBytes = InstanceBytes(poolSize);
        buffer.Flags = new int[poolSize];
        buffer.FlagsInstanced = true;
        return buffer;
    }

    public static void AttachInstanceBuffers(MeshData sphere, int poolSize)
    {
        CustomMeshDataPartFloat instanceFloats = InstanceFloats(poolSize);
        instanceFloats.Instanced = true;
        instanceFloats.StaticDraw = false;
        instanceFloats.InterleaveSizes = SphereParticle.FloatInterleaveSizes;
        instanceFloats.InterleaveStride = SphereParticle.FloatsPerInstance * sizeof(float);
        instanceFloats.InterleaveOffsets = SphereParticle.FloatInterleaveOffsets;
        sphere.CustomFloats = instanceFloats;

        CustomMeshDataPartByte instanceBytes = InstanceBytes(poolSize);
        instanceBytes.Conversion = DataConversion.NormalizedFloat;
        instanceBytes.Instanced = true;
        instanceBytes.StaticDraw = false;
        instanceBytes.InterleaveSizes = SphereParticle.ByteInterleaveSizes;
        instanceBytes.InterleaveStride = SphereParticle.BytesPerInstance;
        instanceBytes.InterleaveOffsets = SphereParticle.ByteInterleaveOffsets;
        sphere.CustomBytes = instanceBytes;

        sphere.Flags = new int[poolSize];
        sphere.FlagsInstanced = true;
    }

    private static CustomMeshDataPartFloat InstanceFloats(int poolSize)
    {
        int length = poolSize * SphereParticle.FloatsPerInstance;
        return new CustomMeshDataPartFloat { Values = new float[length], Count = length };
    }

    private static CustomMeshDataPartByte InstanceBytes(int poolSize)
    {
        int length = poolSize * SphereParticle.BytesPerInstance;
        return new CustomMeshDataPartByte { Values = new byte[length], Count = length };
    }
}
