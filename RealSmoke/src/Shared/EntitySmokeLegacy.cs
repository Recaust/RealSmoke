using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace RealSmoke;

// Smoke was an entity before 2.0. Worlds saved by those versions still hold them in their chunks,
// and an unregistered class makes the server log an error per entity while discarding it.
public class EntitySmokeLegacy : Entity
{
    public const string ClassName = "EntitySmoke";

    public override bool StoreWithChunk => false;
    public override bool ShouldDespawn => true;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        base.Initialize(properties, api, InChunkIndex3d);
        DespawnReason = new EntityDespawnData { Reason = EnumDespawnReason.Removed };
    }

    public override void OnGameTick(float dt)
    {
    }
}
