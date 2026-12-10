using System.Collections.Generic;
using UnityEngine;

/// <summary>A family of motion controllers the game can use as a pair (one per hand). Simulated = keyboard/gamepad stand-ins for development.</summary>
public enum ControllerFamily { JoyCon, ZapBox, Simulated }

/// <summary>
/// Buttons by position, so the same bindings work on any controller. On the right Joy-Con:
/// Up = X, Down = B, Left = Y, Right = A. On the left Joy-Con: the arrows.
/// </summary>
public enum MotionButton { Up, Down, Left, Right, Minus, Plus }

/// <summary>
/// One hand-held motion controller: a gyroscope, an accelerometer, buttons and optionally sticks
/// and rumble. Each backend (Joy-Con, ZapBox, ...) converts its readings into the conventions
/// below, so the motion code (sensor fusion, arm model, calibration) works unchanged for all.
///
/// Conventions (the Joy-Con's, as reported by the Switch input package):
/// angular velocity in degrees/second, acceleration in g (gravity included), both in the
/// controller's own sensor axes. A backend whose sensor axes differ remaps them.
/// </summary>
public abstract class MotionDevice
{
    public abstract ControllerFamily Family { get; }
    public abstract bool IsConnected { get; }
    public abstract string DisplayName { get; }
    public abstract bool IsLeftHand { get; }

    /// <summary>Angular velocity, degrees per second, sensor axes. Not bias-corrected.</summary>
    public abstract Vector3 AngularVelocity { get; }
    /// <summary>Acceleration in g including gravity, sensor axes.</summary>
    public abstract Vector3 Acceleration { get; }
    /// <summary>An orientation the device or its driver computes itself, for debug display only.</summary>
    public virtual Vector3? DriverOrientation => null;

    /// <summary>
    /// Stable id of this physical controller (serial number, Bluetooth address), or null while unknown.
    /// Used to remember per-controller tuning such as the gyro scale. Should not allocate per call.
    /// </summary>
    public virtual string UniqueId => null;
    /// <summary>
    /// Fastest rotation the gyro can report on one axis (degrees/second), 0 if unknown. A reading at
    /// this limit means the real rotation was faster and part of it was lost.
    /// </summary>
    public virtual float GyroRange => 0f;
    /// <summary>
    /// True when the gyro has no bias drift (simulated controllers). The motion code then skips its drift
    /// corrections (bias tracking while still, pulling the turn back to forward), which would only fight the input.
    /// </summary>
    public virtual bool HasDriftFreeGyro => false;

    public virtual bool HasPrimaryStick => false;
    public virtual bool HasSecondaryStick => false;
    /// <summary>The stick under the thumb, -1..1.</summary>
    public virtual Vector2 PrimaryStick => Vector2.zero;
    public virtual Vector2 SecondaryStick => Vector2.zero;

    /// <summary>
    /// A stick reading made safe for gameplay: NaN or infinite values (e.g. a Joy-Con stick read before
    /// its calibration arrives) become zero, and the result stays inside the unit circle.
    /// </summary>
    protected static Vector2 SafeStick(Vector2 value)
    {
        if (!float.IsFinite(value.x) || !float.IsFinite(value.y)) return Vector2.zero;
        return Vector2.ClampMagnitude(value, 1f);
    }

    public abstract bool IsPressed(MotionButton button);
    public abstract bool WasPressedThisFrame(MotionButton button);
    public abstract bool WasReleasedThisFrame(MotionButton button);

    /// <summary>
    /// True when the controller is built for one hand (Joy-Con L/R). False for identical controllers
    /// (ZapBox) that the player can hold in either hand: see <see cref="AssignHand"/>.
    /// </summary>
    public virtual bool HandIsFixed => true;
    /// <summary>Tells a controller without a fixed hand which hand holds it (its sensor axes depend on it).</summary>
    public virtual void AssignHand(bool leftHand) { }

    public virtual bool SupportsRumble => false;
    /// <summary>Starts a rumble; amplitudes 0-1. Devices without rumble ignore it.</summary>
    public virtual void Rumble(float lowBandAmplitude, float highBandAmplitude,
        float lowBandFrequency, float highBandFrequency) { }
    public virtual void StopRumble() { }
}

/// <summary>Finds and tracks the controllers of one family.</summary>
public interface IMotionDeviceProvider
{
    ControllerFamily Family { get; }
    /// <summary>Called once per frame before any device is read.</summary>
    void Tick();
    /// <summary>The controller for this hand in single-player games, or null. May be disconnected.</summary>
    MotionDevice GetDevice(bool leftHand);
    /// <summary>Every controller of this family seen this session (connected or not), for multiplayer.</summary>
    IReadOnlyList<MotionDevice> Devices { get; }
    /// <summary>How many controllers of this family the game wants connected (ZapBox stops scanning at that count).</summary>
    void SetWantedCount(int count);
    /// <summary>Disconnects a controller nobody holds and keeps it away until <see cref="ClearReleased"/> (no-op where the game can't disconnect).</summary>
    void Release(MotionDevice device);
    /// <summary>Lets released controllers connect again.</summary>
    void ClearReleased();
}
