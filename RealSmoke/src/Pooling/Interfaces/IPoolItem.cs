namespace RealSmoke.Pooling.Interfaces;

public interface IPoolItem
{
    /// <summary>
    /// Logic for when the item is returned to the pool, for cleaning up state and preparing for reuse
    /// </summary>
    /// <remarks>You shouldn't need to call this unless making a custom pool implementation</remarks>
    public void OnReturnToPool()
    {
        //Optional
    }

    /// <summary>
    /// Logic for when the item is rented from the pool, for reinitializing state
    /// </summary>
    /// <remarks>You shouldn't need to call this unless making a custom pool implementation</remarks>
    public void OnRentFromPool()
    {
        //Optional
    }

    /// <summary>
    /// Logic to determine if the item is valid for pooling, should be used to cleanup items that are no longer usable (due to for instance being destroyed/despawned)
    /// </summary>
    /// <returns><see langword="true"/> if item is still valid, otherwise <see langword="false"/></returns>
    public bool IsPoolItemValid() => true;
}
