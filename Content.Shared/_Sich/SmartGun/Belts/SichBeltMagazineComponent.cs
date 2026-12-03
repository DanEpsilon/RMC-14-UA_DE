using System.Linq;
using Robust.Shared.GameStates;

namespace Content.Shared._Sich.SmartGun.Belts;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SichBeltMagazineComponent : Component
{
    public const string LoaderSlot = "sich_belt_loader";

    [DataField]
    public int Capacity = 500;

    [DataField, AutoNetworkedField]
    public SmartRound[] Cycle = [];

    // Each count covers the earliest matching slots of that type. Empty suffixes
    // are implicit, including a partial last repeat at the physical belt end.
    [DataField, AutoNetworkedField]
    public int[] Remaining = new int[SmartAmmo.TypeCount];

    [DataField, AutoNetworkedField]
    public int Cursor;

    [DataField, AutoNetworkedField]
    public int MarkRgb = -1;

    public int Count => Remaining.Sum();

    public int FreeSlots(SmartRound kind)
    {
        if (Cycle.Length == 0)
            return 0;

        var quota = 0;
        for (var slot = 0; slot < Cycle.Length; slot++)
        {
            if (Cycle[slot] == kind)
                quota += Capacity / Cycle.Length + (slot < Capacity % Cycle.Length ? 1 : 0);
        }

        return quota - Remaining[(int) kind];
    }

    public int NextSlot()
    {
        for (var offset = 0; offset < Cycle.Length; offset++)
        {
            var slot = (Cursor + offset) % Cycle.Length;
            if (Remaining[(int) Cycle[slot]] > 0)
                return slot;
        }

        return -1;
    }
}
