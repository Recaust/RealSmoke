using System;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// How far below the surface that stops it a buoyant parcel comes to rest. Smoke pooled in a cell
/// forms a layer as deep as its volume spread over the cell's one-block ceiling, and within it the
/// hottest smoke rests against the surface while smoke near neutral sinks to the layer's bottom.
/// </summary>
public static class SmokeCeilingLayer
{
    // Buoyancy at which a parcel rests halfway down the layer; about 13 degrees above ambient.
    private const float HalfwayBuoyancy = 10;
    private const double DeepestRestingDepth = 1 - SmokeDisplacement.SurfaceClearance;

    public static double RestingDepth(float amountInCell, float buoyancy)
    {
        double layerDepth = LayerDepth(amountInCell);
        return SmokeDisplacement.SurfaceClearance
            + (layerDepth - SmokeDisplacement.SurfaceClearance) * ShareOfLayerBelow(buoyancy);
    }

    private static double LayerDepth(float amountInCell)
    {
        if (!(amountInCell > 0)) return SmokeDisplacement.SurfaceClearance;

        double depth = (double)amountInCell * SmokeParcelLimits.VolumePerAmount;
        return Math.Clamp(depth, SmokeDisplacement.SurfaceClearance, DeepestRestingDepth);
    }

    private static double ShareOfLayerBelow(float buoyancy)
    {
        if (float.IsNaN(buoyancy)) return 1;

        double strength = Math.Abs((double)buoyancy);
        return double.IsInfinity(strength) ? 0 : HalfwayBuoyancy / (HalfwayBuoyancy + strength);
    }
}
