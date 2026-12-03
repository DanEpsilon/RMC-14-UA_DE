using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Weapons.Ranged.Ammo.BulletBox;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared._Sich.SmartGun.Belts;

public sealed class SichBeltSystem : EntitySystem
{
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly BulletBoxSystem _boxes = default!;
    [Dependency] private readonly SharedGunSystem _guns = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedDoAfterSystem _delay = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SichBeltLoaderComponent, AfterActivatableUIOpenEvent>(OnOpen);
        Subs.BuiEvents<SichBeltLoaderComponent>(BeltLoaderUiKey.Key,
            subs => subs.Event<ApplyBeltPresetMessage>(OnApply));
        SubscribeLocalEvent<SichBeltMagazineComponent, ContainerIsInsertingAttemptEvent>(OnAttachAttempt);
        SubscribeLocalEvent<SichBeltMagazineComponent, ContainerGettingInsertedAttemptEvent>(OnInsertMagazine);
        SubscribeLocalEvent<SichBeltMagazineComponent, EntInsertedIntoContainerMessage>(OnAttached);
        SubscribeLocalEvent<SichBeltMagazineComponent, EntRemovedFromContainerMessage>(OnDetached);
        SubscribeLocalEvent<SichBeltMagazineComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<SichBeltMagazineComponent, GetAmmoCountEvent>(OnCount);
        SubscribeLocalEvent<SichBeltMagazineComponent, TakeAmmoEvent>(OnTake);
        SubscribeLocalEvent<SichBeltMagazineComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<SichSmartAmmoMarkComponent, GetVerbsEvent<AlternativeVerb>>(OnReturnVerb);
        SubscribeLocalEvent<SichSmartAmmoMarkComponent, InteractUsingEvent>(OnUseBox);
        SubscribeLocalEvent<SichBeltMagazineComponent, GetVerbsEvent<Verb>>(OnGetUnloadVerb);
        SubscribeLocalEvent<SichBeltMagazineComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<SichBeltMagazineComponent, InteractUsingEvent>(OnInsertCartridge);
        SubscribeLocalEvent<SichBeltMagazineComponent, FillSmartBeltEvent>(OnFill);
        SubscribeLocalEvent<SichExpandingRoundComponent, ProjectileHitEvent>(OnExpandingHit);
    }

    private void OnOpen(Entity<SichBeltLoaderComponent> ent, ref AfterActivatableUIOpenEvent args) => UpdateUi(ent);

    private void UpdateUi(Entity<SichBeltLoaderComponent> ent)
    {
        if (_net.IsServer)
            _ui.SetUiState(ent.Owner, BeltLoaderUiKey.Key, new BeltCycleState(ent.Comp.ActiveSlot,
                Enumerable.Range(0, SichBeltLoaderComponent.PresetCount).Select(ent.Comp.GetPreset).ToArray()));
    }

    private void OnApply(Entity<SichBeltLoaderComponent> ent, ref ApplyBeltPresetMessage msg)
    {
        var preset = msg.Preset;
        if (!_net.IsServer || !_hands.IsHolding(msg.Actor, ent.Owner) ||
            (uint) msg.Slot >= SichBeltLoaderComponent.PresetCount ||
            preset?.Cycle is not { Length: > 0 and <= SichBeltLoaderComponent.MaxCycle } ||
            preset.Name is not { Length: > 0 and <= SichBeltLoaderComponent.MaxNameLength } ||
            string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Any(char.IsControl) ||
            preset.MarkRgb is < -1 or > 0xFFFFFF || !preset.Cycle.All(k => Enum.IsDefined(k)))
            return;

        ent.Comp.Presets[msg.Slot] = preset;
        ent.Comp.ActiveSlot = msg.Slot;
        UpdateUi(ent);
    }

    private EntityUid? Loader(EntityUid mag) => _slots.GetItemOrNull(mag, SichBeltMagazineComponent.LoaderSlot);

    private void OnAttachAttempt(Entity<SichBeltMagazineComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == SichBeltMagazineComponent.LoaderSlot &&
            (ent.Comp.Count != 0 || !TryComp(args.EntityUid, out SichBeltLoaderComponent? loader) ||
             _net.IsServer && loader.GetPreset(loader.ActiveSlot).Cycle.Length == 0))
            args.Cancel();
    }

    private void OnInsertMagazine(Entity<SichBeltMagazineComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (Loader(ent) != null && args.Container.ID is "gun_magazine" or "gun_magazine_secondary")
            args.Cancel();
    }

    private void OnAttached(Entity<SichBeltMagazineComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (_net.IsServer && args.Container.ID == SichBeltMagazineComponent.LoaderSlot &&
            TryComp(args.Entity, out SichBeltLoaderComponent? loader))
        {
            _appearance.SetData(ent, SmartAmmoVisual.Attached, true);
            var preset = loader.GetPreset(loader.ActiveSlot);
            ent.Comp.Cycle = preset.Cycle.ToArray();
            ent.Comp.MarkRgb = preset.MarkRgb;
            ent.Comp.Cursor = 0;
            Dirty(ent);
        }
    }

    private void OnDetached(Entity<SichBeltMagazineComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_net.IsServer && args.Container.ID == SichBeltMagazineComponent.LoaderSlot)
            _appearance.SetData(ent, SmartAmmoVisual.Attached, false);
    }

    private void OnUseBox(Entity<SichSmartAmmoMarkComponent> box, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp(box, out BulletBoxComponent? supply))
            return;
        if (!TryComp(args.Used, out SichBeltMagazineComponent? mag))
        {
            if (supply.CartridgeType is not { } type || MetaData(args.Used).EntityPrototype?.ID != type.Id ||
                !TryComp<CartridgeAmmoComponent>(args.Used, out var cartridge) || cartridge.Spent)
                return;
            args.Handled = true;
            if (supply.Amount >= supply.Max)
            {
                _popup.PopupClient(Loc.GetString("rmc-bullet-box-box-full"), box, args.User);
                return;
            }
            if (_net.IsServer && !EntityManager.IsQueuedForDeletion(args.Used) && _boxes.TryAdd((box, supply), 1))
                QueueDel(args.Used);
            return;
        }

        args.Handled = true;
        if (Loader(args.Used) is not { } loader)
        {
            _popup.PopupClient("Спершу приєднайте машинку до порожнього барабана.", args.User, args.User);
            return;
        }
        if (supply.Amount == 0 || mag.FreeSlots(box.Comp.Kind) <= 0)
        {
            _popup.PopupClient("Коробка порожня або для цих набоїв немає вільних місць у циклі.", args.User, args.User);
            return;
        }

        StartTransfer(args.User, args.Used, (box, supply), GetNetEntity(loader));
    }

    private void OnGetUnloadVerb(Entity<SichBeltMagazineComponent> drum, ref GetVerbsEvent<Verb> args)
    {
        if (args.Target != drum.Owner)
            return;

        var user = args.User;
        _guns.AddUnloadVerb(args, drum.Comp.NextSlot() < 0, () => Unload(drum, user));
    }

    private void OnUseInHand(Entity<SichBeltMagazineComponent> drum, ref UseInHandEvent args)
    {
        // With the loader mounted, use-in-hand detaches it through ItemSlots.
        if (args.Handled || Loader(drum) != null || !_hands.IsHolding(args.User, drum.Owner))
            return;

        args.Handled = true;
        Unload(drum, args.User);
    }

    private void Unload(Entity<SichBeltMagazineComponent> drum, EntityUid user)
    {
        var slot = drum.Comp.NextSlot();
        _popup.PopupClient(Loc.GetString(slot < 0 ? "gun-ballistic-cycled-empty" : "gun-ballistic-cycled"), drum, user);
        if (!_net.IsServer || slot < 0)
            return;

        var cartridge = TakeSlot(drum, slot, Transform(user).Coordinates);
        if (!_hands.TryPickupAnyHand(user, cartridge))
            _guns.EjectCartridge(cartridge);
        Refresh(drum);
    }

    private void OnInsertCartridge(Entity<SichBeltMagazineComponent> drum, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<CartridgeAmmoComponent>(args.Used, out var cartridge) ||
            !TryComp<SichSmartAmmoMarkComponent>(args.Used, out var mark) ||
            MetaData(args.Used).EntityPrototype?.ID != SmartAmmo.Get(mark.Kind).Cartridge.Id)
            return;

        args.Handled = true;
        if (cartridge.Spent || drum.Comp.FreeSlots(mark.Kind) <= 0)
        {
            var reason = cartridge.Spent ? "Це стріляна гільза." : "У циклі немає вільного місця для цього типу.";
            _popup.PopupClient(reason, drum, args.User);
            return;
        }

        if (!_net.IsServer || EntityManager.IsQueuedForDeletion(args.Used))
            return;

        QueueDel(args.Used);
        // Seat a matching round back into the slot immediately before the feed head.
        var previous = (drum.Comp.Cursor + drum.Comp.Cycle.Length - 1) % drum.Comp.Cycle.Length;
        if (drum.Comp.Cycle[previous] == mark.Kind)
            drum.Comp.Cursor = previous;
        drum.Comp.Remaining[(int) mark.Kind]++;
        Refresh(drum);
    }

    private void OnReturnVerb(Entity<SichSmartAmmoMarkComponent> box, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Using is not { } drum ||
            !TryComp(box, out BulletBoxComponent? supply) || !TryComp<SichBeltMagazineComponent>(drum, out var mag))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("rmc-bullet-box-transferto"),
            Disabled = supply.Amount >= supply.Max || mag.Remaining[(int) box.Comp.Kind] == 0,
            Act = () => StartTransfer(user, drum, (box, supply), null),
        });
    }

    private void StartTransfer(EntityUid user, EntityUid drum, Entity<BulletBoxComponent> box, NetEntity? loader)
    {
        var ev = new FillSmartBeltEvent(loader);
        _delay.TryStartDoAfter(new DoAfterArgs(EntityManager, user, box.Comp.Delay, ev, drum, box.Owner, drum)
        {
            BreakOnMove = true,
            BreakOnDropItem = true,
            NeedHand = true,
        });
    }

    private void OnFill(Entity<SichBeltMagazineComponent> ent, ref FillSmartBeltEvent args)
    {
        if (args.Cancelled || args.Handled || !_net.IsServer || args.Target is not { } box ||
            !_hands.IsHolding(args.User, ent.Owner) ||
            !TryComp(box, out SichSmartAmmoMarkComponent? mark) || !TryComp(box, out BulletBoxComponent? supply))
            return;

        var index = (int) mark.Kind;
        if (args.Loader is { } expected)
        {
            if (!TryGetEntity(expected, out var loader) || Loader(ent) != loader)
                return;
            var amount = Math.Min(supply.Amount, ent.Comp.FreeSlots(mark.Kind));
            if (!_boxes.TryConsume((box, supply), amount))
                return;
            ent.Comp.Remaining[index] += amount;
        }
        else
        {
            var amount = Math.Min(supply.Max - supply.Amount, ent.Comp.Remaining[index]);
            if (!_boxes.TryAdd((box, supply), amount))
                return;
            ent.Comp.Remaining[index] -= amount;
        }

        args.Handled = true;
        Refresh(ent);
    }

    private void OnInit(Entity<SichBeltMagazineComponent> ent, ref MapInitEvent args) => Refresh(ent);

    private void OnCount(Entity<SichBeltMagazineComponent> ent, ref GetAmmoCountEvent args)
    {
        args.Count = ent.Comp.Count;
        args.Capacity = ent.Comp.Capacity;
    }

    private void OnTake(Entity<SichBeltMagazineComponent> ent, ref TakeAmmoEvent args)
    {
        if (Loader(ent) != null)
            return;

        for (var i = 0; i < args.Shots; i++)
        {
            var slot = ent.Comp.NextSlot();
            if (slot < 0)
                break;

            var round = TakeSlot(ent, slot, args.Coordinates);
            args.Ammo.Add((round, _guns.EnsureShootable(round)));
        }
        Refresh(ent);
    }

    private EntityUid TakeSlot(Entity<SichBeltMagazineComponent> drum, int slot, EntityCoordinates coordinates)
    {
        var kind = drum.Comp.Cycle[slot];
        var round = Spawn(SmartAmmo.Get(kind).Cartridge, coordinates);
        drum.Comp.Remaining[(int) kind]--;
        drum.Comp.Cursor = (slot + 1) % drum.Comp.Cycle.Length;
        return round;
    }

    private void Refresh(Entity<SichBeltMagazineComponent> ent)
    {
        var slot = ent.Comp.NextSlot();
        _appearance.SetData(ent, SmartAmmoVisual.Next, slot < 0 ? -1 : (int) ent.Comp.Cycle[slot]);
        // The chosen mark survives standard slots in a mix, until only standard rounds remain.
        var special = ent.Comp.Count > ent.Comp.Remaining[(int) SmartRound.Standard];
        _appearance.SetData(ent, SmartAmmoVisual.MarkRgb, special ? ent.Comp.MarkRgb : -1);
        _appearance.SetData(ent, AmmoVisuals.AmmoCount, ent.Comp.Count);
        _appearance.SetData(ent, AmmoVisuals.AmmoMax, ent.Comp.Capacity);
        Dirty(ent);
    }

    private void OnExamine(Entity<SichBeltMagazineComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        var cycle = string.Join(" → ", ent.Comp.Cycle.Select(k => SmartAmmo.Get(k).Label));
        var stock = string.Join(", ", Enum.GetValues<SmartRound>().Where(k => ent.Comp.Remaining[(int) k] > 0)
            .Select(k => $"{SmartAmmo.Get(k).Label} ×{ent.Comp.Remaining[(int) k]}"));
        args.PushText($"Споряджено {ent.Comp.Count}/{ent.Comp.Capacity}. {stock}");
        if (cycle.Length > 0)
            args.PushText($"Цикл: {cycle}.");
        var slot = ent.Comp.NextSlot();
        if (slot >= 0)
            args.PushText($"Наступний набій: {SmartAmmo.Get(ent.Comp.Cycle[slot]).Name}.");
    }

    private void OnExpandingHit(Entity<SichExpandingRoundComponent> ent, ref ProjectileHitEvent args)
    {
        if (!_net.IsServer || !HasComp<XenoComponent>(args.Target) || !TryComp(args.Target, out PhysicsComponent? body) ||
            !TryComp(ent, out PhysicsComponent? shot) || shot.LinearVelocity.LengthSquared() < 0.001f)
            return;

        var velocity = body.LinearVelocity;
        var speed = velocity.Length();
        if (speed < 0.05f)
            return;

        var direction = velocity / speed;
        var alignment = Vector2.Dot(direction, Vector2.Normalize(shot.LinearVelocity));
        var change = Math.Clamp(alignment * ent.Comp.SpeedChange, -speed, ent.Comp.SpeedChange);
        _physics.SetLinearVelocity(args.Target, velocity + direction * change, body: body);
    }
}

[Serializable, NetSerializable]
public sealed partial class FillSmartBeltEvent : SimpleDoAfterEvent
{
    public readonly NetEntity? Loader;

    public FillSmartBeltEvent(NetEntity? loader)
    {
        Loader = loader;
    }
}
