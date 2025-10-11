using RealSmoke.Pooling;
using System;
using Vintagestory.API.Server;

namespace RealSmoke;

public class SmokeEntityPool(ICoreServerAPI serverApi) : ComplexPoolBase<EntitySmoke>
{
    /// <summary>
    /// Shared pool for smoke entities
    /// </summary>
    /// <remarks>This is only usable on server side</remarks>
    public static SmokeEntityPool Shared { get; internal set; }

    protected override EntitySmoke CreateNewItem()
    {
        //Console.WriteLine("Creating new smoke entity");
        var entity = new EntitySmoke();
        serverApi.World.SpawnEntity(entity);

        return entity;
    }
}