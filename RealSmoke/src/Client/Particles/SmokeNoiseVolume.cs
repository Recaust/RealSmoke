using System;
using System.Threading.Tasks;

namespace RealSmoke;

// The gradient noise particlessphere.fsh shapes every puff with, baked once into a tiling texture so
// that a pixel pays one filtered read per octave instead of hashing eight lattice corners.
public static class SmokeNoiseVolume
{
    public const int CellsPerSide = 16;

    // Enough samples per noise cell that linear filtering between them reads as the smooth field.
    public const int TexelsPerCell = 8;

    // gnoise's scale in noise3d.ash, which every threshold in particlessphere.fsh was tuned against.
    private const float NoiseAmplitude = 1.2f;

    // The permutation polynomial of noise3d.ash, (34x + 1)x mod 289.
    private const int HashPeriod = 289;
    private const int HashMultiplier = 34;

    // Coprime to the hash period, so each gradient component runs through every residue.
    private const int SecondGradientSpread = 179;
    private const int ThirdGradientSpread = 251;

    private const float TexelCenter = 0.5f;

    public static float[] Bake(int cellsPerSide, int texelsPerCell)
    {
        if (cellsPerSide <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellsPerSide), cellsPerSide, "a volume needs at least one noise cell");
        }

        if (texelsPerCell <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(texelsPerCell), texelsPerCell, "a noise cell needs at least one texel");
        }

        int side = cellsPerSide * texelsPerCell;
        float[] texels = new float[side * side * side];

        Parallel.For(0, side, z =>
        {
            float cellZ = (z + TexelCenter) / texelsPerCell;

            for (int y = 0; y < side; y++)
            {
                float cellY = (y + TexelCenter) / texelsPerCell;

                for (int x = 0; x < side; x++)
                {
                    texels[x + side * (y + side * z)] = Sample((x + TexelCenter) / texelsPerCell, cellY, cellZ, cellsPerSide);
                }
            }
        });

        return texels;
    }

    public static float Sample(float x, float y, float z, int periodInCells)
    {
        int cellX = (int)MathF.Floor(x);
        int cellY = (int)MathF.Floor(y);
        int cellZ = (int)MathF.Floor(z);

        float withinX = x - cellX;
        float withinY = y - cellY;
        float withinZ = z - cellZ;

        float along00 = Lerp(
            CornerContribution(cellX, cellY, cellZ, withinX, withinY, withinZ, periodInCells),
            CornerContribution(cellX, cellY, cellZ + 1, withinX, withinY, withinZ - 1f, periodInCells),
            SmoothBlend(withinZ));
        float along10 = Lerp(
            CornerContribution(cellX + 1, cellY, cellZ, withinX - 1f, withinY, withinZ, periodInCells),
            CornerContribution(cellX + 1, cellY, cellZ + 1, withinX - 1f, withinY, withinZ - 1f, periodInCells),
            SmoothBlend(withinZ));
        float along01 = Lerp(
            CornerContribution(cellX, cellY + 1, cellZ, withinX, withinY - 1f, withinZ, periodInCells),
            CornerContribution(cellX, cellY + 1, cellZ + 1, withinX, withinY - 1f, withinZ - 1f, periodInCells),
            SmoothBlend(withinZ));
        float along11 = Lerp(
            CornerContribution(cellX + 1, cellY + 1, cellZ, withinX - 1f, withinY - 1f, withinZ, periodInCells),
            CornerContribution(cellX + 1, cellY + 1, cellZ + 1, withinX - 1f, withinY - 1f, withinZ - 1f, periodInCells),
            SmoothBlend(withinZ));

        float nearX = Lerp(along00, along01, SmoothBlend(withinY));
        float farX = Lerp(along10, along11, SmoothBlend(withinY));

        return NoiseAmplitude * Lerp(nearX, farX, SmoothBlend(withinX));
    }

    private static float CornerContribution(
        int latticeX, int latticeY, int latticeZ, float fromX, float fromY, float fromZ, int periodInCells)
    {
        int hash = Permute(Permute(Permute(Wrap(latticeX, periodInCells)) + Wrap(latticeY, periodInCells))
                           + Wrap(latticeZ, periodInCells));

        return GradientComponent(hash) * fromX
               + GradientComponent(hash * SecondGradientSpread) * fromY
               + GradientComponent(hash * ThirdGradientSpread) * fromZ;
    }

    private static int Permute(int value) => (HashMultiplier * value + 1) * value % HashPeriod;

    private static int Wrap(int lattice, int periodInCells) => ((lattice % periodInCells) + periodInCells) % periodInCells;

    private static float GradientComponent(int spreadHash) => spreadHash % HashPeriod / (float)HashPeriod * 2f - 1f;

    private static float SmoothBlend(float within) => within * within * (3f - 2f * within);

    private static float Lerp(float from, float to, float amount) => from + (to - from) * amount;
}
