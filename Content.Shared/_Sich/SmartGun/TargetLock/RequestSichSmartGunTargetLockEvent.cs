using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sich.SmartGun.TargetLock;

[Serializable, NetSerializable]
public sealed class RequestSichSmartGunTargetLockEvent : EntityEventArgs
{
    public NetEntity Gun;
    public NetEntity? Target;
}

[Serializable, NetSerializable]
public sealed class RequestSichSmartGunCursorEvent : EntityEventArgs
{
    public NetEntity Gun;
    public MapCoordinates? Cursor;
}
