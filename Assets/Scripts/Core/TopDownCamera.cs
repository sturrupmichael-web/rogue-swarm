using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Third-person orbit camera behind the player. Move the mouse to look around;
    /// the player walks relative to where the camera faces. Never dips below the hills.
    /// Esc frees the mouse, click the game view to grab it again.
    /// (Class name kept so existing scenes still find it.)
    /// </summary>
    public class TopDownCamera : MonoBehaviour
    {
        /// <summary>Which way the camera faces on the ground (degrees). The player moves relative to this.</summary>
        public static float Yaw { get; private set; }

        public Transform Target;
        public float Distance = 7f;          // how far from the player
        public float LookHeight = 1.5f;      // orbit around this point above the player's feet
        public float MouseSensitivity = 0.12f;
        public float StickSpeed = 180f;      // degrees per second on a gamepad's right stick
        public bool InvertY = false;
        public float MinPitch = -10f;
        public float MaxPitch = 60f;
        public float PositionSmooth = 14f;

        float pitch = 20f;
        bool userFreedMouse;

        void Start()
        {
            if (Target == null) return;
            Yaw = Target.eulerAngles.y;
            Place(1f);
        }

        void LateUpdate()
        {
            if (Target == null) return;
            float dt = Time.unscaledDeltaTime;

            UpdateCursor();
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                var look = GameInput.Look(MouseSensitivity, StickSpeed);
                Yaw += look.x;
                pitch = Mathf.Clamp(pitch + (InvertY ? look.y : -look.y), MinPitch, MaxPitch);
            }

            Place(1f - Mathf.Exp(-PositionSmooth * dt));
        }

        void Place(float t)
        {
            var pivot = Target.position + Vector3.up * LookHeight;
            var rot = Quaternion.Euler(pitch, Yaw, 0f);
            var goal = pivot + rot * Vector3.back * Distance;
            // Keep the camera above the ground when the player is in front of a hill.
            float ground = WorldTerrain.Height(goal.x, goal.z) + 0.8f;
            if (goal.y < ground) goal.y = ground;

            transform.position = Vector3.Lerp(transform.position, goal, t);
            var dir = pivot - transform.position;
            if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        /// <summary>Grab the mouse during play; free it for menus, game over, or when the player presses Esc.</summary>
        void UpdateCursor()
        {
            var gm = GameManager.I;
            bool inMenu = gm != null && (gm.IsLevelingUp || gm.IsGameOver);

            if (GameInput.EscapePressed()) userFreedMouse = true;
            else if (userFreedMouse && !inMenu && GameInput.ClickPressed()) userFreedMouse = false;

            bool wantLocked = !inMenu && !userFreedMouse;
            var state = wantLocked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != state)
            {
                Cursor.lockState = state;
                Cursor.visible = !wantLocked;
            }
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
