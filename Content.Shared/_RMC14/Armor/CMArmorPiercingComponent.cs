using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Armor;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(CMArmorSystem))]
public sealed partial class CMArmorPiercingComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Amount;

    /// <summary>Multiplier for piercing damage when a bullet fully penetrates positive armor.</summary>
    [DataField, AutoNetworkedField]
    public float PenetrationDamageMultiplier = 1f;
}
