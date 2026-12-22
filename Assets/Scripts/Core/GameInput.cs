using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SwarmRogue
{
    /// <summary>Works with both the new Input System and the old Input Manager.</summary>
    public static class GameInput
    {
        public static Vector2 Move()
        {
#if ENABLE_INPUT_SYSTEM
            Vector2 v = Vector2.zero;
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1;
            }
            var g = Gamepad.current;
            if (g != null && g.leftStick.ReadValue().sqrMagnitude > 0.04f) v = g.leftStick.ReadValue();
            return Vector2.ClampMagnitude(v, 1f);
#else
            return Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
#endif
        }

        /// <summary>Space, or the south button (A / Cross).</summary>
        public static bool JumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }

        /// <summary>Shift, or the right trigger. In the air this is the slam.</summary>
        public static bool DashPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return (k != null && (k.leftShiftKey.wasPressedThisFrame || k.rightShiftKey.wasPressedThisFrame))
                || (Gamepad.current != null && Gamepad.current.rightTrigger.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift);
#endif
        }

        /// <summary>-1 or 1 when moving left or right in a menu this frame: arrow keys, d-pad or left stick.</summary>
        public static int MenuMove()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            var g = Gamepad.current;
            bool left = (k != null && k.leftArrowKey.wasPressedThisFrame)
                || (g != null && (g.dpad.left.wasPressedThisFrame || g.leftStick.left.wasPressedThisFrame));
            bool right = (k != null && k.rightArrowKey.wasPressedThisFrame)
                || (g != null && (g.dpad.right.wasPressedThisFrame || g.leftStick.right.wasPressedThisFrame));
#else
            bool left = Input.GetKeyDown(KeyCode.LeftArrow), right = Input.GetKeyDown(KeyCode.RightArrow);
#endif
            return (right ? 1 : 0) - (left ? 1 : 0);
        }

        /// <summary>Enter, or the south button (A / Cross).</summary>
        public static bool ConfirmPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))
                || (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Return);
#endif
        }

        /// <summary>Debug: enemies on or off. F1, or d-pad down.</summary>
        public static bool ToggleEnemiesPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.dpad.down.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.F1);
#endif
        }

        /// <summary>Debug: beat the current room at once. F2, or d-pad up.</summary>
        public static bool ClearRoomPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.dpad.up.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.F2);
#endif
        }

        /// <summary>Camera look this frame in degrees (mouse, or right stick on a gamepad). x = yaw, y = pitch.</summary>
        public static Vector2 Look(float mouseSensitivity, float stickDegreesPerSecond)
        {
#if ENABLE_INPUT_SYSTEM
            Vector2 v = Vector2.zero;
            if (Mouse.current != null) v += Mouse.current.delta.ReadValue() * mouseSensitivity;
            var g = Gamepad.current;
            if (g != null) v += g.rightStick.ReadValue() * stickDegreesPerSecond * Time.unscaledDeltaTime;
            return v;
#else
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * mouseSensitivity * 20f;
#endif
        }

        public static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        public static bool ClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        /// <summary>Returns 0, 1 or 2 when the player presses 1, 2 or 3 this frame, otherwise -1.</summary>
        public static int ChoicePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return -1;
            if (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame) return 0;
            if (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame) return 1;
            if (k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame) return 2;
            return -1;
#else
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) return 0;
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) return 1;
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) return 2;
            return -1;
#endif
        }

        /// <summary>R, or Start / Menu on a gamepad.</summary>
        public static bool RestartPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }

        /// <summary>Debug: rebuild with a new seed. N, or Select / View on a gamepad.</summary>
        public static bool NewSeedPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame)
                || (Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.N);
#endif
        }
    }
}
