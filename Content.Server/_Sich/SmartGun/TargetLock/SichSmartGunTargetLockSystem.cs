using System.Numerics;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;
using Content.Shared._Sich.SmartGun.TargetLock;

namespace Content.Server._Sich.SmartGun.TargetLock;

public sealed class SichSmartGunTargetLockSystem : SharedSichSmartGunTargetLockSystem
{
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly GunIFFSystem _iff = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _candidates = new();
    private readonly HashSet<EntProtoId<IFFFactionComponent>> _factions = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestSichSmartGunCursorEvent>(OnCursor);
        SubscribeNetworkEvent<RequestSichSmartGunTargetLockEvent>(OnTargetLockRequest);
    }

    private void OnTargetLockRequest(RequestSichSmartGunTargetLockEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            TargetLockRequested(ev.Gun, user, ev.Target);
    }

    private void OnCursor(RequestSichSmartGunCursorEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            !TryGetEntity(ev.Gun, out var gun) || !TryComp(gun, out SichSmartGunTargetLockComponent? comp) ||
            !comp.DynamicEnabled || comp.HardLocked || GetOperatorFailure((gun.Value, comp), user) != null)
            return;

        if (ev.Cursor is not { } cursor)
        {
            if (comp.Target != null)
                ClearTarget((gun.Value, comp), playSound: false);
            return;
        }

        if (Timing.CurTime < comp.NextScan)
            return;
        comp.NextScan = Timing.CurTime + TimeSpan.FromMilliseconds(70);

        var origin = _transform.GetMapCoordinates(user);
        var reach = comp.Range + comp.DynamicArea.Length() / 2;
        EntityUid? best = null;
        if (origin.MapId == cursor.MapId && Vector2.DistanceSquared(origin.Position, cursor.Position) <= reach * reach)
        {
            var bounds = Box2.CenteredAround(cursor.Position, comp.DynamicArea);
            _candidates.Clear();
            _lookup.GetEntitiesIntersecting(cursor.MapId, bounds, _candidates, LookupFlags.Uncontained);
            _factions.Clear();
            if (TryComp<GunIFFComponent>(gun, out var iff) && iff.Enabled)
                _iff.TryGetFactions((iff.Intrinsic ? gun.Value : user, null), _factions);

            var bestDistance = float.PositiveInfinity;
            foreach (var (uid, _) in _candidates)
            {
                var position = _transform.GetMapCoordinates(uid);
                var distance = Vector2.DistanceSquared(position.Position, cursor.Position);
                if (position.MapId != cursor.MapId || !bounds.Contains(position.Position) || distance > bestDistance ||
                    GetLockFailure((gun.Value, comp), user, uid) != null || IsProtected(uid))
                    continue;

                // Keep the current selection on a tie, then use a stable order for new selections.
                if (distance == bestDistance && best is { } previous &&
                    (previous == comp.Target || (uid != comp.Target && previous.Id < uid.Id)))
                    continue;

                best = uid;
                bestDistance = distance;
            }
        }

        if (best is { } target)
        {
            comp.SoftLockExpires = Timing.CurTime + TimeSpan.FromMilliseconds(600);
            SetTarget((gun.Value, comp), user, target, false);
        }
        else if (comp.Target != null)
            ClearTarget((gun.Value, comp), playSound: false);
    }

    private bool IsProtected(EntityUid candidate)
    {
        foreach (var faction in _factions)
        {
            if (_iff.IsInFaction(candidate, faction))
                return true;
        }

        return false;
    }
}
