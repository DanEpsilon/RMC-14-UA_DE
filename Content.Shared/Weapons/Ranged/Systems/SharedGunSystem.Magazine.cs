using Content.Shared._RMC14.CCVar;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    public const string MagazineSlot = "gun_magazine";

    protected virtual void InitializeMagazine()
    {
        SubscribeLocalEvent<AlternatingMagazineFeedComponent, GetItemActionsEvent>(OnGetSplitFeedAction);
        SubscribeLocalEvent<AlternatingMagazineFeedComponent, ToggleSplitFeedEvent>(OnToggleSplitFeed);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, GunRefreshModifiersEvent>(OnMagazineRefreshModifiers);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, MapInitEvent>(OnMagazineMapInit);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, TakeAmmoEvent>(OnMagazineTakeAmmo);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, GetAmmoCountEvent>(OnMagazineAmmoCount);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, GetVerbsEvent<AlternativeVerb>>(OnMagazineVerb);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, EntInsertedIntoContainerMessage>(OnMagazineSlotChange);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, EntRemovedFromContainerMessage>(OnMagazineSlotChange);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, UseInHandEvent>(OnMagazineUse);
        SubscribeLocalEvent<MagazineAmmoProviderComponent, ExaminedEvent>(OnMagazineExamine);
    }

    private void OnGetSplitFeedAction(Entity<AlternatingMagazineFeedComponent> ent, ref GetItemActionsEvent args)
    {
        if (ent.Comp.SplitActionId is not { } id)
            return;
        args.AddAction(ref ent.Comp.SplitAction, id);
        Actions.SetToggled(ent.Comp.SplitAction, ent.Comp.Split);
        Dirty(ent);
    }

    private void OnToggleSplitFeed(Entity<AlternatingMagazineFeedComponent> ent, ref ToggleSplitFeedEvent args)
    {
        if (args.Handled || Actions.GetAction(ent.Comp.SplitAction)?.Comp.AttachedEntity != args.Performer)
            return;
        ent.Comp.Split = !ent.Comp.Split;
        Dirty(ent);
        Actions.SetToggled(ent.Comp.SplitAction, ent.Comp.Split);
        args.Handled = true;
    }

    private void OnMagazineMapInit(Entity<MagazineAmmoProviderComponent> ent, ref MapInitEvent args)
    {
        MagazineSlotChanged(ent);
    }

    private void OnMagazineExamine(EntityUid uid, MagazineAmmoProviderComponent component, ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var (count, _) = GetMagazineCountCapacity(uid, component);
        args.PushMarkup(Loc.GetString("gun-magazine-examine", ("color", AmmoExamineColor), ("count", count)));
    }

    private void OnMagazineUse(EntityUid uid, MagazineAmmoProviderComponent component, UseInHandEvent args)
    {
        // not checking for args.Handled or marking as such because we only relay the event to the magazine entity

        var magEnt = GetMagazineEntity(uid);

        if (magEnt == null)
            return;

        RaiseLocalEvent(magEnt.Value, args);
        UpdateAmmoCount(uid);
        UpdateMagazineAppearance(uid, component, magEnt.Value);
    }

    private void OnMagazineVerb(EntityUid uid, MagazineAmmoProviderComponent component, GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var magEnt = GetMagazineEntity(uid);

        if (magEnt != null)
        {
            RaiseLocalEvent(magEnt.Value, args);
            UpdateMagazineAppearance(magEnt.Value, component, magEnt.Value);
        }
    }

    protected virtual void OnMagazineSlotChange(EntityUid uid, MagazineAmmoProviderComponent component, ContainerModifiedMessage args)
    {
        if (MagazineSlot != args.Container.ID && component.SecondaryMagazineSlot != args.Container.ID)
            return;

        MagazineSlotChanged((uid, component));
    }

    private void MagazineSlotChanged(Entity<MagazineAmmoProviderComponent> ent)
    {
        UpdateAmmoCount(ent);
        if (ent.Comp.SecondaryMagazineSlot is { } secondary)
        {
            Appearance.SetData(ent, AmmoVisuals.SecondaryMagLoaded, GetMagazineEntity(ent, secondary) != null);
            var ammo = new GetAmmoCountEvent();
            OnMagazineAmmoCount(ent, ent.Comp, ref ammo);
            TryComp<AppearanceComponent>(ent, out var dualAppearance);
            UpdateMagazineAppearance(ent, dualAppearance, GetMagazineEntity(ent) != null, ammo.Count, ammo.Capacity);
            if (TryComp<GunComponent>(ent, out var gun))
                RefreshModifiers((ent.Owner, gun));
            return;
        }
        if (!TryComp<AppearanceComponent>(ent, out var appearance))
            return;

        var magEnt = GetMagazineEntity(ent);
        Appearance.SetData(ent, AmmoVisuals.MagLoaded, magEnt != null, appearance);

        if (magEnt != null)
        {
            UpdateMagazineAppearance(ent, ent, magEnt.Value);
        }
    }

    protected (int, int) GetMagazineCountCapacity(EntityUid uid, MagazineAmmoProviderComponent component)
    {
        var count = 0;
        var capacity = 1;
        var magEnt = GetMagazineEntity(uid);

        if (magEnt != null)
        {
            var ev = new GetAmmoCountEvent();
            RaiseLocalEvent(magEnt.Value, ref ev, false);
            count += ev.Count;
            capacity += ev.Capacity;
        }

        if (component.SecondaryMagazineSlot is { } secondarySlot && GetMagazineEntity(uid, secondarySlot) is { } secondary)
        {
            var ev = MagazineAmmo(secondary);
            count += ev.Count;
            capacity += ev.Capacity;
        }

        return (count, capacity);
    }

    protected EntityUid? GetMagazineEntity(EntityUid uid, string slotId = MagazineSlot)
    {
        if (!Containers.TryGetContainer(uid, slotId, out var container) ||
            container is not ContainerSlot slot)
        {
            return null;
        }

        return slot.ContainedEntity;
    }

    private void OnMagazineAmmoCount(EntityUid uid, MagazineAmmoProviderComponent component, ref GetAmmoCountEvent args)
    {
        var magEntity = GetMagazineEntity(uid);

        if (magEntity is { } primary)
            RaiseLocalEvent(primary, ref args);

        if (component.SecondaryMagazineSlot is { } slot && GetMagazineEntity(uid, slot) is { } secondary)
        {
            var ammo = MagazineAmmo(secondary);
            args.Count += ammo.Count;
            args.Capacity += ammo.Capacity;
        }
    }

    private GetAmmoCountEvent MagazineAmmo(EntityUid? magazine)
    {
        var ammo = new GetAmmoCountEvent();
        if (magazine is { } uid)
            RaiseLocalEvent(uid, ref ammo);
        return ammo;
    }

    private bool BothMagazinesHaveAmmo(EntityUid uid, MagazineAmmoProviderComponent provider)
    {
        return provider.SecondaryMagazineSlot is { } secondary &&
               MagazineAmmo(GetMagazineEntity(uid)).Count > 0 &&
               MagazineAmmo(GetMagazineEntity(uid, secondary)).Count > 0;
    }

    private void OnMagazineRefreshModifiers(Entity<MagazineAmmoProviderComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.SecondaryMagazineFireRateMultiplier != 1f && BothMagazinesHaveAmmo(ent, ent.Comp))
            args.FireRate *= ent.Comp.SecondaryMagazineFireRateMultiplier;
    }

    private void OnMagazineTakeAmmo(EntityUid uid, MagazineAmmoProviderComponent component, TakeAmmoEvent args)
    {
        var magEntity = GetMagazineEntity(uid);
        TryComp<AppearanceComponent>(uid, out var appearance);

        if (component.SecondaryMagazineSlot is { } slot)
        {
            var secondary = GetMagazineEntity(uid, slot);
            TryComp(uid, out AlternatingMagazineFeedComponent? alternating);
            for (var i = 0; i < args.Shots; i++)
            {
                var primaryCount = MagazineAmmo(magEntity).Count;
                var secondaryCount = MagazineAmmo(secondary).Count;
                if (primaryCount == 0 && secondaryCount == 0)
                    break;

                var takeSecondary = secondaryCount > primaryCount;
                if (alternating != null)
                    takeSecondary = secondaryCount > 0 && (primaryCount == 0 || alternating.NextSecondary);
                if (alternating is { Split: true } && args.Trigger != GunTrigger.Both)
                {
                    takeSecondary = args.Trigger == GunTrigger.Secondary;
                    if ((takeSecondary ? secondaryCount : primaryCount) == 0)
                        break;
                }
                var source = takeSecondary ? secondary : magEntity;
                var before = args.Ammo.Count;
                var shot = new TakeAmmoEvent(1, args.Ammo, args.Coordinates, args.User);
                RaiseLocalEvent(source!.Value, shot);
                args.Reason ??= shot.Reason;
                if (alternating != null && args.Ammo.Count > before)
                {
                    alternating.NextSecondary = !takeSecondary;
                    Dirty(uid, alternating);
                }
            }

            if (magEntity != null)
                TryAutoEject(uid, component, MagazineAmmo(magEntity).Count, args.User, MagazineSlot);
            if (secondary != null)
                TryAutoEject(uid, component, MagazineAmmo(secondary).Count, args.User, slot);
            MagazineSlotChanged((uid, component));
            return;
        }

        if (magEntity == null)
        {
            Appearance.SetData(uid, AmmoVisuals.MagLoaded, false, appearance);
            return;
        }

        // Pass the event onwards.
        RaiseLocalEvent(magEntity.Value, args);
        // Should be Dirtied by what other ammoprovider is handling it.

        var ammoEv = new GetAmmoCountEvent();
        RaiseLocalEvent(magEntity.Value, ref ammoEv);
        FinaliseMagazineTakeAmmo(uid, component, ammoEv.Count, ammoEv.Capacity, args.User, appearance);
    }

    private void FinaliseMagazineTakeAmmo(EntityUid uid, MagazineAmmoProviderComponent component, int count, int capacity, EntityUid? user, AppearanceComponent? appearance)
    {
        var ejected = TryAutoEject(uid, component, count, user, MagazineSlot);
        UpdateMagazineAppearance(uid, appearance, !ejected, count, capacity);
    }

    private bool TryAutoEject(EntityUid uid, MagazineAmmoProviderComponent component, int count, EntityUid? user, string slotId)
    {
        var ejectMag = component.AutoEject && count == 0;
        if (ejectMag && TryComp(user, out ActorComponent? actor))
            ejectMag = _netConfig.GetClientCVar(actor.PlayerSession.Channel, RMCCVars.RMCAutoEjectMagazines);

        if (!ejectMag || !_slots.TryEject(uid, slotId, user, out _, excludeUserAudio: true))
            return false;

        Audio.PlayPredicted(component.SoundAutoEject, uid, user);
        return true;
    }

    private void UpdateMagazineAppearance(EntityUid uid, MagazineAmmoProviderComponent component, EntityUid magEnt)
    {
        TryComp<AppearanceComponent>(uid, out var appearance);

        var count = 0;
        var capacity = 0;

        if (TryComp<AppearanceComponent>(magEnt, out var magAppearance))
        {
            Appearance.TryGetData<int>(magEnt, AmmoVisuals.AmmoCount, out var addCount, magAppearance);
            Appearance.TryGetData<int>(magEnt, AmmoVisuals.AmmoMax, out var addCapacity, magAppearance);
            count += addCount;
            capacity += addCapacity;
        }

        UpdateMagazineAppearance(uid, appearance, true, count, capacity);
    }

    private void UpdateMagazineAppearance(EntityUid uid, AppearanceComponent? appearance, bool magLoaded, int count, int capacity)
    {
        if (appearance == null)
            return;

        // Copy the magazine's appearance data
        Appearance.SetData(uid, AmmoVisuals.MagLoaded, magLoaded, appearance);
        Appearance.SetData(uid, AmmoVisuals.HasAmmo, count != 0, appearance);
        Appearance.SetData(uid, AmmoVisuals.AmmoCount, count, appearance);
        Appearance.SetData(uid, AmmoVisuals.AmmoMax, capacity, appearance);
    }

}
