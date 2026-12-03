using System.Linq;
using System.Numerics;
using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Shared.Actions.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Weapons.Ranged.Auto;
using Content.Shared._RMC14.Weapons.Ranged.Homing;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Shared._Sich.SmartGun.TargetLock;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Containers;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._Sich;

public sealed class SmartGunTrackingTest : InteractionTest
{
    protected override string PlayerPrototype => "CMMobHuman";

    [TestCase("back")]
    [TestCase("belt")]
    [TestCase("suitstorage")]
    public async Task SplitSwitchStaysOnHotbarWhileWorn(string slot)
    {
        var gun = ToServer(await PlaceInHands("SichRMCSmartGunML86Ar"));
        var feed = SEntMan.GetComponent<AlternatingMagazineFeedComponent>(gun);
        var action = feed.SplitAction!.Value;
        // The action has its own network entity and can arrive after the held item.
        await RunTicks(8);
        var clientAction = ToClient(SEntMan.GetNetEntity(action));
        Assert.That(CEntMan.GetComponent<ActionsComponent>(CPlayer).Actions, Does.Contain(clientAction));
        var inventory = SEntMan.System<InventorySystem>();

        var buttons = UiMan.GetActiveUIWidgetOrNull<ActionsBar>()!.ActionsContainer;
        const int chosenSlot = 1;
        if (slot == "belt")
        {
            await Server.WaitAssertion(() =>
            {
                var uniform = SEntMan.SpawnEntity("JumpsuitMarine", SEntMan.GetCoordinates(PlayerCoords));
                Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"));
            });
            await RunTicks(5);
        }

        var iff = ToClient(SEntMan.GetNetEntity(SEntMan.GetComponent<IFFToggleComponent>(gun).Action!.Value));
        await Client.WaitAssertion(() =>
        {
            var actions = buttons.GetButtons().Where(b => b.Action != null)
                .Select(b => b.Action!.Value.Owner).Where(uid => uid != clientAction && uid != iff).ToList();
            actions.Insert(0, iff); // This hand-only action should leave a hole before the switch.
            actions.Insert(chosenSlot, clientAction);
            CEntMan.System<ActionsSystem>().SetAssignments(actions.Select((uid, i) =>
                new ActionsSystem.SlotAssignment(0, (byte) i, uid)).ToList());
            Assert.That(buttons[chosenSlot].Action?.Owner, Is.EqualTo(clientAction));
        });

        if (slot == "suitstorage")
        {
            await Server.WaitAssertion(() =>
            {
                var harness = SEntMan.SpawnEntity("SichCMArmorML86ArErgonomicHarness", SEntMan.GetCoordinates(PlayerCoords));
                Assert.That(inventory.TryEquip(SPlayer, harness, "outerClothing", force: true));
            });
            await RunTicks(5);
        }

        var layout = buttons.GetButtons().Select(b => b.Action?.Owner).ToArray();
        void CheckAvailableHotkeys()
        {
            var granted = CEntMan.GetComponent<ActionsComponent>(CPlayer).Actions;
            for (var i = 0; i < layout.Length; i++)
            {
                if (layout[i] is { } id && granted.Contains(id))
                    Assert.That(buttons[i].Action?.Owner, Is.EqualTo(id), $"Action moved from slot {i}.");
            }
        }

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new UseSlotNetworkMessage(slot)));
        await RunSeconds(2);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out var worn) && worn == gun);
        CheckAvailableHotkeys();
        Assert.That(buttons[0].Action, Is.Null);
        Assert.That(buttons[chosenSlot].Action?.Owner, Is.EqualTo(clientAction), "Stowing changed the hotkey.");
        await PressKey(ContentKeyFunctions.GetHotbarBoundKeys()[chosenSlot]);
        await RunTicks(5);
        Assert.That(feed.Split);
        Assert.That(CEntMan.GetComponent<ActionComponent>(clientAction).Toggled);

        // Also cover a transfer that spans authoritative updates, as can happen with magnetic return.
        await Server.WaitAssertion(() => Assert.That(inventory.TryUnequip(SPlayer, slot)));
        await RunTicks(5);
        CheckAvailableHotkeys();
        await Server.WaitAssertion(() => Assert.That(HandSys.TryPickupAnyHand(SPlayer, gun)));
        await RunTicks(5);
        Assert.That(buttons[chosenSlot].Action?.Owner, Is.EqualTo(clientAction), "Drawing changed the hotkey.");
        Assert.That(buttons.GetButtons().Select(b => b.Action?.Owner), Is.EqualTo(layout));
        Assert.That(buttons.GetButtons().Count(b => b.Action?.Owner == clientAction), Is.EqualTo(1));
        Assert.That(feed.SplitAction, Is.EqualTo(action));
        await RunSeconds(0.3f);
        await PressKey(ContentKeyFunctions.GetHotbarBoundKeys()[chosenSlot]);
        await RunTicks(5);
        Assert.That(feed.Split, Is.False);

        // A worn magnetic harness catches a dropped gun and re-equips it.
        if (slot == "suitstorage")
            await Server.WaitAssertion(() => Assert.That(inventory.TryUnequip(SPlayer, "outerClothing")));

        await Drop();
        await RunTicks(5);
        Assert.That(buttons.GetButtons().Any(b => b.Action?.Owner == clientAction), Is.False);
    }

    [Test]
    public async Task SplitFireUsesTheRequestedDrum()
    {
        var netGun = await PlaceInHands("SichRMCSmartGunML86Ar");
        var gun = ToServer(netGun);
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        EntityUid primary = default, secondary = default, target = default;
        int Count(EntityUid drum)
        {
            var ammo = new GetAmmoCountEvent();
            SEntMan.EventBus.RaiseLocalEvent(drum, ref ammo);
            return ammo.Count;
        }

        void Toggle()
        {
            var ev = new ToggleSplitFeedEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseLocalEvent(gun, ev);
            Assert.That(ev.Handled);
        }

        await Server.WaitAssertion(() =>
        {
            var harness = SEntMan.SpawnEntity("SichCMArmorML86ArErgonomicHarness", origin);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing", force: true));
            SEntMan.System<SkillsSystem>().SetSkill(SPlayer, "RMCSkillSmartGun", 1);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(gun, SEntMan.GetComponent<WieldableComponent>(gun), SPlayer));
            primary = SEntMan.System<SharedContainerSystem>().GetContainer(gun, "gun_magazine").ContainedEntities[0];
            secondary = SEntMan.SpawnEntity("RMCMagazineSmartGunirradiated", origin);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(gun, "gun_magazine_secondary", secondary, null));
            target = SEntMan.SpawnEntity("RMCXenoBoiler", origin.Offset(new Vector2(0, 9)));
            var enable = new SichSmartGunTargetLockActionEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseLocalEvent(gun, enable);
            Toggle();
        });
        await RunTicks(8);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent
            { Gun = netGun, Target = SEntMan.GetNetEntity(target) }));
        await RunTicks(8);

        var p = Count(primary);
        var s = Count(secondary);
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Down);
        await RunTicks(9);
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Up);
        Assert.That(Count(primary), Is.EqualTo(p));
        Assert.That(Count(secondary), Is.LessThan(s));

        s = Count(secondary);
        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Down);
        await RunTicks(9);
        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Up);
        Assert.That(Count(primary), Is.LessThan(p));
        Assert.That(Count(secondary), Is.EqualTo(s));

        await Server.WaitAssertion(() =>
        {
            var both = new TakeAmmoEvent(2, [], origin, SPlayer) { Trigger = GunTrigger.Both };
            var beforePrimary = Count(primary);
            var beforeSecondary = Count(secondary);
            SEntMan.EventBus.RaiseLocalEvent(gun, both);
            Assert.That(Count(primary), Is.EqualTo(beforePrimary - 1));
            Assert.That(Count(secondary), Is.EqualTo(beforeSecondary - 1));
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(gun, "gun_magazine_secondary", null, out _));
            var weapon = SEntMan.GetComponent<GunComponent>(gun);
            var singleRate = weapon.FireRateModified;
            var emptyDrum = SEntMan.SpawnEntity("SichSmartBeltDrum", origin);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(gun, "gun_magazine_secondary", emptyDrum, null));
            Assert.That(weapon.FireRateModified, Is.EqualTo(singleRate), "An empty second drum must not boost cadence.");
            var dry = new TakeAmmoEvent(1, [], origin, SPlayer) { Trigger = GunTrigger.Secondary };
            SEntMan.EventBus.RaiseLocalEvent(gun, dry);
            Assert.That(dry.Ammo, Is.Empty);
            Assert.That(Count(primary), Is.EqualTo(beforePrimary - 1));
            Toggle();
        });
        await RunTicks(8);
        p = Count(primary);
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Down);
        await RunTicks(8);
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Up);
        Assert.That(Count(primary), Is.EqualTo(p));
    }

    [Test]
    public async Task DynamicLockFiltersAlliesAndYieldsToManualLock()
    {
        var netGun = await PlaceInHands("SichRMCSmartGunML86Ar");
        var gun = ToServer(netGun);
        var comp = SEntMan.GetComponent<SichSmartGunTargetLockComponent>(gun);
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        var iff = SEntMan.System<GunIFFSystem>();
        EntityUid friend = default, hostile = default;
        await Server.WaitAssertion(() =>
        {
            var harness = SEntMan.SpawnEntity("SichCMArmorML86ArErgonomicHarness", origin);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing", force: true));
            SEntMan.System<SkillsSystem>().SetSkill(SPlayer, "RMCSkillSmartGun", 1);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(gun, SEntMan.GetComponent<WieldableComponent>(gun), SPlayer));
            friend = SEntMan.SpawnEntity("CMMobHuman", origin.Offset(new Vector2(0, 4)));
            hostile = SEntMan.SpawnEntity("RMCXenoBoiler", origin.Offset(new Vector2(1.5f, 4)));
            iff.SetUserFaction((SPlayer, null), "FactionMarine");
            iff.SetUserFaction((friend, null), "FactionMarine");
            iff.SetIFFState(gun, true);
        });
        await RunTicks(8);

        var action = ToClient(SEntMan.GetNetEntity(comp.DynamicAction!.Value));
        var buttons = UiMan.GetActiveUIWidgetOrNull<ActionsBar>()!.ActionsContainer;
        await ClickControl(buttons.GetButtons().Single(b => b.Action?.Owner == action));
        await RunTicks(8);
        Assert.That(comp.DynamicEnabled);
        Assert.That(comp.Activated, Is.False);

        async Task Sample(Vector2 offset)
        {
            var cursor = Transform.ToMapCoordinates(origin.Offset(offset));
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunCursorEvent
                { Gun = netGun, Cursor = cursor }));
            await RunTicks(6);
        }

        var friendPosition = new Vector2(0, 4);
        await Sample(friendPosition);
        Assert.That(comp.Target, Is.EqualTo(hostile));
        await Server.WaitPost(() => iff.SetIFFState(gun, false));
        await Sample(friendPosition);
        Assert.That(comp.Target, Is.EqualTo(friend));
        Assert.That(comp.HardLocked, Is.False);

        var netFriend = SEntMan.GetNetEntity(friend);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent
            { Gun = netGun, Target = netFriend }));
        await RunTicks(6);
        Assert.That(comp.HardLocked);
        await Sample(new Vector2(3, 4));
        Assert.That(comp.Target, Is.EqualTo(friend));

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent { Gun = netGun }));
        await RunTicks(6);
        await Sample(new Vector2(3, 4));
        Assert.That(comp.HardLocked, Is.False);
        Assert.That(comp.Target, Is.EqualTo(hostile));
        await Sample(new Vector2(4, 7));
        Assert.That(comp.Target, Is.Null);
        Assert.That(SEntMan.HasComponent<FacingTargetComponent>(SPlayer), Is.False);
        await Sample(friendPosition);
        Assert.That(comp.Target, Is.EqualTo(friend));

        await ClickControl(buttons.GetButtons().Single(b => b.Action?.Owner == action));
        await RunTicks(8);
        Assert.That(comp.DynamicEnabled, Is.False);
        Assert.That(comp.Target, Is.Null);
    }

    [Test]
    public async Task FacingFollowsLockIndependentlyOfTrigger()
    {
        var netGun = await PlaceInHands("SichRMCSmartGunML86Ar");
        var gun = ToServer(netGun);
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        EntityUid target = default;
        async Task<int> Ammo()
        {
            var count = new GetAmmoCountEvent();
            await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(gun, ref count));
            return count.Count;
        }

        await Server.WaitAssertion(() =>
        {
            var harness = SEntMan.SpawnEntity("SichCMArmorML86ArErgonomicHarness", origin);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing", force: true));
            SEntMan.System<SkillsSystem>().SetSkill(SPlayer, "RMCSkillSmartGun", 1);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(gun, SEntMan.GetComponent<WieldableComponent>(gun), SPlayer));
            Assert.That(SEntMan.HasComponent<GunToggleableAutoFireComponent>(gun), Is.False);
            var enable = new SichSmartGunTargetLockActionEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseLocalEvent(gun, enable);
            target = SEntMan.SpawnEntity("RMCXenoBoiler", origin.Offset(new Vector2(0, 4)));
        });
        await RunTicks(8);
        var before = await Ammo();
        var netTarget = SEntMan.GetNetEntity(target);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent { Gun = netGun, Target = netTarget }));
        await RunTicks(10);
        Assert.That(SEntMan.GetComponent<SichSmartGunTargetLockComponent>(gun).Target, Is.EqualTo(target));
        Assert.That(await Ammo(), Is.EqualTo(before));
        Assert.That(Transform.GetWorldRotation(SPlayer).GetCardinalDir(), Is.EqualTo(Direction.North));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<RotateToFaceSystem>().TryFaceAngle(SPlayer, Direction.South.ToAngle()), Is.False));

        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Down);
        await RunTicks(8);
        Assert.That(Transform.GetWorldRotation(SPlayer).GetCardinalDir(), Is.EqualTo(Direction.North));
        Assert.That(await Ammo(), Is.LessThan(before));
        var shot = SEntMan.GetComponent<GunComponent>(gun).ShootCoordinates;
        Assert.That(shot, Is.Not.Null);
        var aim = Transform.ToMapCoordinates(shot!.Value).Position;
        Assert.That(Vector2.Distance(aim, Transform.GetMapCoordinates(target).Position), Is.LessThan(0.25f));

        // Hold the weapon on cooldown so a shot cannot be responsible for the turn.
        await Server.WaitPost(() =>
        {
            var weapon = SEntMan.GetComponent<GunComponent>(gun);
#pragma warning disable RA0002 // Simulate an extended interval between rounds in this test.
            weapon.NextFire = STiming.CurTime + TimeSpan.FromSeconds(1);
#pragma warning restore RA0002
            SEntMan.Dirty(gun, weapon);
            Transform.SetCoordinates(target, origin.Offset(new Vector2(-4, 0)));
        });
        var between = await Ammo();
        await RunTicks(10);
        Assert.That(Transform.GetWorldRotation(SPlayer).GetCardinalDir(), Is.EqualTo(Direction.West));
        Assert.That(await Ammo(), Is.EqualTo(between));

        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Up);
        await RunTicks(4);
        await Server.WaitPost(() => Transform.SetCoordinates(target, origin.Offset(new Vector2(4, 0))));
        await RunTicks((int) Math.Ceiling(1 / TickPeriod) + 2);
        Assert.That(Transform.GetWorldRotation(SPlayer).GetCardinalDir(), Is.EqualTo(Direction.East));
        Assert.That(await Ammo(), Is.EqualTo(between));
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<SharedTransformSystem>().GetWorldRotation(CPlayer).GetCardinalDir(), Is.EqualTo(Direction.East)));
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent { Gun = netGun }));
        await RunTicks(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FacingTargetComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.System<RotateToFaceSystem>().TryFaceAngle(SPlayer, Direction.South.ToAngle()));
            Assert.That(Transform.GetWorldRotation(SPlayer).GetCardinalDir(), Is.EqualTo(Direction.South));
        });
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestSichSmartGunTargetLockEvent { Gun = netGun, Target = netTarget }));
        await RunTicks(8);
        await Server.WaitPost(() =>
        {
            var projectile = SEntMan.SpawnEntity("CMBulletSmartGun10x30mm", origin.Offset(new Vector2(0, -3)));
            SEntMan.EnsureComponent<HomingProjectileComponent>(projectile).Target = target;
            SEntMan.DeleteEntity(target);
            SEntMan.System<HomingProjectileSystem>().Update(TickPeriod);
            Assert.That(SEntMan.HasComponent<HomingProjectileComponent>(projectile), Is.False);
        });
        await RunTicks(8);
        Assert.That(SEntMan.GetComponent<SichSmartGunTargetLockComponent>(gun).Target, Is.Null);
        Assert.That(await Ammo(), Is.EqualTo(between));
    }
}
