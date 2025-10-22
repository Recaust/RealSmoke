using System;

namespace RealSmoke.Pooling.Interfaces;

public interface IPool<T> : IPool
{
    /// <summary>
    /// Rent an item from the pool, or create a new one if the pool is empty
    /// </summary>
    public T Rent();

    /// <summary>
    /// Returns an item to the pool, if the pool is full the item will be discarded
    /// </summary>
    public void Return(T item);
}

public interface IPool
{
    /// <summary>
    /// How many items the pool can hold, any items beyond this will be discarded
    /// </summary>
    public int Capacity { get; set; }
}
