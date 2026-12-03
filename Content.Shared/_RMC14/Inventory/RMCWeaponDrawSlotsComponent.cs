using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Inventory;

/// <summary>Dedicated weapon mounts on outer clothing for the secondary and tertiary holster keys.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RMCWeaponDrawSlotsComponent : Component
{
    [DataField(required: true)]
    public string Secondary = default!;

    [DataField(required: true)]
    public string Tertiary = default!;
}
