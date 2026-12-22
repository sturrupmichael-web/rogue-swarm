using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// The only place allowed to touch Time.timeScale. Menus set Paused, a perfect dodge asks for slow motion,
    /// and a pause always wins: slow motion waits while paused and carries on afterwards.
    /// </summary>
    public static class TimeControl
    {
        static float slowLeft;
        static float slowScale = 1f;
        static bool paused;

        public static bool Paused
        {
            get => paused;
            set { paused = value; Apply(); }
        }

        public static bool IsSlowed => slowLeft > 0f;

        /// <summary>Runs the game at this speed for a while. Seconds are real time, not slowed time.</summary>
        public static void SlowFor(float seconds, float scale)
        {
            slowLeft = seconds;
            slowScale = scale;
            Apply();
        }

        /// <summary>Called once per frame by GameManager.</summary>
        public static void Tick()
        {
            if (paused || slowLeft <= 0f || Time.timeScale <= 0f) return;
            slowLeft -= Time.deltaTime / Time.timeScale;
            Apply();
        }

        /// <summary>Back to normal speed, for a new run.</summary>
        public static void Reset()
        {
            slowLeft = 0f;
            paused = false;
            Apply();
        }

        static void Apply() => Time.timeScale = paused ? 0f : slowLeft > 0f ? slowScale : 1f;
    }
}
