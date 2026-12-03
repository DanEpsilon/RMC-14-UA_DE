using Content.Shared.Actions;
using Content.Shared.CombatMode;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Shared._Sich.SmartGun.TargetLock;

public abstract class SharedSichSmartGunTargetLockSystem : EntitySystem
{
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] protected readonly SharedGunSystem Guns = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedCombatModeSystem _combat = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] protected readonly IGameTiming Timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SichSmartGunTargetLockComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<SichSmartGunTargetLockComponent, SichSmartGunTargetLockActionEvent>(OnToggleAction);
        SubscribeLocalEvent<SichSmartGunTargetLockComponent, SichSmartGunDynamicLockActionEvent>(OnDynamicAction);
        SubscribeLocalEvent<SichSmartGunTargetLockComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<SichSmartGunTargetLockComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Target is not { } target)
                continue;

            if ((!comp.HardLocked && Timing.CurTime >= comp.SoftLockExpires) ||
                comp.User is not { } user || GetLockFailure((uid, comp), user, target) != null)
            {
                ClearTarget((uid, comp));
                continue;
            }

            SetFacing(uid, user, target);
        }
    }

    protected void TargetLockRequested(NetEntity netGun, EntityUid user, NetEntity? netTarget)
    {
        if (!_net.IsServer)
            return;

        if (!TryGetEntity(netGun, out var gunId) || !_hands.IsHolding(user, gunId.Value))
            return;

        var gun = gunId.Value;
        if (!TryComp(gun, out SichSmartGunTargetLockComponent? comp))
            return;

        if (!comp.Activated && !comp.DynamicEnabled && !comp.HardLocked)
            return;

        if (netTarget == null)
        {
            if (comp.HardLocked)
                ClearTarget((gun, comp), user);
            return;
        }

        if (comp.HardLocked || !TryGetEntity(netTarget, out var target))
            return;

        if (GetLockFailure((gun, comp), user, target.Value) is { } reason)
        {
            _popup.PopupClient(reason, user, user, PopupType.SmallCaution);
            return;
        }

        SetTarget((gun, comp), user, target.Value, true);
    }

    private void OnGetActions(Entity<SichSmartGunTargetLockComponent> ent, ref GetItemActionsEvent args)
    {
        args.AddAction(ref ent.Comp.Action, ent.Comp.ActionId);
        args.AddAction(ref ent.Comp.DynamicAction, ent.Comp.DynamicActionId);
        Dirty(ent);
    }

    private void OnToggleAction(Entity<SichSmartGunTargetLockComponent> ent, ref SichSmartGunTargetLockActionEvent args)
    {
        if (args.Handled)
            return;

        ent.Comp.Activated = !ent.Comp.Activated;
        if (!ent.Comp.Activated && ent.Comp.HardLocked)
            ClearTarget(ent, args.Performer);

        Dirty(ent);
        _actions.SetToggled(ent.Comp.Action, ent.Comp.Activated);
        args.Handled = true;
    }

    private void OnDynamicAction(Entity<SichSmartGunTargetLockComponent> ent, ref SichSmartGunDynamicLockActionEvent args)
    {
        if (args.Handled)
            return;

        ent.Comp.DynamicEnabled = !ent.Comp.DynamicEnabled;
        if (!ent.Comp.DynamicEnabled && !ent.Comp.HardLocked && ent.Comp.Target != null)
            ClearTarget(ent, playSound: false);

        _actions.SetToggled(ent.Comp.DynamicAction, ent.Comp.DynamicEnabled);
        Dirty(ent);
        args.Handled = true;
    }

    // Sample the target once per shot. The projectile keeps its normal trajectory.
    public bool TryGetAimPoint(EntityUid gun, EntityUid user, out MapCoordinates aim)
    {
        aim = default;
        if (!TryComp(gun, out SichSmartGunTargetLockComponent? comp) ||
            comp.User != user || comp.Target is not { } target || GetLockFailure((gun, comp), user, target) != null)
            return false;

        aim = _transform.GetMapCoordinates(target);
        if (TryComp(target, out PhysicsComponent? body))
            aim = aim.Offset(body.LinearVelocity * comp.LeadSeconds);

        return true;
    }

    private void OnShutdown(Entity<SichSmartGunTargetLockComponent> ent, ref ComponentShutdown args)
    {
        ClearTarget(ent);
    }

    protected string? GetLockFailure(Entity<SichSmartGunTargetLockComponent> ent, EntityUid user, EntityUid target)
    {
        if (target == user || target == ent.Owner || TerminatingOrDeleted(target) ||
            !TryComp(target, out TransformComponent? targetXform) || targetXform.MapUid == null ||
            !TryComp(target, out MobStateComponent? mob) || _mobs.IsDead(target, mob))
            return "Ціль непридатна для захоплення.";

        if (GetOperatorFailure(ent, user) is { } reason)
            return reason;

        if (!_transform.InRange(Transform(user).Coordinates, targetXform.Coordinates, ent.Comp.Range))
            return "Ціль поза діапазоном захоплення.";

        return _examine.InRangeUnOccluded(user, target, ent.Comp.Range) ? null : "Лінія захоплення перекрита.";
    }

    protected string? GetOperatorFailure(Entity<SichSmartGunTargetLockComponent> ent, EntityUid user)
    {
        if (TerminatingOrDeleted(user) || !_combat.IsInCombatMode(user) || _mobs.IsIncapacitated(user))
            return "Потрібен бойовий режим.";

        if ((!ent.Comp.Activated && !ent.Comp.DynamicEnabled && !ent.Comp.HardLocked) || !Guns.TryGetGun(user, out var active, out _) || active != ent.Owner ||
            TryComp(ent, out WieldableComponent? wieldable) && !wieldable.Wielded)
            return "Потрібно тримати смартган двома руками.";

        return null;
    }

    protected void SetTarget(Entity<SichSmartGunTargetLockComponent> ent, EntityUid user, EntityUid target, bool hard)
    {
        if (ent.Comp.Target != target || ent.Comp.User != user)
        {
            if (ent.Comp.Target != null)
                ClearTarget(ent, playSound: false);

            ent.Comp.Target = target;
            ent.Comp.User = user;
            SetFacing(ent, user, target);

            var locked = EnsureComp<SichSmartGunTargetLockedComponent>(target);
            if (!locked.LockedBy.Contains(ent))
                locked.LockedBy.Add(ent);
            Dirty(target, locked);
        }
        else if (ent.Comp.HardLocked == hard)
            return;

        ent.Comp.HardLocked = hard;
        Dirty(ent);
        if (hard)
            _audio.PlayGlobal(ent.Comp.LockSound, user);
    }

    private void SetFacing(EntityUid gun, EntityUid user, EntityUid target)
    {
        var facing = EnsureComp<FacingTargetComponent>(user);
        if (facing.Source == gun && facing.Target == target)
            return;

        facing.Source = gun;
        facing.Target = target;
        Dirty(user, facing);
    }

    protected void ClearTarget(Entity<SichSmartGunTargetLockComponent> ent, EntityUid? user = null, bool playSound = true)
    {
        if (ent.Comp.Target is { } target && TryComp(target, out SichSmartGunTargetLockedComponent? locked))
        {
            locked.LockedBy.Remove(ent);
            if (locked.LockedBy.Count == 0)
                RemComp<SichSmartGunTargetLockedComponent>(target);
            else
                Dirty(target, locked);
        }

        if (ent.Comp.User is { } operatorUid && TryComp(operatorUid, out FacingTargetComponent? facing) && facing.Source == ent.Owner)
            RemComp<FacingTargetComponent>(operatorUid);

        var hadTarget = ent.Comp.Target != null;
        ent.Comp.HardLocked = false;
        ent.Comp.Target = null;
        ent.Comp.User = null;
        Dirty(ent);

        if (hadTarget && playSound && user != null)
            _audio.PlayPredicted(ent.Comp.UnlockSound, ent, user);
    }
}
