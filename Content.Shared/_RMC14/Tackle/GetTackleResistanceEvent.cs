using Content.Shared.Inventory;

namespace Content.Shared._RMC14.Tackle;

[ByRefEvent]
public record struct GetTackleResistanceEvent(
    SlotFlags TargetSlots,
    float ChanceMultiplier = 1f,
    float StunMultiplier = 1f
) : IInventoryRelayEvent;
