using Vintagestory.API.Util;

namespace RealSmoke;

// Points inside a block, authored once and placed on every variant: picked by block code and turned with the block's facing.
public static class BlockVariantPoints
{
    private const int QuarterTurnsPerCircle = 4;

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

    public static T FirstMatch<T>((string Pattern, T Value)[] candidates, string code, T fallback)
    {
        if (code == null) return fallback;
        foreach ((string pattern, T value) in candidates)
        {
            if (WildcardUtil.Match(pattern, code)) return value;
        }
        return fallback;
    }
}
