using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AlternatingMagazineFeedComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool NextSecondary;

    [DataField, AutoNetworkedField]
    public bool Split;

    [DataField, AutoNetworkedField]
    public EntProtoId? SplitActionId;

    [DataField, AutoNetworkedField]
    public EntityUid? SplitAction;
}

public sealed partial class ToggleSplitFeedEvent : InstantActionEvent;
