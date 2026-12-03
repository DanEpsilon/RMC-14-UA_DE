using Content.Shared.Inventory;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sich.SmartGun.Optics;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SichSmartGunOpticsSystem))]
public sealed partial class SichSmartGunOpticsComponent : Component, IClothingSlots
{
    [DataField, AutoNetworkedField]
    public EntProtoId ActionId = "SichActionToggleM52Optics";

    [DataField, AutoNetworkedField]
    public EntityUid? Action;

    [DataField, AutoNetworkedField]
    public bool Enabled;

    [DataField, AutoNetworkedField]
    public SlotFlags Slots { get; set; } = SlotFlags.EYES;

    [DataField, AutoNetworkedField]
    public float ExtraViewTiles = 3f;

    [DataField, AutoNetworkedField]
    public float PvsIncrease = 0.6f;
}
