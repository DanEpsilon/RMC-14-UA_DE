using Content.Client.Viewport;
using Content.Shared.Mobs.Components;
using Robust.Client.UserInterface;
using Robust.Shared.Map;
using Content.Client.Gameplay;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.Weapons.Common;
using Content.Shared._RMC14.Weapons.Ranged.Ammo;
using Content.Shared._Sich.SmartGun.TargetLock;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;

namespace Content.Client._Sich.SmartGun.TargetLock;

public sealed class SichSmartGunTargetLockSystem : SharedSichSmartGunTargetLockSystem
{
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly IOverlayManager _overlay = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IStateManager _state = default!;

    [Dependency] private readonly IUserInterfaceManager _ui = default!;
    private TimeSpan _nextSample;
    private EntityUid? _lastGun;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SichSmartGunTargetLockComponent, UniqueActionEvent>(OnUniqueAction,
            after: new[] { typeof(AttachableHolderSystem) },
            before: new[] { typeof(GunToggleableAmmoSystem) });

        if (!_overlay.HasOverlay<SichSmartGunTargetLockOverlay>())
            _overlay.AddOverlay(new SichSmartGunTargetLockOverlay());
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<SichSmartGunTargetLockOverlay>();
    }

    internal bool TryGetActiveLock(out Entity<SichSmartGunTargetLockComponent> gun)
    {
        gun = default;
        if (_player.LocalEntity is not { } user || !Guns.TryGetGun(user, out var uid, out _) ||
            !TryComp(uid, out SichSmartGunTargetLockComponent? comp) || GetOperatorFailure((uid, comp), user) != null)
            return false;

        gun = (uid, comp);
        return true;
    }

    internal MapCoordinates? GetCursor()
    {
        var mouse = _input.MouseScreenPosition;
        if (_state.CurrentState is not GameplayStateBase || _eye.MainViewport is not ScalingViewport viewport ||
            _ui.CurrentlyHovered != viewport || viewport.Window is not { IsFocused: true } window ||
            !mouse.IsValid || mouse.Window != window.Id ||
            !viewport.GetDrawBox().Contains((Vector2i)(mouse.Position - viewport.GlobalPixelPosition)))
            return null;

        return _eye.PixelToMap(mouse);
    }

    public override void FrameUpdate(float frameTime)
    {
        var enabled = TryGetActiveLock(out var gun) && gun.Comp.DynamicEnabled && !gun.Comp.HardLocked;
        var cursor = enabled ? GetCursor() : null;
        if (_lastGun is { } last && (cursor == null || last != gun.Owner))
        {
            if (!TerminatingOrDeleted(last))
                RaiseNetworkEvent(new RequestSichSmartGunCursorEvent { Gun = GetNetEntity(last) });
            _lastGun = null;
        }

        if (cursor == null || (_lastGun != null && Timing.CurTime < _nextSample))
            return;

        _lastGun = gun.Owner;
        _nextSample = Timing.CurTime + TimeSpan.FromMilliseconds(100);
        RaiseNetworkEvent(new RequestSichSmartGunCursorEvent { Gun = GetNetEntity(gun.Owner), Cursor = cursor });
    }

    private void OnUniqueAction(Entity<SichSmartGunTargetLockComponent> ent, ref UniqueActionEvent args)
    {
        if (!Timing.IsFirstTimePredicted || args.Handled)
            return;

        if (_player.LocalEntity == null || (!ent.Comp.Activated && !ent.Comp.DynamicEnabled && !ent.Comp.HardLocked))
            return;

        NetEntity? target = null;
        if (!ent.Comp.HardLocked)
        {
            if (GetCursor() is not { } cursor || _state.CurrentState is not GameplayStateBase screen)
                return;

            var clicked = screen.GetClickedEntity(cursor);
            target = GetNetEntity(HasComp<MobStateComponent>(clicked) ? clicked : ent.Comp.Target);
            if (target == null)
                return;
        }

        RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent
        {
            Gun = GetNetEntity(ent.Owner),
            Target = target,
        });

        args.Handled = true;
    }
}
