using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Tackle;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(TackleSystem))]
public sealed partial class RMCTackleResistanceComponent : Component
{
    [DataField, AutoNetworkedField]
    public float ChanceMultiplier = 1f;

    [DataField, AutoNetworkedField]
    public float StunMultiplier = 1f;
}
