using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Third-person orbit camera behind the player. Move the mouse to look around;
    /// the player walks relative to where the camera faces. Never dips below the floor, and pulls in
    /// when a wall or pillar is in the way, so it never leaves the room.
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
        public float WallRadius = 0.35f;     // keeps this far from walls
        public float MinDistance = 3f;       // when squeezed closer than this, rise up and look down instead
        public float FieldOfView = 60f;
        public float DashWiden = 7f;         // extra degrees of view during a dash
        public float ReturnSmooth = 5f;      // how quickly it backs out again once there is room

        const float NearClip = 0.1f;         // small enough to never cut into a wall at WallRadius

        float pitch = 20f;
        bool userFreedMouse;

        // Smoothed copies, so walls can be checked against where the camera really is.
        Vector3 smoothPivot;
        Camera cam;
        float smoothYaw, smoothPitch, reach;

        /// <summary>Starts following a new player from right behind it, without gliding over from the old one.</summary>
        public void Follow(Transform target)
        {
            Target = target;
            Yaw = target.eulerAngles.y;
            pitch = 20f;
            cam = GetComponent<Camera>();
            cam.nearClipPlane = NearClip;
            cam.fieldOfView = FieldOfView;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            reach = top = float.MaxValue;
            Place(1f, 1f);
        }

        // Set every frame by RoomChain: corridors are narrow and have a low ceiling.
        float reachLimit = float.MaxValue, heightLimit = float.MaxValue;
        float top = float.MaxValue;

        public void Limit(float maxReach, float maxHeight)
        {
            reachLimit = maxReach;
            heightLimit = maxHeight;
        }

        /// <summary>Moves along when the room is swapped, so the picture doesn't change.</summary>
        public void Warp(System.Func<Vector3, Vector3> map, float turn)
        {
            float y = smoothPivot.y;
            smoothPivot = map(smoothPivot);
            smoothPivot.y = y;
            Yaw += turn;
            smoothYaw += turn;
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

            Place(1f - Mathf.Exp(-PositionSmooth * dt), 1f - Mathf.Exp(-ReturnSmooth * dt));

            // Widen quickly, settle slowly.
            bool dashing = GameManager.I != null && GameManager.I.Player.IsDashing;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, FieldOfView + (dashing ? DashWiden : 0f), 1f - Mathf.Exp(-(dashing ? 20f : 6f) * dt));
        }

        void Place(float follow, float backOut)
        {
            var pivot = Target.position + Vector3.up * LookHeight;
            smoothPivot = Vector3.Lerp(smoothPivot, pivot, follow);
            smoothYaw = Mathf.LerpAngle(smoothYaw, Yaw, follow);
            smoothPitch = Mathf.Lerp(smoothPitch, pitch, follow);

            // The pivot trails the player a little, which could cut a corner: keep it inside too.
            var center = RoomShape.Current.CameraPushInside(smoothPivot, WallRadius + 0.05f);

            // How far back can it go before a wall? Pull in at once, back out gently.
            var back = Quaternion.Euler(0f, smoothYaw, 0f) * Vector3.back;
            float wanted = Mathf.Cos(smoothPitch * Mathf.Deg2Rad) * Distance;
            float free = Mathf.Min(reachLimit, RoomShape.Current.CameraCast(center, back, wanted, WallRadius));
            reach = free < reach ? free : Mathf.Lerp(reach, free, backOut);

            float up = Mathf.Sin(smoothPitch * Mathf.Deg2Rad) * Distance * (reach / wanted);
            if (reach < MinDistance) up = Mathf.Max(up, Mathf.Sqrt(MinDistance * MinDistance - reach * reach));

            var pos = center + back * reach + Vector3.up * up;

            // Stay under the ceiling, also when a jump lifts the player. Down at once, up again gently.
            float ceiling = Mathf.Min(heightLimit, RoomBuilder.WallHeight - 0.7f);
            if (RoomShape.Current.PassageAt(pos) != null) ceiling = RoomBuilder.DoorHeight - 0.4f;
            top = ceiling < top ? ceiling : Mathf.Lerp(top, ceiling, backOut);
            center.y = Mathf.Min(center.y, top - 0.2f);
            pos.y = Mathf.Clamp(pos.y, WorldTerrain.Height(pos.x, pos.z) + 0.8f, top);
            transform.position = pos;
            float lookDown = Mathf.Atan2(pos.y - center.y, Mathf.Max(reach, 0.01f)) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(lookDown, smoothYaw, 0f);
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
