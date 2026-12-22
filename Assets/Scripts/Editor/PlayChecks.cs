using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SwarmRogue.EditorTools
{
    /// <summary>
    /// Menu: Rogue Swarm > Play Test Bot. Presses Play and lets a bot play through virtual input devices while
    /// checking that nothing crosses a wall, the swarm never gets stuck, and restart works.
    /// Then measures the frame time with 200 enemies. Results go to the Console and Logs/PlayChecks.txt.
    /// </summary>
    public static partial class PlayChecks
    {
        static IEnumerator script;
        static int lastFrame;
        static bool exitWhenDone;
        static int problems;
        static readonly Dictionary<string, int> seen = new Dictionary<string, int>();
        static Gamepad pad;
        static Keyboard keys;
        static System.Random random;
        static Action restoreSettings;

        static GameManager G => GameManager.I;
        static PlayerController P => G.Player;

        [MenuItem("Rogue Swarm/Play Test Bot")]
        static void RunFromMenu() { exitWhenDone = false; Begin(Rooms); }
        public static void RunFromCommandLine() { exitWhenDone = true; Begin(Rooms); }

        static IEnumerator[] Rooms() => new[] { Screenshots(), FullFights(), WallRunning(), Surround(), GameOverAndRestart(), FrameTime() };

        static void Begin(Func<IEnumerator[]> parts)
        {
            File.WriteAllText("Logs/PlayChecks.txt", "");
            problems = 0;
            seen.Clear();
            lastFrame = -1;
            random = new System.Random(7);
            script = Script(parts);
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) Problem($"{message} {stack.Split('\n')[0]}");
        }

        static void Step()
        {
            if (!EditorApplication.isPlaying || G == null || Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            bool more;
            try { more = script.MoveNext(); }
            catch (Exception e) { Problem(e.ToString()); more = false; }
            if (more) return;

            EditorApplication.update -= Step;
            Application.logMessageReceived -= OnLog;
            Time.captureDeltaTime = 0f;
            restoreSettings?.Invoke();
            foreach (var kv in seen) if (kv.Value > 1) Say($"  ({kv.Value} times) {kv.Key}");
            Say($"DONE: {problems} problems");
            if (pad != null) InputSystem.RemoveDevice(pad);
            if (keys != null) InputSystem.RemoveDevice(keys);
            if (exitWhenDone) EditorApplication.Exit(problems == 0 ? 0 : 1);
            else EditorApplication.ExitPlaymode();
        }

        static void Say(string s) { File.AppendAllText("Logs/PlayChecks.txt", s + "\n"); Debug.Log("PlayChecks: " + s); }

        static void Problem(string s)
        {
            problems++;
            string kind = s.Split('|')[0];
            seen[kind] = seen.TryGetValue(kind, out int n) ? n + 1 : 1;
            if (n < 4) File.AppendAllText("Logs/PlayChecks.txt", "PROBLEM: " + s + "\n");
        }

        static void Check(bool ok, string what) { if (ok) Say("ok: " + what); else Problem(what); }

        // ---------- What the bot does ----------

        static IEnumerator Script(Func<IEnumerator[]> parts)
        {
            // These outlive Play mode, so put them back afterwards.
            int vSync = QualitySettings.vSyncCount;
            bool background = Application.runInBackground;
            var focus = InputSystem.settings.backgroundBehavior;
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            restoreSettings = () =>
            {
                QualitySettings.vSyncCount = vSync;
                Application.runInBackground = background;
                InputSystem.settings.backgroundBehavior = focus;
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            };
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            pad = InputSystem.AddDevice<Gamepad>("TestPad");
            keys = InputSystem.AddDevice<Keyboard>("TestKeys");
            pad.MakeCurrent();
            keys.MakeCurrent();
            yield return null;

            foreach (var part in parts())
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (part.MoveNext()) yield return null;
                Say($"  [{watch.Elapsed.TotalSeconds:0} s]");
            }
        }

        static IEnumerator Screenshots()
        {
            Directory.CreateDirectory("Logs/Shots");
            Time.captureDeltaTime = 1f / 60f;
            for (int seed = 1; seed <= 4; seed++)
            {
                var load = Load(seed);
                while (load.MoveNext()) yield return null;
                G.Spawner.GroupInterval = 1f;
                for (int f = 0; f < 60 * 6; f++) { P.Hp = P.MaxHp; PickUpgrade(); Rules("screenshots"); yield return null; }
                ScreenCapture.CaptureScreenshot($"Logs/Shots/seed{seed}.png");
                yield return null;
                yield return null;
                // The same room from above, without its ceiling.
                var cam = Camera.main;
                cam.GetComponent<TopDownCamera>().enabled = false;
                var ceiling = GameObject.Find("Ceiling");
                ceiling.SetActive(false);
                cam.transform.SetPositionAndRotation(new Vector3(0f, 55f, 0f), Quaternion.Euler(90f, 0f, 0f));
                yield return null;
                ScreenCapture.CaptureScreenshot($"Logs/Shots/seed{seed}_top.png");
                yield return null;
                yield return null;
                cam.GetComponent<TopDownCamera>().enabled = true;
            }
        }

        /// <summary>Plays whole rooms, wandering around, until they are clear and every gem is in.</summary>
        static IEnumerator FullFights()
        {
            var times = new List<string>();
            for (int seed = 11; seed <= 14; seed++)
            {
                var load = Load(seed);
                while (load.MoveNext()) yield return null;
                Time.captureDeltaTime = 1f / 60f;
                Vector3 goal = P.transform.position;
                int f = 0, most = 0;
                for (; f < 60 * 240 && !G.IsRoomClear; f++)
                {
                    P.Hp = P.MaxHp;
                    if (f % 90 == 0 || (goal - P.transform.position).sqrMagnitude < 2f) goal = RandomSpot();
                    Steer(goal);
                    Spin();
                    PickUpgrade();
                    Rules("fight");
                    most = Mathf.Max(most, Enemy.All.Count);
                    yield return null;
                }
                times.Add($"{G.RunTime:0}s");
                if (!G.IsRoomClear) { Problem($"room never cleared | seed {seed}, {G.Spawner.Remaining} left"); continue; }
                if (G.Kills != G.Spawner.RoomBudget) Problem($"wrong kill count | {G.Kills}");
                Stick(Vector2.zero);
                for (f = 0; f < 60 * 8; f++) { PickUpgrade(); Rules("gems flying in"); yield return null; }
                int gems = UnityEngine.Object.FindObjectsByType<XpGem>(FindObjectsInactive.Exclude).Length;
                if (gems > 0) Problem($"gems left after clear | seed {seed}: {gems}");
                Say($"seed {seed}: clear after {G.RunTime:0} s, {G.Kills} kills, level {G.Level}, most alive {most}, " +
                    $"objects built: {G.EnemyPool.Created} enemies, {G.MissilePool.Created} missiles, {G.GemPool.Created} gems");
                if (seed == 14) { ScreenCapture.CaptureScreenshot("Logs/Shots/clear.png"); yield return null; yield return null; }

                // R plays the same room again, N makes a new one.
                string before = Fingerprint();
                Press(Key.R); yield return null; yield return null; Press(); yield return null;
                Check(!G.IsRoomClear && G.Rng.Seed == seed && Fingerprint() == before && G.Kills == 0, "R after room clear rebuilds the same room");
                Press(Key.N); yield return null; yield return null; Press(); yield return null;
                Check(G.Rng.Seed != seed && Fingerprint() != before, "N rebuilds with a new seed");
            }
        }

        /// <summary>Runs into walls and pillars from everywhere, at top speed and with bad frame rates.</summary>
        static IEnumerator WallRunning()
        {
            for (int seed = 21; seed <= 30; seed++)
            {
                var load = Load(seed);
                while (load.MoveNext()) yield return null;
                G.Weapon.enabled = false;
                P.MoveSpeed = Upgrades.MaxMoveSpeed;
                Time.captureDeltaTime = seed % 2 == 0 ? 1f / 60f : 1f / 12f;
                var way = Vector2.up;
                var target = P.transform.position;
                for (int f = 0; f < 400; f++)
                {
                    P.Hp = P.MaxHp;
                    if (f % 40 == 0)
                    {
                        if (f % 80 == 0 && RoomShape.Pillars.Count > 0) // straight at a pillar
                        {
                            var c = RoomShape.Pillars[random.Next(RoomShape.Pillars.Count)].Center;
                            target = new Vector3(c.x, 0f, c.y);
                        }
                        else target = P.transform.position + Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f) * Vector3.forward * 100f;
                    }
                    Steer(target);
                    Spin();
                    Rules("wall running");
                    yield return null;
                }
            }
            Stick(Vector2.zero);
            Say("ran into walls and pillars in 10 rooms");
        }

        /// <summary>The player hides behind a pillar without shooting. Every goblin must find the way there.</summary>
        static IEnumerator Surround()
        {
            float worst = 0f;
            Time.captureDeltaTime = 1f / 30f;
            for (int seed = 1; seed <= 20; seed++)
            {
                var load = Load(seed);
                while (load.MoveNext()) yield return null;
                G.Weapon.enabled = false;
                G.Spawner.SealSeconds = 0.1f;
                G.Spawner.WaveShare = 0f; // everything at once
                var c = RoomShape.Pillars[seed % RoomShape.Pillars.Count];
                var from = G.Room.SpawnPoints[0];
                var hide = new Vector3(c.Center.x, 0f, c.Center.y);
                hide += (hide - new Vector3(from.x, 0f, from.z)).normalized * (c.Radius + 0.7f);
                P.Teleport(RoomShape.PushInside(hide, 0.5f));
                for (int f = 0; f < 30 * 24; f++) { P.Hp = P.MaxHp; Rules("surround"); yield return null; }
                foreach (var e in Enemy.All)
                {
                    float d = Flat(e.transform.position, P.transform.position);
                    worst = Mathf.Max(worst, d);
                    if (d > 6f) Problem($"enemy stuck | seed {seed}, {d:0.0} away at {e.transform.position}, sees {e.SeesPlayer}");
                }
                if (Enemy.All.Count != 30) Problem($"expected 30 enemies | seed {seed}: {Enemy.All.Count}");
            }
            Say($"30 goblins reached a hidden player in 20 rooms, farthest one ended {worst:0.0} away");
        }

        static IEnumerator GameOverAndRestart()
        {
            var load = Load(5);
            while (load.MoveNext()) yield return null;
            Time.captureDeltaTime = 1f / 60f;
            for (int f = 0; f < 60 * 60 && !G.IsGameOver; f++) { PickUpgrade(); G.Weapon.enabled = false; yield return null; }
            Check(G.IsGameOver && Time.timeScale == 0f, $"standing still loses, after {G.RunTime:0} s");
            ScreenCapture.CaptureScreenshot("Logs/Shots/gameover.png"); yield return null; yield return null;
            string before = Fingerprint();
            Press(Key.R); yield return null; yield return null; Press(); yield return null;
            Check(!G.IsGameOver && Time.timeScale == 1f && P.Hp == P.MaxHp && Enemy.All.Count == 0 && Fingerprint() == before, "R after game over starts the same room fresh");

            G.Weapon.Cooldown = 0.36f; P.MoveSpeed = 8.9f;
            for (int i = 0; i < 60; i++) foreach (var u in Upgrades.RollChoices(G, 9)) u.Apply();
            Check(G.Weapon.Cooldown == Upgrades.MinWeaponCooldown && P.MoveSpeed == Upgrades.MaxMoveSpeed, "upgrade caps hold");
        }

        static IEnumerator FrameTime()
        {
            foreach (int count in new[] { 0, 200 })
            {
                var load = Load(3);
                while (load.MoveNext()) yield return null;
                Time.captureDeltaTime = 0f; // real time
                G.Weapon.enabled = false;
                G.Spawner.RoomBudget = Mathf.Max(1, count);
                G.Spawner.MaxAlive = 400;
                G.Spawner.WaveShare = 0f;
                G.Spawner.SealSeconds = count == 0 ? 999f : 0.2f;
                float start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup < start + 3f) { P.Hp = P.MaxHp; yield return null; }
                var ms = new List<float>();
                start = Time.realtimeSinceStartup;
                var goal = RandomSpot();
                float next = 0f;
                while (Time.realtimeSinceStartup < start + 5f)
                {
                    P.Hp = P.MaxHp;
                    if (Time.time > next) { next = Time.time + 2f; goal = RandomSpot(); }
                    Steer(goal);
                    ms.Add(Time.unscaledDeltaTime * 1000f);
                    yield return null;
                }
                Stick(Vector2.zero);
                ms.Sort();
                Say($"frame time in the editor, {Enemy.All.Count} enemies, {Screen.width}x{Screen.height}: average {ms.Average():0.0} ms, " +
                    $"95% under {ms[(int)(ms.Count * 0.95f)]:0.0} ms, 99% under {ms[(int)(ms.Count * 0.99f)]:0.0} ms, worst {ms[ms.Count - 1]:0.0} ms ({ms.Count} frames)");
                if (count > 0) { ScreenCapture.CaptureScreenshot("Logs/Shots/swarm200.png"); yield return null; yield return null; }
            }
        }

        // ---------- Rules that must hold on every frame ----------

        static void Rules(string during)
        {
            float d = RoomShape.Distance(P.transform.position);
            if (d < P.BodyRadius * 0.89f) Problem($"player in a wall during {during} | {d:0.00}, seed {G.Rng.Seed}");
            foreach (var e in Enemy.All)
            {
                d = RoomShape.Distance(e.transform.position);
                if (d < e.Def.Radius * 0.89f) Problem($"enemy in a wall during {during} | {d:0.00}, seed {G.Rng.Seed}");
                d = RoomShape.CrackDistance(e.transform.position.x, e.transform.position.z);
                if (d < e.Def.Radius * 0.89f) Problem($"enemy over the crack during {during} | {d:0.00}, seed {G.Rng.Seed}");
            }
            if (Time.frameCount % 3 == 0)
            {
                foreach (var m in UnityEngine.Object.FindObjectsByType<MagicMissile>(FindObjectsInactive.Exclude))
                    if (RoomShape.Distance(m.transform.position) < 0f) Problem($"missile in a wall during {during} | seed {G.Rng.Seed}");
                foreach (var g in UnityEngine.Object.FindObjectsByType<XpGem>(FindObjectsInactive.Exclude))
                    if (RoomShape.Distance(g.transform.position) < 0.1f) Problem($"gem in a wall during {during} | seed {G.Rng.Seed}");
            }
            var cam = Camera.main.transform.position;
            d = RoomShape.Distance(cam);
            if (d < 0.3f) Problem($"camera in a wall during {during} | {d:0.00}, seed {G.Rng.Seed}");
            if (cam.y > (RoomShape.Current.PassageAt(cam) != null ? RoomBuilder.DoorHeight - 0.3f : RoomBuilder.WallHeight - 0.5f) || cam.y < WorldTerrain.Height(cam.x, cam.z) + 0.3f) Problem($"camera too high or low during {during} | {cam.y:0.0}");
        }

        // ---------- Bot helpers ----------

        static IEnumerator Load(int seed)
        {
            typeof(GameManager).GetMethod("Restart", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(G, new object[] { seed });
            yield return null;
            yield return null;
            if (G.Rng.Seed != seed) Problem($"wanted seed {seed}, got {G.Rng.Seed}");
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static Vector3 RandomSpot()
        {
            var b = G.Room.Bounds;
            for (int i = 0; i < 100; i++)
            {
                var p = new Vector3(Mathf.Lerp(b.xMin, b.xMax, (float)random.NextDouble()), 0f, Mathf.Lerp(b.yMin, b.yMax, (float)random.NextDouble()));
                if (RoomShape.Distance(p) > 1f) return p;
            }
            return Vector3.zero;
        }

        static void Steer(Vector3 goal)
        {
            var to = Quaternion.Euler(0f, -TopDownCamera.Yaw, 0f) * new Vector3(goal.x - P.transform.position.x, 0f, goal.z - P.transform.position.z);
            Stick(new Vector2(to.x, to.z).normalized);
        }

        static void Stick(Vector2 v) => InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = v });
        static void Press(params Key[] k) => InputSystem.QueueStateEvent(keys, new KeyboardState(k));

        /// <summary>Swings the camera around, up and down. Set directly, because the mouse isn't captured without focus.</summary>
        static void Spin()
        {
            typeof(TopDownCamera).GetProperty("Yaw").SetValue(null, TopDownCamera.Yaw + 150f * Time.deltaTime);
            var cam = Camera.main.GetComponent<TopDownCamera>();
            typeof(TopDownCamera).GetField("pitch", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(cam, Mathf.Lerp(cam.MinPitch, cam.MaxPitch, 0.5f + 0.5f * Mathf.Sin(Time.time * 1.3f)));
        }

        static void PickUpgrade()
        {
            if (!G.IsLevelingUp) { Press(); return; }
            Press(Time.frameCount % 2 == 0 ? new[] { Key.Digit1 } : new Key[0]);
        }

        static string Fingerprint() => string.Join(",", G.Room.Outline.Select(p => p.ToString("F4"))) + G.Room.PlayerStart + G.Room.Exits.Count
                                       + string.Join(",", RoomShape.Pillars.Select(p => p.Center.ToString("F4")));
    }
}
