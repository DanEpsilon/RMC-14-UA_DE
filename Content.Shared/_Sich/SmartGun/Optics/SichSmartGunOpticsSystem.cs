using Content.Shared.Actions;
using Content.Shared.Camera;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Systems;

namespace Content.Shared._Sich.SmartGun.Optics;

public sealed class SichSmartGunOpticsSystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedContentEyeSystem _eye = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SichSmartGunOpticsComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<SichSmartGunOpticsComponent, SichSmartGunOpticsActionEvent>(OnToggleOptics);
        SubscribeLocalEvent<SichSmartGunOpticsComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<SichSmartGunOpticsComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<InventoryComponent, GetEyePvsScaleEvent>(OnGetPvsScale);
    }

    private void OnGetActions(Entity<SichSmartGunOpticsComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.InHands || !_inventory.InSlotWithFlags((ent, null, null), ent.Comp.Slots))
            return;

        args.AddAction(ref ent.Comp.Action, ent.Comp.ActionId);
        Dirty(ent);
    }

    private void OnToggleOptics(Entity<SichSmartGunOpticsComponent> ent, ref SichSmartGunOpticsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        ent.Comp.Enabled = !ent.Comp.Enabled;
        Dirty(ent);

        _actions.SetToggled(ent.Comp.Action, ent.Comp.Enabled);
        _eye.UpdatePvsScale(args.Performer);
    }

    private void OnEquipped(Entity<SichSmartGunOpticsComponent> ent, ref GotEquippedEvent args)
    {
        if (args.SlotFlags != ent.Comp.Slots)
            return;

        _eye.UpdatePvsScale(args.Equipee);
    }

    private void OnUnequipped(Entity<SichSmartGunOpticsComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.SlotFlags != ent.Comp.Slots)
            return;

        ent.Comp.Enabled = false;
        Dirty(ent);

        _actions.SetToggled(ent.Comp.Action, false);
        _eye.UpdatePvsScale(args.Equipee);
    }

    private void OnGetPvsScale(Entity<InventoryComponent> ent, ref GetEyePvsScaleEvent args)
    {
        if (_inventory.TryGetSlotEntity(ent.Owner, "eyes", out var visor, ent.Comp) &&
            TryComp(visor, out SichSmartGunOpticsComponent? optics) && optics.Enabled)
            args.Scale += optics.PvsIncrease;
    }
}
