using System;
using Vintagestory.API.MathTools;

namespace RealSmoke;

public static class SmokeWispClearance
{
    // A wisp ending exactly at a surface would draw its sway into it; its tip is faint by then.
    private const float GapBelowObstacle = 0.05f;

    public static float Measure(double originX, double originY, double originZ, float height,
        Func<int, int, int, Cuboidf[]> collisionBoxesAt)
    {
        if (!float.IsFinite(height) || height <= 0) return 0;

        int blockX = (int)Math.Floor(originX);
        int blockZ = (int)Math.Floor(originZ);
        float withinBlockX = (float)(originX - blockX);
        float withinBlockZ = (float)(originZ - blockZ);
        int lowestBlockY = (int)Math.Floor(originY);
        int highestBlockY = (int)Math.Floor(originY + height);

        for (int blockY = lowestBlockY; blockY <= highestBlockY; blockY++)
        {
            double obstacleBottom = LowestBottomAbove(collisionBoxesAt(blockX, blockY, blockZ), blockY, originY, withinBlockX, withinBlockZ);
            if (obstacleBottom < double.MaxValue) return (float)Math.Clamp(obstacleBottom - originY - GapBelowObstacle, 0, height);
        }

        return height;
    }

    // A box reaching below the origin holds the flame itself, like a candle's own wax or a
    // chandelier's frame, and is not something the wisp rises into.
    private static double LowestBottomAbove(Cuboidf[] boxes, int blockY, double originY, float withinBlockX, float withinBlockZ)
    {
        double lowestBottom = double.MaxValue;
        if (boxes == null) return lowestBottom;

        foreach (Cuboidf box in boxes)
        {
            if (box == null) continue;
            bool coversColumn = withinBlockX >= box.X1 && withinBlockX <= box.X2 && withinBlockZ >= box.Z1 && withinBlockZ <= box.Z2;
            double bottom = blockY + box.Y1;
            if (coversColumn && bottom >= originY) lowestBottom = Math.Min(lowestBottom, bottom);
        }

        return lowestBottom;
    }
}
