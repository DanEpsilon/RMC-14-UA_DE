using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;

namespace Content.Shared.Weapons.Ranged;

/// <summary>
/// Wrapper around a magazine (handled via ItemSlot). Passes all AmmoProvider logic onto it.
/// </summary>
[RegisterComponent, Virtual]
[Access(typeof(SharedGunSystem))]
public partial class MagazineAmmoProviderComponent : AmmoProviderComponent
{
    [ViewVariables(VVAccess.ReadWrite), DataField("soundAutoEject")]
    public SoundSpecifier? SoundAutoEject = new SoundPathSpecifier("/Audio/Weapons/Guns/EmptyAlarm/smg_empty_alarm.ogg");

    /// <summary>
    /// Optional second magazine slot. When set, ammo is drawn from both magazines as evenly as possible.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    public string? SecondaryMagazineSlot;

    /// <summary>
    /// Fire-rate multiplier applied while both magazines contain ammunition.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float SecondaryMagazineFireRateMultiplier = 1f;

    /// <summary>
    /// Should the magazine automatically eject when empty.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField("autoEject")]
    public bool AutoEject = false;
}
