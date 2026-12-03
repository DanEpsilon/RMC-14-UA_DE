using System.Numerics;
using Content.Client.Eye;
using Content.Client.Viewport;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Weapons.Ranged.SmartGun;
using Content.Shared._Sich.SmartGun.Optics;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Wieldable.Components;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Client._Sich.SmartGun.Optics;

public sealed class SichSmartGunOpticsClientSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly IUserInterfaceManager _ui = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<EyeComponent, GetLocalEyeZoomEvent>(OnGetZoom);
    }

    private void OnGetZoom(Entity<EyeComponent> ent, ref GetLocalEyeZoomEvent args)
    {
        if (!_inventory.TryGetSlotEntity(ent.Owner, "eyes", out var visor) ||
            !TryComp(visor, out SichSmartGunOpticsComponent? optics) || !optics.Enabled ||
            !_hands.TryGetActiveItem(ent.Owner, out var gun) || !HasComp<SmartGunComponent>(gun) ||
            !TryComp(gun, out WieldableComponent? wieldable) || !wieldable.Wielded)
            return;

        var mouse = _input.MouseScreenPosition;
        if (_eye.MainViewport is not ScalingViewport viewport || _ui.CurrentlyHovered != viewport ||
            viewport.Eye != ent.Comp.Eye || viewport.Window is not { IsFocused: true } window ||
            !mouse.IsValid || mouse.Window != window.Id || viewport.PixelSize.X <= 0 || viewport.PixelSize.Y <= 0 ||
            viewport.ViewportSize.Y <= 0 || viewport.ViewportSize.X <= 0)
            return;

        args.Zoom = GetEdgeZoom(args.Zoom, mouse.Position - viewport.GlobalPixelPosition,
            viewport.GetDrawBox(), viewport.PixelSize, viewport.ViewportSize.Y, optics.ExtraViewTiles,
            _config.GetCVar(RMCCVars.M52EdgeZoomPercent));
    }

    internal static Vector2 GetEdgeZoom(Vector2 baseZoom, Vector2 pointer, UIBox2i drawBox,
        Vector2i controlSize, int viewportHeight, float extraTiles, int edgePercent)
    {
        var clipped = drawBox.Intersection(UIBox2i.FromDimensions(Vector2i.Zero, controlSize));
        if (clipped is not { Width: > 0, Height: > 0 } visible || baseZoom.Y <= 0 ||
            pointer.X < visible.Left || pointer.X >= visible.Right ||
            pointer.Y < visible.Top || pointer.Y >= visible.Bottom)
            return baseZoom;

        // Measure from the last visible pixel on each side so opposite edges reach the same zoom.
        var horizontalDistance = MathF.Min(pointer.X - visible.Left, visible.Right - 1 - pointer.X) / visible.Width;
        var verticalDistance = MathF.Min(pointer.Y - visible.Top, visible.Bottom - 1 - pointer.Y) / visible.Height;
        // Reach full zoom before the HUD at the edges of the viewport.
        const float hudInset = 0.10f;
        var band = (1f - 2f * hudInset) * Math.Clamp(edgePercent, 10, 40) / 100f;
        var distance = MathF.Min(horizontalDistance, verticalDistance) - hudInset;
        var depth = Math.Clamp(1f - distance / band, 0f, 1f);
        var strength = depth * depth * (3f - 2f * depth);

        var visibleTiles = baseZoom.Y * viewportHeight / EyeManager.PixelsPerMeter * visible.Height / drawBox.Height;
        return baseZoom * (1 + 2 * extraTiles * strength / visibleTiles);
    }
}
