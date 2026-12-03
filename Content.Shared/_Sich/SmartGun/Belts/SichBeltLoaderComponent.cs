using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sich.SmartGun.Belts;

[RegisterComponent, NetworkedComponent]
public sealed partial class SichBeltLoaderComponent : Component
{
    public const int MaxCycle = 12;

    public const int PresetCount = 3;
    public const int MaxNameLength = 24;

    [DataField]
    public Dictionary<int, BeltPreset> Presets = new();

    [DataField]
    public int ActiveSlot;

    // Existing loaders may only have a cycle saved on the item.
    [DataField("cycle")]
    private List<SmartRound> _originalCycle = new() { SmartRound.Standard };

    public BeltPreset GetPreset(int slot) => Presets.TryGetValue(slot, out var preset)
        ? preset
        : new BeltPreset { Name = $"Стрічка {slot + 1}", Cycle = slot == 0 ? _originalCycle.ToArray() : [SmartRound.Standard] };
}

[RegisterComponent, NetworkedComponent]
public sealed partial class SichSmartAmmoMarkComponent : Component
{
    [DataField]
    public SmartRound Kind;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class SichExpandingRoundComponent : Component
{
    [DataField]
    public float SpeedChange = 1.5f;
}

[Serializable, NetSerializable]
public enum BeltLoaderUiKey { Key }

[Serializable, NetSerializable, DataDefinition]
public sealed partial class BeltPreset
{
    [DataField] public string Name = "";
    [DataField] public SmartRound[] Cycle = [];
    // -1 uses RMC's native marking, otherwise 24-bit RGB.
    [DataField] public int MarkRgb = -1;
}

[Serializable, NetSerializable]
public sealed class ApplyBeltPresetMessage(int slot, BeltPreset preset) : BoundUserInterfaceMessage
{
    public readonly int Slot = slot;
    public readonly BeltPreset Preset = preset;
}

[Serializable, NetSerializable]
public sealed class BeltCycleState(int activeSlot, BeltPreset[] presets) : BoundUserInterfaceState
{
    public readonly int ActiveSlot = activeSlot;
    public readonly BeltPreset[] Presets = presets;
}
