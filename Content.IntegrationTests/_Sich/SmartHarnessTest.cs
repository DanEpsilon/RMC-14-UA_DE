using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server._Sich.SmartGun.Harness;
using Content.Shared._RMC14.Input;
using Content.Shared.Actions.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Medical;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared._Sich.SmartGun.Harness;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._Sich;

public sealed class SmartHarnessTest : InteractionTest
{
    protected override string PlayerPrototype => "CMMobHuman";

    [TestCase(10000f)]
    [TestCase(5000f)]
    public async Task StabilizerChargesPerKnockdownAttempt(float capacity)
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        await Server.WaitAssertion(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            var cell = slots.GetItemOrNull(harness, "cell_slot")!.Value;
            var battery = SEntMan.GetComponent<BatteryComponent>(cell);
            var batteries = SEntMan.System<BatterySystem>();
            var stun = SEntMan.System<SharedStunSystem>();
            var duration = TimeSpan.FromSeconds(1);
            var cost = capacity / 50;
            batteries.SetMaxCharge(cell, capacity);
            batteries.SetCharge(cell, 2 * cost);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(stun.TryKnockdown(SPlayer, duration, true), Is.False);
            Assert.That(battery.CurrentCharge, Is.EqualTo(cost));
            Assert.That(stun.TryParalyze(SPlayer, duration, true, force: true), Is.False);
            Assert.That(battery.CurrentCharge, Is.Zero);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(SPlayer), Is.False);
            batteries.SetCharge(cell, cost - 1);
            Assert.That(stun.TryKnockdown(SPlayer, duration, true));
            Assert.That(battery.CurrentCharge, Is.EqualTo(cost - 1));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task KingSteppingOnMarineOnlyKnocksDownWithoutPower(bool powered)
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var cell = slots.GetItemOrNull(harness, "cell_slot")!.Value;
        var battery = SEntMan.GetComponent<BatteryComponent>(cell);
        await Server.WaitAssertion(() =>
        {
            if (!powered)
                Assert.That(slots.TryEject(harness, "cell_slot", null, out _));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
        });
        await RunSeconds(2.2f);
        var charge = battery.CurrentCharge;
        var damage = SEntMan.GetComponent<DamageableComponent>(SPlayer);
        var before = damage.TotalDamage;
        await Server.WaitPost(() => SEntMan.SpawnEntity("RMCXenoKing", Transform.GetMoverCoordinates(SPlayer)));
        await RunSeconds(0.35f);
        Assert.That(damage.TotalDamage, Is.GreaterThan(before), "The King's step must still deal contact damage.");
        Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.EqualTo(!powered));
        Assert.That(SEntMan.HasComponent<KnockedDownComponent>(SPlayer), Is.EqualTo(!powered));
        Assert.That(charge - battery.CurrentCharge, Is.EqualTo(powered ? 200 : 0).Within(3.5f));
    }

    [Test]
    public async Task EquippingAndRemovingHarnessTakeThreeSecondsAndMovementCancelsBoth()
    {
        var harness = ToServer(await PlaceInHands("SichArmorReinforcedSmartHarness"));
        var inventory = SEntMan.System<InventorySystem>();
        const string slot = "outerClothing";

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new UseSlotNetworkMessage(slot)));
        await RunSeconds(0.5f);
        await Move(DirectionFlag.East, 0.6f);
        await RunSeconds(3);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(harness));
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out _), Is.False);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new UseSlotNetworkMessage(slot)));
        await RunSeconds(2.8f);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(harness));
        await RunSeconds(0.4f);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out var worn) && worn == harness);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new UseSlotNetworkMessage(slot)));
        await RunSeconds(0.5f);
        await Move(DirectionFlag.West, 0.6f);
        await RunSeconds(3);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out worn) && worn == harness);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new UseSlotNetworkMessage(slot)));
        await RunSeconds(2.8f);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out worn) && worn == harness);
        await RunSeconds(0.4f);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, slot, out _), Is.False);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(harness));
    }

    [Test]
    public async Task PassiveDrawWhileWornStopsWhenRemoved()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var inventory = SEntMan.System<InventorySystem>();
        var cell = SEntMan.System<ItemSlotsSystem>().GetItemOrNull(harness, "cell_slot")!.Value;
        var battery = SEntMan.GetComponent<BatteryComponent>(cell);
        await Server.WaitAssertion(() => Assert.That(inventory.TryEquip(SPlayer, harness, "outerClothing")));
        await RunSeconds(0.5f);
        var start = battery.CurrentCharge;
        await RunSeconds(5);
        Assert.That(start - battery.CurrentCharge, Is.EqualTo(17.5f));
        await Server.WaitAssertion(() => Assert.That(inventory.TryUnequip(SPlayer, "outerClothing")));
        var stopped = battery.CurrentCharge;
        await RunSeconds(2);
        Assert.That(battery.CurrentCharge, Is.EqualTo(stopped));
    }

    [Test]
    public async Task SpeedFollowsCellWithBackpackAndSmartgun()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var slots = SEntMan.System<ItemSlotsSystem>();
            var battery = SEntMan.System<BatterySystem>();
            var movement = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer);
            var walk = movement.CurrentWalkSpeed;
            var sprint = movement.CurrentSprintSpeed;
            void CheckSpeed(float factor)
            {
                Assert.That(movement.CurrentWalkSpeed, Is.EqualTo(walk * factor).Within(0.001));
                Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(sprint * factor).Within(0.001));
            }

            var coords = SEntMan.GetCoordinates(PlayerCoords);
            Assert.That(inventory.TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(inventory.TryEquip(SPlayer, SEntMan.SpawnEntity("CMBackpackMarine", coords), "back"));
            Assert.That(inventory.TryEquip(SPlayer, SEntMan.SpawnEntity("SichRMCSmartGunML86Ar", coords), "suitstorage"));
            CheckSpeed(0.95f);
            Assert.That(slots.TryEject(harness, "cell_slot", null, out var cell));
            CheckSpeed(0.4f);
            Assert.That(slots.TryInsert(harness, "cell_slot", cell!.Value, null));
            CheckSpeed(0.95f);
            battery.SetCharge(cell.Value, 0);
            CheckSpeed(0.4f);
            battery.SetCharge(cell.Value, 100);
            CheckSpeed(0.95f);
            Assert.That(inventory.TryUnequip(SPlayer, "outerClothing"));
            CheckSpeed(1f);
        });
    }

    [Test]
    public async Task InjectorHonorsWoundsDoseAndPower()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var damage = SEntMan.System<DamageableSystem>();
        var canister = slots.GetItemOrNull(harness, "pressurized_reagent_canister")!.Value;
        Assert.That(solutions.TryGetSolution(canister, "beaker", out var reservoir, out var mix));
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<SharedVerbSystem>();
            var dose = verbs.GetLocalVerbs(harness, SPlayer, typeof(Verb)).Single(v =>
                v.Category?.Text == Loc.GetString("sich-harness-dose") &&
                v.Text == Loc.GetString("sich-harness-units", ("amount", 3)));
            verbs.ExecuteVerb(dose, SPlayer, harness);
            Assert.That(solutions.TryAddReagent(reservoir!.Value, "Water", 20));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
        });
        var checkTicks = (int) Math.Ceiling(1.2 / TickPeriod);
        await RunTicks(checkTicks);
        Assert.That(mix!.Volume, Is.EqualTo(FixedPoint2.New(20)));
        await Server.WaitAssertion(() =>
            damage.TryChangeDamage(SPlayer, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, true));
        await RunTicks(checkTicks);
        Assert.That(mix.Volume, Is.EqualTo(FixedPoint2.New(17)));
        await RunTicks((int) Math.Ceiling(6.1 / TickPeriod));
        Assert.That(mix.Volume, Is.EqualTo(FixedPoint2.New(14)));
        await Server.WaitAssertion(() => Assert.That(slots.TryEject(harness, "cell_slot", null, out _)));
        await RunTicks((int) Math.Ceiling(6.1 / TickPeriod));
        Assert.That(mix.Volume, Is.EqualTo(FixedPoint2.New(14)));
    }

    [Test]
    public async Task HarnessToolSlotsRespectStockAndPoweredStrength()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        await Server.WaitAssertion(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var hammer = SEntMan.SpawnEntity("RMCSynthBreachingHammer", coords);
            var shotgun = SEntMan.SpawnEntity("WeaponShotgunM42A2", coords);
            var stocked = SEntMan.SpawnEntity("WeaponShotgunM890", coords);
            Assert.That(slots.TryInsert(harness, "shotgun", stocked, null), Is.False);
            Assert.That(slots.TryInsert(harness, "shotgun", shotgun, null));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, hammer), Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, hammer));
            Assert.That(slots.TryInsert(harness, "hammer", hammer, SPlayer));
            Assert.That(slots.TryEject(harness, "cell_slot", null, out _));
            Assert.That(slots.TryEject(harness, "hammer", null, out _));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, hammer), Is.False);
        });
    }

    [Test]
    public async Task WornHarnessDrawsShotgunAndHammerBeforeBootKnife()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        EntityUid shotgun = default, hammer = default, boots = default;
        var medicine = slots.GetItemOrNull(harness, "pressurized_reagent_canister");
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            shotgun = SEntMan.SpawnEntity("WeaponShotgunM42A2", coords);
            hammer = SEntMan.SpawnEntity("RMCSynthBreachingHammer", coords);
            boots = SEntMan.SpawnEntity("CMBootsBlackFilled", coords);
            Assert.That(inventory.TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(inventory.TryEquip(SPlayer, boots, "shoes"));
            Assert.That(slots.TryInsert(harness, "shotgun", shotgun, null));
            Assert.That(slots.TryInsert(harness, "hammer", hammer, null));
        });
        var knife = slots.GetItemOrNull(boots, "item");
        Assert.That(knife, Is.Not.Null);
        await RunTicks(8);
        await PressKey(CMKeyFunctions.CMHolsterSecondary);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(shotgun));
        await PressKey(CMKeyFunctions.CMHolsterSecondary);
        Assert.That(slots.GetItemOrNull(harness, "shotgun"), Is.EqualTo(shotgun));
        await PressKey(CMKeyFunctions.CMHolsterTertiary);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(hammer));
        await PressKey(CMKeyFunctions.CMHolsterTertiary);
        Assert.That(slots.GetItemOrNull(harness, "hammer"), Is.EqualTo(hammer));

        await Server.WaitAssertion(() =>
        {
            var interaction = SEntMan.System<SharedInteractionSystem>();
            Assert.That(interaction.AltInteract(SPlayer, harness));
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(shotgun));
            Assert.That(HandSys.TryDrop(SPlayer, shotgun));
            Assert.That(slots.TryEject(harness, "cell_slot", null, out _));
            Assert.That(interaction.AltInteract(SPlayer, harness));
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
            Assert.That(slots.GetItemOrNull(harness, "pressurized_reagent_canister"), Is.EqualTo(medicine));
        });
        await RunTicks(8);
        await PressKey(CMKeyFunctions.CMHolsterTertiary);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(knife));
        Assert.That(slots.GetItemOrNull(harness, "hammer"), Is.EqualTo(hammer));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SmokeSalvoUsesTwoPortsAndHonorsCollision(bool wall)
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var equipment = SEntMan.GetComponent<SichPoweredHarnessComponent>(harness);
        int LaunchSounds()
        {
            var count = 0;
            var query = SEntMan.AllEntityQueryEnumerator<AudioComponent, TransformComponent>();
            while (query.MoveNext(out var audio, out var xform))
            {
                if (xform.ParentUid == SPlayer && audio.FileName == "/Audio/Weapons/Guns/Gunshots/grenade_launcher.ogg")
                    count++;
            }
            return count;
        }

        void Fire(bool expected)
        {
            var before = LaunchSounds();
            var action = new SichHarnessSalvoEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseLocalEvent(harness, action);
            Assert.That(action.Handled, Is.EqualTo(expected));
            Assert.That(LaunchSounds() - before, Is.EqualTo(expected ? 1 : 0));
        }

        HashSet<Vector2i> SmokeTiles(string prototype)
        {
            var tiles = new HashSet<Vector2i>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID != prototype || xform.MapID != MapData.MapId)
                    continue;

                tiles.Add(MapSystem.TileIndicesFor(MapData.Grid, xform.Coordinates));
            }
            return tiles;
        }

        await Server.WaitAssertion(() =>
        {
            var tile = new Tile(TileMan[Plating].TileId);
            for (var x = -6; x <= 6; x++)
            for (var y = -2; y <= 7; y++)
                MapSystem.SetTile(MapData.Grid, new Vector2i(x, y), tile);

            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(SEntMan.GetComponent<ActionsComponent>(SPlayer).Actions, Does.Contain(equipment.SalvoAction));
            Transform.SetWorldRotation(SPlayer, Direction.North.ToAngle());
            if (wall)
            {
                SEntMan.SpawnEntity("WallSolid", MapData.GridCoords.Offset(new Vector2(1.5f, 1.5f)));
                foreach (var port in new[] { "salvo_l1", "salvo_r1", "salvo_l2", "salvo_r2" })
                {
                    Assert.That(slots.TryEject(harness, port, null, out _));
                    var smoke = SEntMan.SpawnEntity("CMGrenadeSmoke", MapData.GridCoords);
                    Assert.That(slots.TryInsert(harness, port, smoke, null), Is.True, port);
                }
            }
        });

        await RunTicks(8);
        var actionId = ToClient(SEntMan.GetNetEntity(equipment.SalvoAction!.Value));
        var buttons = UiMan.GetActiveUIWidgetOrNull<ActionsBar>()!.ActionsContainer;
        await ClickControl(buttons.GetButtons().Single(b => b.Action?.Owner == actionId));
        await RunSeconds(0.7f);
        await Server.WaitAssertion(() =>
        {
            var tiles = SmokeTiles("RMCSmoke");
            Assert.That(tiles.Contains(new Vector2i(-2, 2)), Is.True, "The left round reached its landing tile.");
            Assert.That(tiles.Contains(new Vector2i(2, 2)), Is.EqualTo(!wall), "The right round must stop on contact.");
            Assert.That(slots.GetItemOrNull(harness, "salvo_l1"), Is.Null);
            Assert.That(slots.GetItemOrNull(harness, "salvo_r1"), Is.Null);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var tiles = SmokeTiles("RMCSmoke");
            if (!wall)
            {
                for (var x = -2; x <= 2; x++)
                    Assert.That(tiles.Contains(new Vector2i(x, 2)), Is.True, $"Smoke gap on tile {x},2");
            }

            Assert.That(slots.TryEject(harness, "salvo_l2", null, out _));
            Fire(false);
            Assert.That(slots.GetItemOrNull(harness, "salvo_r2"), Is.Not.Null);
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var wrong = SEntMan.SpawnEntity("RMCGrenadeFlashBang", coords);
            Assert.That(slots.TryInsert(harness, "salvo_l1", wrong, null), Is.False);
            var m30 = SEntMan.SpawnEntity("RMCGrenadeWhitePhosphorus", coords);
            Assert.That(slots.TryInsert(harness, "salvo_l1", m30, null));
            Assert.That(slots.TryEject(harness, "salvo_r2", null, out _));
            var compound = SEntMan.SpawnEntity("RMCGrenadeWhitePhosphorusCompound", coords);
            Assert.That(slots.TryInsert(harness, "salvo_r2", compound, null));
            Fire(true);
        });
        await RunSeconds(0.7f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SmokeTiles("RMCSmokePhosphorusWeak"), Is.Not.Empty);
            Assert.That(SmokeTiles("RMCSmokePhosphorus"), Is.Not.Empty);
        });
    }

    [Test]
    public async Task DefibrillatorRechecksPowerAndUsesOnlyDedicatedTank()
    {
        var harness = ToServer(await SpawnTarget("SichArmorReinforcedSmartHarness"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var damage = SEntMan.System<DamageableSystem>();
        var mob = SEntMan.System<MobStateSystem>();
        var tank = slots.GetItemOrNull(harness, "epi_tank")!.Value;
        var normal = slots.GetItemOrNull(harness, "pressurized_reagent_canister")!.Value;
        Assert.That(solutions.TryGetSolution(tank, "beaker", out _, out var epi));
        Assert.That(solutions.TryGetSolution(normal, "beaker", out var reservoir, out var medicine));
        EntityUid? cell = null;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, harness, "outerClothing"));
            Assert.That(solutions.TryAddReagent(reservoir!.Value, "CMEpinephrine", 15));
            Assert.That(slots.TryEject(harness, "cell_slot", null, out cell));
            damage.TryChangeDamage(SPlayer, new DamageSpecifier { DamageDict = { ["Blunt"] = 400 } }, true);
            Assert.That(mob.IsDead(SPlayer));
        });
        await RunSeconds(12);
        Assert.That(epi!.Volume, Is.EqualTo(FixedPoint2.New(180)));
        await Server.WaitAssertion(() => Assert.That(slots.TryInsert(harness, "cell_slot", cell!.Value, null)));
        await RunSeconds(2);
        var defib = SEntMan.GetComponent<DefibrillatorComponent>(harness);
        Assert.That(defib.ChargeSoundEntity, Is.Not.Null);
        Assert.That(epi.Volume, Is.EqualTo(FixedPoint2.New(180)));
        await Server.WaitAssertion(() => Assert.That(slots.TryEject(harness, "cell_slot", null, out cell)));
        await RunSeconds(2);
        Assert.That(defib.ChargeSoundEntity, Is.Null);
        Assert.That(epi.Volume, Is.EqualTo(FixedPoint2.New(180)));
        await Server.WaitAssertion(() => Assert.That(slots.TryInsert(harness, "cell_slot", cell!.Value, null)));
        await RunSeconds(3);
        Assert.That(epi.Volume, Is.EqualTo(FixedPoint2.New(180)));
        await RunSeconds(3);
        Assert.That(epi.Volume, Is.EqualTo(FixedPoint2.New(179)));
        Assert.That(mob.IsDead(SPlayer));
        await RunSeconds(11);
        Assert.That(epi.Volume, Is.EqualTo(FixedPoint2.New(178)));
        Assert.That(medicine!.Volume, Is.EqualTo(FixedPoint2.New(15)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(slots.TryEject(harness, "epi_tank", null, out _));
            damage.SetAllDamage(SPlayer, SEntMan.GetComponent<DamageableComponent>(SPlayer), 0);
            Assert.That(slots.TryInsert(harness, "epi_tank", tank, null));
        });
        await RunSeconds(11);
        Assert.That(mob.IsDead(SPlayer), Is.False);
        var remaining = epi.Volume;
        await RunSeconds(11);
        Assert.That(epi.Volume, Is.EqualTo(remaining));
        Assert.That(medicine.Volume, Is.EqualTo(FixedPoint2.New(15)));
    }
}
