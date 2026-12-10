using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

/// <summary>
/// How long nobody has touched anything: any key, mouse movement, click or tap, gamepad button or
/// stick, or any button or stick of a motion controller (moving a Joy-Con around doesn't count, so a
/// controller left on a table doesn't keep the game awake). Loading a scene counts as activity.
/// Menus read <see cref="SecondsIdle"/> every frame; reading it is what checks the input.
/// </summary>
public static class InputActivity
{
    private const float StickThreshold = 0.3f;

    private static float lastActivity;
    private static int polledFrame = -1;
    private static readonly List<MotionDevice> devices = new List<MotionDevice>();
    private static readonly MotionButton[] buttons = (MotionButton[])System.Enum.GetValues(typeof(MotionButton));

    /// <summary>Seconds since the last input (unscaled time).</summary>
    public static float SecondsIdle
    {
        get
        {
            Poll();
            return Time.unscaledTime - lastActivity;
        }
    }

    /// <summary>Counts as input now (e.g. when a menu appears).</summary>
    public static void MarkActive() => lastActivity = Time.unscaledTime;

    private static void Poll()
    {
        if (polledFrame == Time.frameCount) return;
        polledFrame = Time.frameCount;
        if (AnyInput()) lastActivity = Time.unscaledTime;
    }

    private static bool AnyInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.isPressed) return true;

        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.scroll.ReadValue().sqrMagnitude > 0.01f
                              || mouse.leftButton.isPressed || mouse.rightButton.isPressed)) return true;

        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed) return true;

        foreach (Gamepad gamepad in Gamepad.all)
        {
            if (gamepad.leftStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold) return true;
            if (gamepad.rightStick.ReadValue().sqrMagnitude > StickThreshold * StickThreshold) return true;
            foreach (InputControl control in gamepad.allControls)
                if (control is ButtonControl button && !control.synthetic && button.isPressed) return true;
        }

        ControllerHub.GetConnectedDevices(devices);
        foreach (MotionDevice device in devices)
        {
            foreach (MotionButton button in buttons)
                if (device.IsPressed(button)) return true;
            if (PlayerRigBuilder.StickWithDeadzone(device, StickThreshold) != Vector2.zero) return true;
        }
        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lastActivity = 0f;
        polledFrame = -1;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => MarkActive();
}
