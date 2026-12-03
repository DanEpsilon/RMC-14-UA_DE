using System.Numerics;
using Content.Shared._Sich.SmartGun.TargetLock;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Utility;

namespace Content.Client._Sich.SmartGun.TargetLock;

public sealed class SichSmartGunTargetLockOverlay : Overlay
{
    [Dependency] private readonly IEntityManager _entity = default!;
    private static readonly ResPath LockRsi = new("/Textures/_Sich/Effects/smartgun_target_lock.rsi");
    private readonly SichSmartGunTargetLockSystem _locks;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;

    public SichSmartGunTargetLockOverlay()
    {
        IoCManager.InjectDependencies(this);
        _locks = _entity.System<SichSmartGunTargetLockSystem>();
        _sprite = _entity.System<SpriteSystem>();
        _transform = _entity.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_locks.TryGetActiveLock(out var gun))
            return;

        if (gun.Comp.DynamicEnabled && !gun.Comp.HardLocked && _locks.GetCursor() is { } cursor && cursor.MapId == args.MapId)
        {
            var area = _sprite.GetFrame(new SpriteSpecifier.Rsi(LockRsi, "soft_area"), default);
            // The authored 32px frame has transparent margins around its 30x22 outline.
            args.WorldHandle.DrawTextureRectRegion(area, Box2.CenteredAround(cursor.Position, gun.Comp.DynamicArea),
                subRegion: new UIBox2(1, 5, 31, 27));
        }

        if (gun.Comp.Target is not { } target || !_entity.TryGetComponent(target, out TransformComponent? xform) ||
            xform.MapID != args.MapId)
            return;

        var state = gun.Comp.HardLocked ? "hard_lock" : "target_lock";
        var texture = _sprite.GetFrame(new SpriteSpecifier.Rsi(LockRsi, state), default);
        var size = Vector2.One;
        if (_entity.TryGetComponent(target, out SpriteComponent? sprite))
        {
            var bounds = _sprite.GetLocalBounds((target, sprite));
            size = new Vector2(MathF.Max(bounds.Width, bounds.Height) + 0.35f);
        }

        args.WorldHandle.DrawTextureRect(texture, Box2.CenteredAround(_transform.GetWorldPosition(xform), size));
    }
}
