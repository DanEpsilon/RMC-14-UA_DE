using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.StatusEffect;
using Content.Shared.Actions;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._Sich.SmartGun.Harness;

public sealed partial class SichHarnessSalvoEvent : InstantActionEvent;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SichHarnessStrengthComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool CanStabilize;
}

[ByRefEvent]
public record struct SichHarnessStabilizeEvent(bool Paid);

[RegisterComponent, NetworkedComponent]
public sealed partial class SichHarnessEquipmentComponent : Component;

public sealed class SichHarnessEquipmentSystem : EntitySystem
{
    [Dependency] private readonly AttachableHolderSystem _attachments = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly INetManager _net = default!;

    public static string? SalvoProjectile(string? round) => round switch
    {
        "RMC40MMGrenadeM74AGMS" => "SichHarnessSmokeProjectile",
        "CMGrenadeSmoke" => "SichHarnessM40SmokeProjectile",
        "RMCGrenadeWhitePhosphorus" => "SichHarnessPhosphorusProjectile",
        "RMCGrenadeWhitePhosphorusCompound" => "SichHarnessPhosphorusCompoundProjectile",
        _ => null,
    };

    public override void Initialize()
    {
        SubscribeLocalEvent<SichHarnessEquipmentComponent, ContainerIsInsertingAttemptEvent>(OnInsert);
        SubscribeLocalEvent<SichHarnessStrengthComponent, RMCStatusEffectTimeEvent>(OnStatusEffect);
    }

    private void OnStatusEffect(Entity<SichHarnessStrengthComponent> ent, ref RMCStatusEffectTimeEvent args)
    {
        if (args.Cancelled || args.Key != "KnockedDown" || !ent.Comp.CanStabilize ||
            !_inventory.TryGetSlotEntity(ent, "outerClothing", out var harness))
            return;

        // Predict from the replicated charge threshold. The server pays once per actual application.
        var stabilization = new SichHarnessStabilizeEvent(_net.IsClient);
        RaiseLocalEvent(harness.Value, ref stabilization);
        args.Cancelled = stabilization.Paid;
    }

    private void OnInsert(Entity<SichHarnessEquipmentComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        var item = args.EntityUid;
        var id = MetaData(item).EntityPrototype?.ID;
        var allowed = args.Container.ID switch
        {
            "salvo_l1" or "salvo_r1" or "salvo_l2" or "salvo_r2" => SalvoProjectile(id) != null,
            "hammer" => id == "RMCSynthBreachingHammer",
            // New guns may not have a stock container until their first attachment.
            "shotgun" => _attachments.HasSlot(item, "rmc-aslot-stock") &&
                         (!_containers.TryGetContainer(item, "rmc-aslot-stock", out var stock) || stock.Count == 0),
            _ => true,
        };
        if (!allowed)
            args.Cancel();
    }
}
