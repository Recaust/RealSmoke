using System;
using System.Collections.Generic;

namespace RealSmoke;

// Only deactivated entities are stored here
// This reduces spawning and despawning
public class GasEntityPool<T> where T : EntityGasBase
{
    public static readonly GasEntityPool<T> Shared = new GasEntityPool<T>();
    
    private readonly LinkedList<T> poolQueue = new LinkedList<T>();
    private readonly Dictionary<T, LinkedListNode<T>> poolMap = new Dictionary<T, LinkedListNode<T>>();

    public int Count => poolQueue.Count;

    public void Add(T item)
    {
        if (poolMap.ContainsKey(item)) return;
        
        var node = poolQueue.AddLast(item);
        poolMap[item] = node;
    }

    public T TryPop()
    {
        if (poolQueue.First == null) return null;
        
        var value = poolQueue.First.Value;
        poolQueue.RemoveFirst();
        poolMap.Remove(value);
        
        return value;
    }

    public bool Remove(T item)
    {
        if (poolMap.TryGetValue(item, out var node))
        {
            poolQueue.Remove(node);
            poolMap.Remove(item);
            return true;
        }
        
        return false;
    }
}