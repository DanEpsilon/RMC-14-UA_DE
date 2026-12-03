using Content.Client.UserInterface.Systems.Hands;
using Content.Shared._Sich.SmartGun.Belts;
using Robust.Client.UserInterface;

namespace Content.Client._Sich.SmartGun.Belts;

public sealed class BeltLoaderBui(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    [Dependency] private readonly IUserInterfaceManager _ui = default!;
    private BeltLoaderPanel? _panel;

    protected override void Open()
    {
        base.Open();
        _panel = this.CreateDisposableControl<BeltLoaderPanel>();
        var hands = _ui.GetUIController<HandsUIController>();
        _panel.FindHand = () => hands.GetHeldItemButton(Owner);
        _panel.OnClose = Close;
        _panel.OnApply = (slot, preset) => SendMessage(new ApplyBeltPresetMessage(slot, preset));
        _ui.WindowRoot.AddChild(_panel);
        if (State is BeltCycleState state)
            _panel.Load(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is BeltCycleState presets)
            _panel?.Load(presets);
    }
}
