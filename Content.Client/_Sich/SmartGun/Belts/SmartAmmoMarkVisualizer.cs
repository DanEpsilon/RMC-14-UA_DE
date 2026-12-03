using Content.Shared._Sich.SmartGun.Belts;
using Robust.Client.GameObjects;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Client._Sich.SmartGun.Belts;

public sealed class SmartAmmoMarkVisualizer : VisualizerSystem<SichSmartAmmoMarkComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, SichSmartAmmoMarkComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var marked = component.Kind != SmartRound.Standard;
        var color = SmartAmmo.Get(component.Kind).Color;
        var hasMark = SpriteSystem.LayerMapTryGet((uid, sprite), SmartAmmoVisual.Mark, out var mark, false);
        if (AppearanceSystem.TryGetData<int>(uid, SmartAmmoVisual.Next, out var next, args.Component))
        {
            if (hasMark)
            {
                var custom = AppearanceSystem.TryGetData<int>(uid, SmartAmmoVisual.MarkRgb, out var rgb, args.Component) && rgb >= 0;
                var show = custom || next >= 0 && (SmartRound) next != SmartRound.Standard;
                if (show)
                {
                    SpriteSystem.LayerSetRsiState((uid, sprite), mark, custom ? "Custom" : ((SmartRound) next).ToString());
                    SpriteSystem.LayerSetColor((uid, sprite), mark, custom ? new Color((byte) (rgb >> 16), (byte) (rgb >> 8), (byte) rgb) : Color.White);
                }
                SpriteSystem.LayerSetVisible((uid, sprite), mark, show);
            }
            return;
        }

        if (hasMark)
        {
            var spent = AppearanceSystem.TryGetData<bool>(uid, AmmoVisuals.Spent, out var isSpent, args.Component) && isSpent;
            SpriteSystem.LayerSetVisible((uid, sprite), mark, marked && !spent);
            if (marked)
                SpriteSystem.LayerSetColor((uid, sprite), mark, color);
        }
        if (marked && SpriteSystem.LayerMapTryGet((uid, sprite), SmartAmmoVisual.Tips, out var tips, false))
            SpriteSystem.LayerSetColor((uid, sprite), tips, color);
    }
}
