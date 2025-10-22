using RealSmoke.Pooling.Interfaces;
using System;
using System.Collections.Generic;

namespace RealSmoke.Pooling;

public abstract class PoolBase<T>(int capacity = 100) : IPool<T>
{
    public int Capacity { get; set; } = capacity;

    /// <summary>
    /// The items available in the pool
    /// </summary>
    protected readonly Stack<T> items = [];

    public abstract T Rent();
    
    public abstract void Return(T item);
}
