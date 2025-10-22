using RealSmoke.Pooling.Interfaces;
using System;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace RealSmoke.Pooling;

public sealed class EntityPool<T> : PoolBase<T>, IDisposable where T : Entity, IPoolItem, new()
{
    private readonly ICoreServerAPI serverApi;
    public EntityPool(ICoreServerAPI serverApi, int capacity = 500) : base(capacity)
    {
        this.serverApi = serverApi;
        serverApi.Event.RegisterGameTickListener(CleanupPoolItems, CleanupTimerIntervalMs);
    }

    public const int CleanupTimerIntervalMs = 10_000;

    public sealed override T Rent()
    {
        T item;
        
        while (items.TryPop(out item))
        {
            if (item.IsPoolItemValid()) break;
            CleanupItem(item);
        }
        
        LowestPoolItemsCount = Math.Min(LowestPoolItemsCount, items.Count);
        item ??= SpawnNew();
        item.OnRentFromPool();

        #if DEBUG
        RentedFromPool++;
        #endif
        return item;
    }

    //TODO test to see if we can re-use depsawned entities and just respawn them
    private T SpawnNew()
    {
        var entity = new T();
        serverApi.World.SpawnEntity(entity);
        #if DEBUG
        NewItemsCreated++;
        #endif
        return entity;
    }

    public sealed override void Return(T item)
    {
        if(items.Count >= Capacity)
        {
            CleanupItem(item);
            return;
        }

        item.OnReturnToPool();
        items.Push(item);

        #if DEBUG
        ReturnedToPool++;
        #endif
    }

    private void CleanupItem(T item)
    {
        if(item is IDisposable disposable) disposable.Dispose();

        #if DEBUG
        CleanedUpItems++;
        #endif
    }

    public void Dispose()
    {
        while (items.TryPop(out T item))
        {
            CleanupItem(item);
        }
    }


    public void CleanupPoolItems(float deltaTime)
    {
        var itemsToCleanup = LowestPoolItemsCount;
        while (itemsToCleanup > 0 && items.TryPop(out T item))
        {
            CleanupItem(item);
            itemsToCleanup--;
        }

        #if DEBUG

        Console.WriteLine($"[EntityPool<{typeof(T).Name}>] Pool Size: {items.Count}, Lowest Pool Size: {LowestPoolItemsCount}, Cleaned Up Items: {CleanedUpItems}, Returned To Pool: {ReturnedToPool}, Rented From Pool: {RentedFromPool}, New Items Created: {NewItemsCreated}");

        NewItemsCreated = 0;
        CleanedUpItems = 0;
        ReturnedToPool = 0;
        RentedFromPool = 0;
        
        #endif
        LowestPoolItemsCount = items.Count;
    }

    private int LowestPoolItemsCount;

    #if DEBUG
    
    private int NewItemsCreated;
    private int CleanedUpItems;
    private int ReturnedToPool;
    private int RentedFromPool;

    #endif
}
