using System.Diagnostics.CodeAnalysis;

namespace Samples.UnitTesting;

public sealed class LruCache<TKey, TValue>(int capacity)
    where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> _nodes = [];
    private readonly LinkedList<KeyValuePair<TKey, TValue>> _newestFirst = new();

    public int Count => _nodes.Count;

    public void Set(TKey key, TValue value)
    {
        Remove(key);
        if (_nodes.Count == capacity) Remove(_newestFirst.Last!.Value.Key);
        _nodes[key] = _newestFirst.AddFirst(KeyValuePair.Create(key, value));
    }

    public bool TryGet(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        value = default;
        if (!_nodes.TryGetValue(key, out var node)) return false;

        _newestFirst.Remove(node);
        _newestFirst.AddFirst(node);
        value = node.Value.Value;
        return true;
    }

    public bool Remove(TKey key)
    {
        if (!_nodes.Remove(key, out var node)) return false;

        _newestFirst.Remove(node);
        return true;
    }
}
