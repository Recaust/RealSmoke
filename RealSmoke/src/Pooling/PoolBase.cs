using System;
using System.Collections.Generic;

namespace RealSmoke.Pooling;

public abstract class ComplexPoolBase<T> : PoolBase<T> where T : IPoolItem
{
    public sealed override T Rent()
    {
        T item;
        
        while (items.TryPop(out item))
        {
            if (item.IsPoolItemValid())
            {
                item.OnRentFromPool();
                return item;
            }

            if(item is IDisposable disposable) disposable.Dispose();
        }

        item = CreateNewItem();
        item.OnRentFromPool();
        return item;
    }

    public sealed override void Return(T item)
    {
        if(items.Count >= Capacity)
        {
            if(item is IDisposable disposable) disposable.Dispose();
            return;
        }

        item.OnReturnToPool();
        items.Push(item);
    }

    protected abstract T CreateNewItem();
}

public abstract class PoolBase<T> : IPool<T>
{
    public int Capacity { get; set; } = 100;

    /// <summary>
    /// The items available in the pool
    /// </summary>
    protected readonly Stack<T> items = [];

    public abstract T Rent();
    
    public abstract void Return(T item);
}
