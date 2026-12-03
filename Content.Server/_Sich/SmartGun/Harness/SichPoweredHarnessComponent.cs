using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sich.SmartGun.Harness;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SichPoweredHarnessComponent : Component
{
    [DataField] public float PoweredSpeed = 0.95f;
    [DataField] public float UnpoweredSpeed = 0.4f;
    [DataField] public float InjectionCharge = 10f;
    [DataField] public float StabilizationChargeFraction = 0.02f;
    [DataField] public TimeSpan InjectionInterval = TimeSpan.FromSeconds(5);
    [DataField] public TimeSpan RevivalInterval = TimeSpan.FromSeconds(10);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? NextRevival;

    [DataField] public bool ChargingDefib;
    [DataField] public SoundSpecifier SalvoSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/grenade_launcher.ogg");
    [DataField] public EntityUid? SalvoAction;
    [DataField] public int Dose = 5;
    [DataField] public int TargetVolume = 10;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextInjection;
}
