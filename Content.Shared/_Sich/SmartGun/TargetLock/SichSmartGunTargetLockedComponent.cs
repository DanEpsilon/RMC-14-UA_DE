using Robust.Shared.GameStates;

namespace Content.Shared._Sich.SmartGun.TargetLock;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SichSmartGunTargetLockedComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<EntityUid> LockedBy = new();
}
