using Content.Server.Atmos.Rotting;
using Content.Shared._RMC14.Medical.Defibrillator;
using Content.Shared.Medical;
using Robust.Shared.Audio.Systems;
using Content.Server.Medical;
using Content.Server.PowerCell;
using Content.Shared.Actions;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory.Events;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.PowerCell.Components;
using Content.Shared.Traits.Assorted;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared._RMC14.Body;
using Content.Shared._Sich.SmartGun.Harness;
using Robust.Shared.Containers;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Server._Sich.SmartGun.Harness;

public sealed class SichPoweredHarnessSystem : EntitySystem
{
    [Dependency] private readonly PowerCellSystem _cells = default!;
    [Dependency] private readonly ClothingSpeedModifierSystem _clothing = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly SharedRMCBloodstreamSystem _blood = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedRMCDefibrillatorSystem _defibAudio = default!;
    [Dependency] private readonly DefibrillatorSystem _defib = default!;
    [Dependency] private readonly RottingSystem _rotting = default!;
    [Dependency] private readonly SharedGunSystem _guns = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private const string Epinephrine = "CMEpinephrine";
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        SubscribeLocalEvent<SichPoweredHarnessComponent, ContainerIsInsertingAttemptEvent>(OnInsertTank);
        SubscribeLocalEvent<SichPoweredHarnessComponent, GetItemActionsEvent>(OnActions);
        SubscribeLocalEvent<SichPoweredHarnessComponent, SichHarnessSalvoEvent>(OnSalvo);
        SubscribeLocalEvent<SichPoweredHarnessComponent, PowerCellChangedEvent>(OnCellChanged);
        SubscribeLocalEvent<SichPoweredHarnessComponent, SichHarnessStabilizeEvent>(OnStabilize);
        SubscribeLocalEvent<SichPoweredHarnessComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<SichPoweredHarnessComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<SichPoweredHarnessComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<SichPoweredHarnessComponent, ExaminedEvent>(OnExamine);
    }

    private void OnCellChanged(Entity<SichPoweredHarnessComponent> ent, ref PowerCellChangedEvent args)
    {
        RefreshSpeed(ent);
    }

    private void OnEquipped(Entity<SichPoweredHarnessComponent> ent, ref GotEquippedEvent args)
    {
        if (args.SlotFlags != SlotFlags.OUTERCLOTHING)
            return;

        _cells.SetDrawEnabled(ent.Owner, true);
        RefreshSpeed(ent, args.Equipee);
    }

    private void OnUnequipped(Entity<SichPoweredHarnessComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.SlotFlags == SlotFlags.OUTERCLOTHING)
        {
            _cells.SetDrawEnabled(ent.Owner, false);
            StopDefibCharge(ent);
            ent.Comp.NextRevival = null;
            RemComp<SichHarnessStrengthComponent>(args.Equipee);
        }
    }

    private void RefreshSpeed(Entity<SichPoweredHarnessComponent> ent, EntityUid? wearer = null)
    {
        var powered = _cells.HasDrawCharge(ent);
        if (wearer == null && TryComp<ClothingComponent>(ent, out var clothing) && clothing.InSlotFlag == SlotFlags.OUTERCLOTHING)
            wearer = Transform(ent).ParentUid;

        if (wearer is { } user)
        {
            if (powered)
            {
                var strength = EnsureComp<SichHarnessStrengthComponent>(user);
                var ready = _cells.TryGetBatteryFromSlot(ent, out var battery) &&
                            battery.CurrentCharge >= battery.MaxCharge * ent.Comp.StabilizationChargeFraction;
                if (strength.CanStabilize != ready)
                {
                    strength.CanStabilize = ready;
                    Dirty(user, strength);
                }
            }
            else
                RemComp<SichHarnessStrengthComponent>(user);
        }

        var speed = powered ? ent.Comp.PoweredSpeed : ent.Comp.UnpoweredSpeed;
        _clothing.SetSpeedModifiers(ent.Owner, speed, speed);
    }

    private void OnStabilize(Entity<SichPoweredHarnessComponent> ent, ref SichHarnessStabilizeEvent args)
    {
        args.Paid = _cells.TryGetBatteryFromSlot(ent, out var battery) &&
                    _cells.TryUseCharge(ent, battery.MaxCharge * ent.Comp.StabilizationChargeFraction);
    }

    private void OnActions(Entity<SichPoweredHarnessComponent> ent, ref GetItemActionsEvent args)
    {
        if (!args.InHands && _inventory.InSlotWithFlags((ent.Owner, null, null), SlotFlags.OUTERCLOTHING))
            args.AddAction(ref ent.Comp.SalvoAction, "SichActionHarnessSalvo");
    }

    private void OnSalvo(Entity<SichPoweredHarnessComponent> ent, ref SichHarnessSalvoEvent args)
    {
        var user = args.Performer;
        if (args.Handled || !_inventory.TryGetSlotEntity(user, "outerClothing", out var worn) || worn != ent.Owner)
            return;

        // Both sides must be loaded. Refilling an arbitrary empty port does not strand a round.
        var left = _slots.GetItemOrNull(ent, "salvo_l1") ?? _slots.GetItemOrNull(ent, "salvo_l2");
        var right = _slots.GetItemOrNull(ent, "salvo_r1") ?? _slots.GetItemOrNull(ent, "salvo_r2");
        if (left is not { } l || right is not { } r)
        {
            _popup.PopupEntity(Loc.GetString("sich-harness-no-pair"), user, user);
            return;
        }

        // Queued deletion still leaves the round in its port until the end of the tick.
        if (TerminatingOrDeleted(l) || TerminatingOrDeleted(r) || EntityManager.IsQueuedForDeletion(l) || EntityManager.IsQueuedForDeletion(r))
            return;

        if (SichHarnessEquipmentSystem.SalvoProjectile(MetaData(l).EntityPrototype?.ID) is not { } leftProjectile ||
            SichHarnessEquipmentSystem.SalvoProjectile(MetaData(r).EntityPrototype?.ID) is not { } rightProjectile)
            return;

        var facing = _transform.GetWorldRotation(user);
        Launch(ent, user, l, leftProjectile, facing + Angle.FromDegrees(45));
        Launch(ent, user, r, rightProjectile, facing - Angle.FromDegrees(45));
        _audio.PlayPvs(ent.Comp.SalvoSound, user);
        args.Handled = true;
    }

    private void Launch(EntityUid harness, EntityUid user, EntityUid round, string projectileId, Angle angle)
    {
        var projectile = Spawn(projectileId, _transform.GetMapCoordinates(user));
        QueueDel(round);
        _guns.ShootProjectile(projectile, angle.ToWorldVec(), Vector2.Zero, harness, user, speed: 8f);
    }

    private void OnInsertTank(Entity<SichPoweredHarnessComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == "epi_tank" && _solutions.TryGetSolution(args.EntityUid, "beaker", out _, out var mix) &&
            mix.Volume != mix.GetTotalPrototypeQuantity(Epinephrine))
            args.Cancel();
    }

    private void TryRevive(Entity<SichPoweredHarnessComponent> ent, EntityUid wearer, TimeSpan now)
    {
        if (!TryComp<DefibrillatorComponent>(ent, out var defib))
            return;

        ent.Comp.NextRevival ??= now + ent.Comp.RevivalInterval;
        if (now < ent.Comp.NextRevival - defib.DoAfterDuration)
            return;

        if (_rotting.IsRotten(wearer) || HasComp<UnrevivableComponent>(wearer) ||
            !_defib.CanZap(ent.Owner, wearer) || _slots.GetItemOrNull(ent, "epi_tank") is not { } tank ||
            !_solutions.TryGetSolution(tank, "beaker", out var reservoir, out var mix) ||
            mix.Volume < 1 || mix.Volume != mix.GetTotalPrototypeQuantity(Epinephrine) ||
            !_blood.TryGetChemicalSolution(wearer, out var chemicals, out var blood) || blood.AvailableVolume < 1)
        {
            StopDefibCharge(ent);
            return;
        }

        if (!ent.Comp.ChargingDefib)
        {
            _defibAudio.StartChargingAudio((ent.Owner, defib), wearer);
            ent.Comp.ChargingDefib = true;
            ent.Comp.NextRevival = now + defib.DoAfterDuration;
            return;
        }

        if (now < ent.Comp.NextRevival)
            return;

        StopDefibCharge(ent);
        ent.Comp.NextRevival = now + ent.Comp.RevivalInterval;
        _defib.Zap(ent.Owner, wearer, wearer, onDischarge: () =>
        {
            var dose = _solutions.SplitSolution(reservoir.Value, 1);
            _solutions.ForceAddSolution(chemicals, dose);
        });
    }

    private void StopDefibCharge(Entity<SichPoweredHarnessComponent> ent)
    {
        if (!ent.Comp.ChargingDefib)
            return;

        ent.Comp.ChargingDefib = false;
        if (TryComp<DefibrillatorComponent>(ent, out var defib))
            _defibAudio.StopChargingAudio((ent.Owner, defib));
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<SichPoweredHarnessComponent, ClothingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var harness, out var clothing, out var xform))
        {
            if (clothing.InSlotFlag != SlotFlags.OUTERCLOTHING)
                continue;

            if (_mobs.IsDead(xform.ParentUid))
            {
                TryRevive((uid, harness), xform.ParentUid, now);
                continue;
            }

            StopDefibCharge((uid, harness));
            harness.NextRevival = null;
            if (harness.Dose > 0 && now >= harness.NextInjection &&
                TryInject((uid, harness), xform.ParentUid))
                harness.NextInjection = now + harness.InjectionInterval;
        }
    }

    private bool TryInject(Entity<SichPoweredHarnessComponent> ent, EntityUid wearer)
    {
        if (!TryComp<DamageableComponent>(wearer, out var damage) || damage.TotalDamage <= 0 || _mobs.IsDead(wearer) ||
            _slots.GetItemOrNull(ent, "pressurized_reagent_canister") is not { } canister ||
            !_solutions.TryGetSolution(canister, "beaker", out var reservoir, out var mix) || mix.Volume <= 0 ||
            !_blood.TryGetChemicalSolution(wearer, out var chemicals, out var bloodstream))
            return false;

        // Only chemicals represented in the current canister count towards its maintenance level.
        var missing = FixedPoint2.New(ent.Comp.TargetVolume);
        foreach (var reagent in mix.Contents)
        {
            if (reagent.Reagent.Prototype != Epinephrine)
                missing -= bloodstream.GetReagentQuantity(reagent.Reagent);
        }

        var amount = FixedPoint2.Min(missing, ent.Comp.Dose, mix.Volume - mix.GetTotalPrototypeQuantity(Epinephrine), bloodstream.AvailableVolume);
        if (amount <= 0 || !_cells.TryUseCharge(ent, ent.Comp.InjectionCharge))
            return false;

        var dose = _solutions.SplitSolutionWithout(reservoir.Value, amount, Epinephrine);
        _solutions.ForceAddSolution(chemicals, dose);
        return true;
    }

    private void OnVerbs(Entity<SichPoweredHarnessComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var doseCategory = new VerbCategory("sich-harness-dose", null);
        foreach (var dose in new[] { 0, 1, 3, 5 })
        {
            args.Verbs.Add(new Verb
            {
                Text = dose == 0 ? Loc.GetString("sich-harness-off") : Loc.GetString("sich-harness-units", ("amount", dose)),
                Category = doseCategory,
                Disabled = ent.Comp.Dose == dose,
                Act = () => ent.Comp.Dose = dose,
            });
        }

        var levelCategory = new VerbCategory("sich-harness-level", null);
        foreach (var level in new[] { 5, 10, 15 })
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("sich-harness-units", ("amount", level)),
                Category = levelCategory,
                Disabled = ent.Comp.TargetVolume == level,
                Act = () => ent.Comp.TargetVolume = level,
            });
        }
    }

    private void OnExamine(Entity<SichPoweredHarnessComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushText(ent.Comp.Dose == 0 ? Loc.GetString("sich-harness-disabled") :
                Loc.GetString("sich-harness-settings", ("dose", ent.Comp.Dose), ("level", ent.Comp.TargetVolume)));
    }
}
