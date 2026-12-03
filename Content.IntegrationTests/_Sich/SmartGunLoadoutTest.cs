using System.Linq;
using Content.Shared._Sich.SmartGun.Optics;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests._Sich;

[TestFixture]
public sealed class SmartGunLoadoutTest
{
    [Test]
    public async Task UniversalDrumsFitSmartgunWebbing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.ResolveDependency<IEntityManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var storage = entities.System<SharedStorageSystem>();
            var items = entities.System<SharedItemSystem>();
            var regular = entities.SpawnEntity("RMCMagazineSmartGun", map.GridCoords);
            var baseline = entities.GetComponent<ItemComponent>(regular);
            foreach (var (id, capacity) in new[]
                     {
                         ("RMCPouchDrumPMC", 3), ("RMCPouchMagazine", 3), ("RMCPouchMagazineLarge", 4),
                         ("CMBeltSmartGunOperator", 6), ("RMCBeltSmartGunOperatorPistol", 4),
                         ("RMCBeltSmartGunOperatorPistolPMC", 4),
                     })
            {
                var bag = entities.SpawnEntity(id, map.GridCoords);
                for (var i = 0; i <= capacity; i++)
                {
                    var drum = entities.SpawnEntity("SichSmartBeltDrum", map.GridCoords);
                    var item = entities.GetComponent<ItemComponent>(drum);
                    Assert.That(item.Size, Is.EqualTo(baseline.Size));
                    Assert.That(items.GetItemShape(item), Is.EqualTo(items.GetItemShape(baseline)));
                    Assert.That(items.GetItemShape(bag, drum), Is.EqualTo(items.GetItemShape(bag, regular)));
                    Assert.That(storage.Insert(bag, drum, out _, playSound: false), Is.EqualTo(i < capacity),
                        $"{id}, drum {i + 1}");
                }
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaseAndDualMagazineFeed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.ResolveDependency<IEntityManager>();
        var containers = entities.System<SharedContainerSystem>();
        var slots = entities.System<ItemSlotsSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            var kit = entities.SpawnEntity("SichRMCML86ArSmartGunEquipmentCase", map.GridCoords);
            var contents = containers.GetContainer(kit, StorageComponent.ContainerId).ContainedEntities;
            string Prototype(EntityUid uid) => entities.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID;
            Assert.That(contents.Select(Prototype), Is.EquivalentTo(new[]
            {
                "SichRMCSmartGunML86Ar", "SichRMCGlassesM52SmartGunSight", "SichCMArmorML86ArErgonomicHarness",
                "SichRMCAttachmentML86ArGrenadeLauncher", "RMCPowerCellSmartgun",
                "RMCMagazineSmartGun", "RMCMagazineSmartGun", "SichSmartBeltDrum", "SichSmartBeltLoader",
            }));

            var gun = contents.Single(id => Prototype(id) == "SichRMCSmartGunML86Ar");
            var spare = contents.First(id => Prototype(id) == "RMCMagazineSmartGun");
            var primary = containers.GetContainer(gun, "gun_magazine").ContainedEntities.Single();
            var gunComp = entities.GetComponent<GunComponent>(gun);
            var rate = gunComp.FireRateModified;
            GetAmmoCountEvent Ammo(EntityUid uid)
            {
                var ammo = new GetAmmoCountEvent();
                entities.EventBus.RaiseLocalEvent(uid, ref ammo);
                return ammo;
            }

            var full = Ammo(primary).Count;
            Assert.That(full, Is.Positive);
            Assert.That(Ammo(gun).Count, Is.EqualTo(full));
            Assert.That(slots.TryInsert(gun, "gun_magazine_secondary", spare, null), Is.True);
            Assert.That(Ammo(gun).Count, Is.EqualTo(2 * full));
            Assert.That(gunComp.FireRateModified, Is.EqualTo(2 * rate).Within(0.001f));

            var shots = new TakeAmmoEvent(2, [], map.GridCoords, null);
            entities.EventBus.RaiseLocalEvent(gun, shots);
            Assert.That(shots.Ammo, Has.Count.EqualTo(2));
            Assert.That(Ammo(primary).Count, Is.EqualTo(full - 1));
            Assert.That(Ammo(spare).Count, Is.EqualTo(full - 1));
            Assert.That(slots.TryEject(gun, "gun_magazine", null, out _), Is.True);
            Assert.That(gunComp.FireRateModified, Is.EqualTo(rate).Within(0.001f));
            var singleShot = new TakeAmmoEvent(1, [], map.GridCoords, null);
            entities.EventBus.RaiseLocalEvent(gun, singleShot);
            Assert.That(singleShot.Ammo, Has.Count.EqualTo(1));
            Assert.That(Ammo(gun).Count, Is.EqualTo(full - 2));
            Assert.That(Ammo(primary).Count, Is.EqualTo(full - 1));

            Assert.That(slots.TryEject(gun, "gun_magazine_secondary", null, out _), Is.True);
            Assert.That(Ammo(gun).Count, Is.Zero);
            Assert.That(gunComp.FireRateModified, Is.EqualTo(rate).Within(0.001f));
            Assert.That(slots.TryInsert(gun, "gun_magazine", primary, null), Is.True);
            Assert.That(Ammo(gun).Count, Is.EqualTo(full - 1));
            Assert.That(gunComp.FireRateModified, Is.EqualTo(rate).Within(0.001f));

            var marine = entities.SpawnEntity("CMMobHuman", map.GridCoords);
            var inventory = entities.System<InventorySystem>();
            var visor = contents.Single(id => Prototype(id) == "SichRMCGlassesM52SmartGunSight");
            Assert.That(inventory.TryEquip(marine, visor, "eyes", force: true), Is.True);
            var eye = entities.GetComponent<EyeComponent>(marine);
            var baseline = eye.PvsScale;
            var action = new SichSmartGunOpticsActionEvent { Performer = marine };
            entities.EventBus.RaiseLocalEvent(visor, action);
            Assert.That(action.Handled, Is.True);
            Assert.That(eye.PvsScale, Is.GreaterThan(baseline));
            Assert.That(inventory.TryUnequip(marine, "eyes", force: true), Is.True);
            Assert.That(eye.PvsScale, Is.EqualTo(baseline).Within(0.001f));
        });

        await pair.CleanReturnAsync();
    }
}
