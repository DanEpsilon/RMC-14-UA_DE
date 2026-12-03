using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sich.SmartGun.TargetLock;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SichSmartGunTargetLockComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId ActionId = "SichActionSmartGunTargetLock";

    [DataField, AutoNetworkedField]
    public EntityUid? Action;

    [DataField, AutoNetworkedField]
    public bool Activated;

    [DataField, AutoNetworkedField]
    public EntProtoId DynamicActionId = "SichActionSmartGunDynamicLock";

    [DataField, AutoNetworkedField]
    public EntityUid? DynamicAction;

    [DataField, AutoNetworkedField]
    public bool DynamicEnabled;

    [DataField, AutoNetworkedField]
    public bool HardLocked;

    [DataField, AutoNetworkedField]
    public Vector2 DynamicArea = new(4, 3);

    public TimeSpan NextScan;
    public TimeSpan SoftLockExpires;

    [DataField, AutoNetworkedField]
    public EntityUid? Target;

    [DataField, AutoNetworkedField]
    public EntityUid? User;

    [DataField, AutoNetworkedField]
    public float Range = 15f;

    [DataField, AutoNetworkedField]
    public float LeadSeconds = 0.1f;

    [DataField, AutoNetworkedField]
    public SoundSpecifier LockSound = new SoundPathSpecifier("/Audio/_Sich/Weapons/SmartGun/target_locked.ogg");

    [DataField, AutoNetworkedField]
    public SoundSpecifier UnlockSound = new SoundPathSpecifier("/Audio/_RMC14/Machines/click.ogg");
}
