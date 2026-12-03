using Robust.Shared.GameStates;

namespace Content.Shared.Interaction.Components;

/// <summary>Face a moving entity until the source releases control.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FacingTargetComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Target;

    [DataField, AutoNetworkedField]
    public EntityUid Source;
}
