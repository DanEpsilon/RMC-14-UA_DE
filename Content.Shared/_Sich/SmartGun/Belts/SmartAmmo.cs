using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sich.SmartGun.Belts;

[Serializable, NetSerializable]
public enum SmartRound : byte
{
    Standard,
    Uranium,
    ArmorPiercing,
    Explosive,
    Incendiary,
    Expanding,
}

public sealed record SmartAmmo(string Label, string Name, Color Color, EntProtoId Cartridge)
{
    private static readonly SmartAmmo[] Types =
    [
        new("СТ", "Звичайний", Color.FromHex("#FFC000"), "CMCartridgeSmartGun10x30mm"),
        new("ЗУ", "Збіднений уран", Color.FromHex("#75BA51"), "RMCCartridgeSmartGun10x30mmirradiated"),
        new("ББ", "Бронебійний", Color.FromHex("#24252A"), "SichCartridgeSmartAP"),
        new("ВБ", "Бронебійно-фугасний (APHE)", Color.FromHex("#A19536"), "SichCartridgeSmartHE"),
        new("ЗП", "Запальний", Color.FromHex("#9D302F"), "SichCartridgeSmartIncendiary"),
        new("ЕК", "Експансивний", Color.FromHex("#45D8FF"), "SichCartridgeSmartExpanding"),
    ];

    public static SmartAmmo Get(SmartRound kind) => Types[(int) kind];
    public static int TypeCount => Types.Length;
}

[Serializable, NetSerializable]
public enum SmartAmmoVisual
{
    Mark,
    Tips,
    Attached,
    Next,
    MarkRgb,
}
