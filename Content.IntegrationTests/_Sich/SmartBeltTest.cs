using System.Linq;
using System.Numerics;
using Content.Client._Sich.SmartGun.Belts;
using Robust.Client.UserInterface.Controls;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Atmos;
using Content.Shared.Explosion.Components;
using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._RMC14.Weapons.Ranged.Ammo.BulletBox;
using Content.Shared._Sich.SmartGun.Belts;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._Sich;

public sealed class SmartBeltTest : InteractionTest
{
    protected override string PlayerPrototype => "CMMobHuman";

    [Test]
    public async Task InspectAndReturnIndividualCartridge()
    {
        var drum = ToServer(await SpawnTarget("SichSmartBeltDrum"));
        var belt = SEntMan.GetComponent<SichBeltMagazineComponent>(drum);
        var verbs = SEntMan.System<SharedVerbSystem>();
        var ap = SmartRound.ArmorPiercing;
        Verb UnloadVerb() => verbs.GetLocalVerbs(drum, SPlayer, typeof(Verb)).Single(v => v.Text == Loc.GetString("gun-ballistic-cycle"));
        EntityUid extracted = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(UnloadVerb().Disabled);
            belt.Cycle = [SmartRound.Standard, SmartRound.Incendiary, ap, ap];
            belt.Remaining[(int) SmartRound.Standard] = 1;
            belt.Remaining[(int) ap] = 2;
            belt.Cursor = 3;
            SEntMan.Dirty(drum, belt);
            var unload = UnloadVerb();
            Assert.That(unload.Disabled, Is.False);
            verbs.ExecuteVerb(unload, SPlayer, drum);
            extracted = HandSys.GetActiveItem((SPlayer, Hands))!.Value;
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(extracted).EntityPrototype!.ID, Is.EqualTo(SmartAmmo.Get(ap).Cartridge.Id));
            Assert.That(belt.Count, Is.EqualTo(2));
            Assert.That(belt.NextSlot(), Is.Zero);
        });

        await RunTicks(5);
        await Interact();
        Assert.That(SEntMan.EntityExists(extracted), Is.False);
        Assert.That(belt.Count, Is.EqualTo(3));
        Assert.That(belt.NextSlot(), Is.EqualTo(3));
        await InteractUsing("SichCartridgeSmartHE");
        Assert.That(belt.Count, Is.EqualTo(3));
        var spent = ToServer(await PlaceInHands(SmartAmmo.Get(ap).Cartridge.Id));
        await Server.WaitPost(() => SEntMan.GetComponent<CartridgeAmmoComponent>(spent).Spent = true);
        await Interact();
        Assert.That(belt.Count, Is.EqualTo(3));
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.EqualTo(spent));

        await Pickup(SEntMan.GetNetEntity(drum));
        await UseInHand();
        Assert.That(belt.NextSlot(), Is.Zero);
        Assert.That(belt.Remaining[(int) ap], Is.EqualTo(1));
        await Server.WaitAssertion(() =>
        {
            verbs.ExecuteVerb(UnloadVerb(), SPlayer, drum);
            Assert.That(belt.NextSlot(), Is.EqualTo(2), "Skip the empty incendiary slot.");
            Assert.That(belt.Remaining[(int) SmartRound.Standard], Is.Zero);
            verbs.ExecuteVerb(UnloadVerb(), SPlayer, drum);
            Assert.That(belt.Count, Is.Zero);
            Assert.That(UnloadVerb().Disabled);
        });
    }

    [Test]
    public async Task ReturnLooseCartridgeToMatchingBox()
    {
        var box = ToServer(await SpawnTarget("SichBoxSmartAP"));
        var supply = SEntMan.GetComponent<BulletBoxComponent>(box);
        await Server.WaitPost(() => SEntMan.System<BulletBoxSystem>().TrySetAmount((box, supply), 0));
        await InteractUsing("SichCartridgeSmartHE");
        Assert.That(supply.Amount, Is.Zero);
        var spent = ToServer(await PlaceInHands("SichCartridgeSmartAP"));
        await Server.WaitPost(() => SEntMan.GetComponent<Content.Shared.Weapons.Ranged.Components.CartridgeAmmoComponent>(spent).Spent = true);
        await Interact();
        Assert.That(supply.Amount, Is.Zero);
        await InteractUsing("SichCartridgeSmartAP");
        Assert.That(supply.Amount, Is.EqualTo(1));
    }

    [Test]
    public async Task ConfigureAttachFillAndFeed()
    {
        var loader = await PlaceInHands("SichSmartBeltLoader");
        Target = loader;
        await Activate(loader);
        var key = BeltLoaderUiKey.Key;
        SmartRound[] cycle = [SmartRound.Standard, SmartRound.ArmorPiercing, SmartRound.Explosive, SmartRound.ArmorPiercing, SmartRound.Incendiary];
        const int ink = 0x684BAB;
        var preset = new BeltPreset { Name = "Фіолетова", Cycle = cycle[1..], MarkRgb = ink };
        await SendBui(key, new ApplyBeltPresetMessage(2, preset));
        await SendBui(key, new ApplyBeltPresetMessage(1, new BeltPreset { Name = "Invalid", Cycle = [] }));
        var machine = SEntMan.GetComponent<SichBeltLoaderComponent>(ToServer(loader));
        Assert.That(machine.ActiveSlot, Is.EqualTo(2));
        Assert.That(machine.GetPreset(2).Name, Is.EqualTo(preset.Name));
        Assert.That(machine.GetPreset(0).Cycle, Is.EqualTo(new[] { SmartRound.Standard }));
        var panel = UiMan.WindowRoot.Children.OfType<BeltLoaderPanel>().Single();
        var pointerY = panel.GlobalRect.Bottom;
        Assert.That(panel.Width, Is.Positive);
        await ClickControl(GetControlFromField<Button>("_first", panel));
        var choices = GetControlFromField<GridContainer>("_choices", panel);
        // The panel grows upward when the palette opens. Allow its hand anchor
        // and the UI layout pass to settle before sampling click coordinates.
        await RunTicks(5);
        Assert.That(choices.Visible);
        Assert.That(panel.GlobalRect.Bottom, Is.EqualTo(pointerY).Within(1));
        Assert.That(choices.Children.First().Width, Is.Positive);
        await ClickControl(choices.Children.First());
        var sequence = GetControlFromField<GridContainer>("_belt", panel);
        Assert.That(sequence.ChildCount, Is.EqualTo(cycle.Length));
        await RunTicks(5);
        await ClickControl(GetControlFromField<Button>("_save", panel));
        await RunTicks(15);
        Assert.That(machine.GetPreset(2).Cycle, Is.EqualTo(cycle));
        Assert.That(panel.Parent, Is.Null);
        var drum = await SpawnTarget("SichSmartBeltDrum");
        await Interact();
        var mag = ToServer(drum);
        var belt = SEntMan.GetComponent<SichBeltMagazineComponent>(mag);
        Assert.That(belt.MarkRgb, Is.EqualTo(ink));
        Assert.That(belt.Cycle, Is.EqualTo(cycle));
        Assert.That(belt.FreeSlots(SmartRound.ArmorPiercing), Is.EqualTo(200));
        await Pickup(drum, deleteHeld: false);

        var boxSys = SEntMan.System<BulletBoxSystem>();
        var appearance = SEntMan.System<SharedAppearanceSystem>();
        foreach (var (boxId, amount) in new[] { ("RMCBoxBulletsSmartGun", 1), ("SichBoxSmartIncendiary", 3), ("SichBoxSmartHE", 1), ("SichBoxSmartAP", 3) })
        {
            var box = ToServer(await SpawnTarget(boxId));
            var supply = SEntMan.GetComponent<BulletBoxComponent>(box);
            await Server.WaitPost(() => boxSys.TrySetAmount((box, supply), amount));
            await Interact();
            Assert.That(supply.Amount, Is.Zero);
            if (boxId == "SichBoxSmartAP")
            {
                await Server.WaitAssertion(() =>
                {
                    boxSys.TrySetAmount((box, supply), supply.Max - 1);
                    var verbs = new GetVerbsEvent<AlternativeVerb>(SPlayer, box, mag, null, true, true, true, []);
                    SEntMan.EventBus.RaiseLocalEvent(box, verbs);
                    var transfer = verbs.Verbs.Single(v => v.Text == Loc.GetString("rmc-bullet-box-transferto"));
                    Assert.That(transfer.Disabled, Is.False);
                    transfer.Act!.Invoke();
                });
                await RunTicks(1);
                await AwaitDoAfters();
                Assert.That(supply.Amount, Is.EqualTo(supply.Max));
                Assert.That(belt.Remaining[(int) SmartRound.ArmorPiercing], Is.EqualTo(2));
                Assert.That(belt.Remaining[(int) SmartRound.Incendiary], Is.EqualTo(3));
                await Server.WaitPost(() => boxSys.TrySetAmount((box, supply), 1));
                await Interact();
                Assert.That(belt.Remaining[(int) SmartRound.ArmorPiercing], Is.EqualTo(3));
            }
            if (boxId == "RMCBoxBulletsSmartGun")
                Assert.That(appearance.TryGetData<int>(mag, SmartAmmoVisual.MarkRgb, out var standard) && standard == -1);
        }

        var slots = SEntMan.System<ItemSlotsSystem>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(appearance.TryGetData<int>(mag, SmartAmmoVisual.MarkRgb, out var marked) && marked == ink);
            Assert.That(belt.Count, Is.EqualTo(8));
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.GetContainer(mag, SichBeltMagazineComponent.LoaderSlot).ContainedEntities.Single(), Is.EqualTo(ToServer(loader)));
            var gun = SEntMan.SpawnEntity("SichRMCSmartGunML86Ar", MapData.GridCoords);
            Assert.That(slots.TryInsert(gun, "gun_magazine_secondary", mag, null), Is.False);
            Assert.That(slots.TryEject(mag, SichBeltMagazineComponent.LoaderSlot, SPlayer, out _));
            Assert.That(slots.TryInsert(mag, SichBeltMagazineComponent.LoaderSlot, ToServer(loader), SPlayer), Is.False);
            Assert.That(slots.TryInsert(gun, "gun_magazine_secondary", mag, null));

            var expected = new[] { SmartRound.Standard, SmartRound.ArmorPiercing, SmartRound.Explosive, SmartRound.ArmorPiercing,
                SmartRound.Incendiary, SmartRound.ArmorPiercing, SmartRound.Incendiary, SmartRound.Incendiary };
            // A full primary and an eight-round secondary must alternate immediately.
            foreach (var kind in expected)
            {
                var take = new TakeAmmoEvent(2, [], MapData.GridCoords, null);
                SEntMan.EventBus.RaiseLocalEvent(gun, take);
                var actual = take.Ammo.Select(a => SEntMan.GetComponent<MetaDataComponent>(a.Entity!.Value).EntityPrototype!.ID);
                Assert.That(actual, Is.EqualTo(new[] { "CMCartridgeSmartGun10x30mm", SmartAmmo.Get(kind).Cartridge.Id }));
            }
            Assert.That(appearance.TryGetData<int>(mag, SmartAmmoVisual.MarkRgb, out marked) && marked == -1);
            Assert.That(belt.Count, Is.Zero);
            Assert.That(belt.NextSlot(), Is.EqualTo(-1));
        });
    }

    [TestCase(SmartRound.ArmorPiercing)]
    [TestCase(SmartRound.Explosive)]
    [TestCase(SmartRound.Incendiary)]
    public async Task CartridgeHitsBoiler(SmartRound kind)
    {
        var gun = ToServer(await PlaceInHands("SichRMCSmartGunML86Ar"));
        var from = SEntMan.GetCoordinates(PlayerCoords);
        var to = SEntMan.GetCoordinates(TargetCoords);
        EntityUid xeno = default;
        EntityUid bullet = default;
        EntityUid bystander = default;
        await Server.WaitAssertion(() =>
        {
            xeno = SEntMan.SpawnEntity("RMCXenoBoiler", to);
            if (kind == SmartRound.Explosive)
                bystander = SEntMan.SpawnEntity("RMCTargetHuman", to.Offset(Vector2.UnitY));

            var guns = SEntMan.System<SharedGunSystem>();
            var cartridge = SEntMan.SpawnEntity(SmartAmmo.Get(kind).Cartridge, from);
            var bullets = guns.Shoot(gun, SEntMan.GetComponent<GunComponent>(gun),
                [(cartridge, guns.EnsureShootable(cartridge))], from, to, out _, SPlayer);
            bullet = bullets!.Single();
            var body = SEntMan.GetComponent<PhysicsComponent>(bullet);
            Assert.That(body.LinearVelocity.X, Is.Positive);
            // Exercise the impact without a random miss from the unwielded gun's spread.
            var direction = Transform.GetWorldPosition(xeno) - Transform.GetWorldPosition(bullet);
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(bullet,
                Vector2.Normalize(direction) * body.LinearVelocity.Length(), body: body);
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(bullet).Shooter, Is.EqualTo(SPlayer));
            if (kind == SmartRound.ArmorPiercing)
                Assert.That(SEntMan.GetComponent<CMArmorPiercingComponent>(bullet).Amount, Is.EqualTo(40));
            if (kind == SmartRound.Explosive)
                Assert.That(SEntMan.HasComponent<ExplosiveComponent>(bullet), Is.False);
        });

        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            var shotPosition = SEntMan.EntityExists(bullet) ? Transform.GetMapCoordinates(bullet).ToString() : "spent";
            Assert.That(SEntMan.GetComponent<DamageableComponent>(xeno).TotalDamage.Float(), Is.Positive,
                $"Projectile {shotPosition}, target {Transform.GetMapCoordinates(xeno)}");
            if (kind == SmartRound.Incendiary)
                Assert.That(SEntMan.System<SharedRMCFlammableSystem>().IsOnFire(xeno));
            if (kind == SmartRound.Explosive)
                Assert.That(SEntMan.GetComponent<DamageableComponent>(bystander).TotalDamage.Float(), Is.Zero);
        });
    }

    [TestPrototypes]
    private const string ImmuneArmorPrototype = """
        - type: entity
          parent: RMCArmorVest
          id: SichTestArmorImmuneToAP
          components:
          - type: CMArmor
            immuneToAP: true
        """;

    [Test]
    public async Task ApheBonusRequiresFullPenetrationOfPositiveArmor()
    {
        await Server.WaitAssertion(() =>
        {
            var from = MapData.GridCoords;
            var to = from.Offset(Vector2.UnitX);
            var shooter = SEntMan.SpawnEntity(null, from);
            var aphe = SEntMan.SpawnEntity("SichBulletSmartHE", from);
            var ap = SEntMan.SpawnEntity("SichBulletSmartAP", from);

            float Impact(EntityUid target, EntityUid bullet)
            {
                var damage = SEntMan.GetComponent<ProjectileComponent>(bullet).Damage;
                var hit = new DamageModifyEvent(damage, shooter, bullet);
                SEntMan.EventBus.RaiseLocalEvent(target, hit);
                return hit.Damage["Piercing"].Float();
            }

            var human = SEntMan.SpawnEntity("CMMobHuman", to);
            Assert.That(Impact(human, aphe), Is.EqualTo(36));
            var vest = SEntMan.SpawnEntity("RMCArmorVest", to);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(human, vest, "outerClothing", force: true));
            Assert.That(Impact(human, aphe), Is.EqualTo(54));
            Assert.That(Impact(human, ap), Is.EqualTo(29));

            // Some targets have both native armor and the component that relays worn armor.
            SEntMan.EnsureComponent<CMArmorComponent>(human);
            Assert.That(Impact(human, aphe), Is.EqualTo(54));
            var immune = SEntMan.SpawnEntity("SichTestArmorImmuneToAP", to);
            Assert.That(Impact(immune, aphe), Is.LessThan(36));

            var charger = SEntMan.SpawnEntity("RMCXenoCrusherCharger", to);
            Transform.SetWorldRotation(charger, Direction.East.ToAngle()); // rear: 20
            Assert.That(Impact(charger, aphe), Is.EqualTo(54));
            Transform.SetWorldRotation(charger, Direction.North.ToAngle()); // side: 35
            var side = Impact(charger, aphe);
            Assert.That(side, Is.LessThan(36));
            Transform.SetWorldRotation(charger, Direction.West.ToAngle()); // front: 50
            Assert.That(Impact(charger, aphe), Is.LessThan(side));
        });
    }

    [Test]
    public async Task ExpandingImpactFollowsTargetMovement()
    {
        await Server.WaitAssertion(() =>
        {
            var from = MapData.GridCoords;
            var to = from.Offset(Vector2.UnitX);
            var gun = SEntMan.SpawnEntity("SichRMCSmartGunML86Ar", from);
            var xeno = SEntMan.SpawnEntity("RMCXenoBoiler", to);
            var guns = SEntMan.System<SharedGunSystem>();
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var projectiles = SEntMan.System<SharedProjectileSystem>();
            foreach (var (velocity, expected) in new[]
                     {
                         (new Vector2(3, 0), new Vector2(4.5f, 0)),
                         (new Vector2(-3, 0), new Vector2(-1.5f, 0)),
                         (new Vector2(-0.5f, 0), Vector2.Zero),
                         (new Vector2(0, 3), new Vector2(0, 3)),
                         (Vector2.Zero, Vector2.Zero),
                     })
            {
                var cartridge = SEntMan.SpawnEntity(SmartAmmo.Get(SmartRound.Expanding).Cartridge, from);
                var bullet = guns.Shoot(gun, SEntMan.GetComponent<GunComponent>(gun),
                    [(cartridge, guns.EnsureShootable(cartridge))], from, to, out _, SPlayer)!.Single();
                physics.SetLinearVelocity(bullet, Vector2.UnitX * 10);
                physics.SetLinearVelocity(xeno, velocity);
                projectiles.ProjectileCollide((bullet, SEntMan.GetComponent<ProjectileComponent>(bullet),
                    SEntMan.GetComponent<PhysicsComponent>(bullet)), xeno);
                Assert.That(Vector2.Distance(SEntMan.GetComponent<PhysicsComponent>(xeno).LinearVelocity, expected),
                    Is.LessThan(0.01f));
            }
        });
    }
}
