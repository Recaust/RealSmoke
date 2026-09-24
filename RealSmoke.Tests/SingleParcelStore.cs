using System;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

internal static class SingleParcelStore
{
    public static SmokeParcelState Run(SmokeParcelState state, Action<SmokeParcelStore, int> stage)
    {
        SmokeParcelStore store = new SmokeParcelStore(1);
        store.TryCreate(state, out SmokeParcelHandle handle);
        stage(store, 0);
        store.TryGet(handle, out SmokeParcelState advanced);
        return advanced;
    }
}
