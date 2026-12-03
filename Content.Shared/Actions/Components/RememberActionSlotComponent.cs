using Robust.Shared.GameStates;

namespace Content.Shared.Actions.Components;

/// <summary>Remembers this item's hotbar position on the local client between grants.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RememberActionSlotComponent : Component
{
    // Local UI state. Another character can have a different layout for the same item.
    public (EntityUid Player, int Slot)? LastAssignment;
}
