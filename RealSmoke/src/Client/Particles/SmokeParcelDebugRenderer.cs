using System;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using RealSmoke.Smoke;

namespace RealSmoke;

public sealed class SmokeParcelDebugRenderer : IRenderer
{
    private const int ExtentColor = unchecked((int)0xff00ffff);
    private const int VelocityColor = unchecked((int)0xffffa000);
    private const float MinimumExtent = 0.08f;
    private const float MaximumExtent = 0.5f;
    private const double MaximumVelocityLine = 1;

    private readonly ICoreClientAPI clientApi;
    private readonly SmokeParcelDebugState state;

    public SmokeParcelDebugRenderer(ICoreClientAPI clientApi, SmokeParcelDebugState state)
    {
        this.clientApi = clientApi;
        this.state = state;
    }

    public double RenderOrder => 1;
    public int RenderRange => 2048;

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (!state.Enabled) return;

        foreach (SmokeParcelDebugRecord record in state.Records)
        {
            BlockPos origin = new BlockPos(
                (int)Math.Floor(record.PositionX),
                (int)Math.Floor(record.PositionY),
                (int)Math.Floor(record.PositionZ));
            float x = (float)(record.PositionX - origin.X);
            float y = (float)(record.PositionY - origin.Y);
            float z = (float)(record.PositionZ - origin.Z);
            float extent = Math.Clamp(MathF.Cbrt(Math.Max(0, record.Amount) / SmokeParcelLimits.MaximumAmount) * MaximumExtent,
                MinimumExtent, MaximumExtent);
            clientApi.Render.RenderLine(origin, x - extent, y, z, x + extent, y, z, ExtentColor);
            clientApi.Render.RenderLine(origin, x, y - extent, z, x, y + extent, z, ExtentColor);
            clientApi.Render.RenderLine(origin, x, y, z - extent, x, y, z + extent, ExtentColor);

            double velocityLength = Math.Sqrt(
                record.VelocityX * record.VelocityX
                + record.VelocityY * record.VelocityY
                + record.VelocityZ * record.VelocityZ);
            double scale = velocityLength > MaximumVelocityLine ? MaximumVelocityLine / velocityLength : 1;
            clientApi.Render.RenderLine(origin, x, y, z,
                x + (float)(record.VelocityX * scale),
                y + (float)(record.VelocityY * scale),
                z + (float)(record.VelocityZ * scale), VelocityColor);
        }
    }

    public void Dispose() { }
}
