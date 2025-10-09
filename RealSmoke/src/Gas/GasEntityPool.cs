using System.Collections.Generic;

namespace RealSmoke;

// Only deactivated entities are stored here
// This reduces spawning and despawning
public class GasEntityPool<T> where T : EntityGasBase
{
    private readonly LinkedList<T> _list = new LinkedList<T>();
    private readonly Dictionary<T, LinkedListNode<T>> _map = new Dictionary<T, LinkedListNode<T>>();

    public int Count => _list.Count;

    public void Add(T item)
    {
        if (_map.ContainsKey(item)) return;
        var node = _list.AddLast(item);
        _map[item] = node;
    }

    public T Reactivate()
    {
        if (_list.First == null) return null;
        var value = _list.First.Value;
        _list.RemoveFirst();
        _map.Remove(value);
        return value;
    }

    public bool Remove(T item)
    {
        if (_map.TryGetValue(item, out var node))
        {
            _list.Remove(node);
            _map.Remove(item);
            return true;
        }
        return false;
    }
}