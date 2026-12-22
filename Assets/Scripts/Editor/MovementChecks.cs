using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SwarmRogue.EditorTools
{
    /// <summary>The movement half of the play-test bot: jump, dash, slam, perfect dodge, crack, menus. Menu: Rogue Swarm > Movement Test Bot.</summary>
    public static partial class PlayChecks
    {
        [MenuItem("Rogue Swarm/Movement Test Bot")]
        static void MovementFromMenu() { exitWhenDone = false; Begin(Movement); }
        public static void MovementFromCommandLine() { exitWhenDone = true; Begin(Movement); }

        static IEnumerator[] Movement() => new[]
        {
            JumpAndDash(false), JumpAndDash(true), JumpFrameRates(), DashAtWalls(), JumpOverEnemies(),
            PerfectDodge(), Slam(), CrackFall(), Menus(), EnemiesToggle(),
        };

        // ---------- Helpers ----------

        static void PadState(Vector2 stick, float trigger, params GamepadButton[] buttons)
        {
            var s = new GamepadState { leftStick = stick, rightTrigger = trigger };
            foreach (var b in buttons) s = s.WithButton(b);
            InputSystem.QueueStateEvent(pad, s);
        }

        static void Jump(bool gamepad, Vector2 stick = default)
        {
            if (gamepad) PadState(stick, 0f, GamepadButton.South); else { Stick(stick); Press(Key.Space); }
        }

        static void Dash(bool gamepad, Vector2 stick = default)
        {
            if (gamepad) PadState(stick, 1f); else { Stick(stick); Press(Key.LeftShift); }
        }

        static void LetGo(Vector2 stick = default) { Stick(stick); Press(); }

        static IEnumerator EmptyRoom(int seed, float dt = 1f / 60f)
        {
            GameManager.EnemiesOff = true;
            var load = Load(seed);
            while (load.MoveNext()) yield return null;
            LetGo();
            Time.captureDeltaTime = dt;
            G.Weapon.enabled = false;
            yield return null;
        }

        /// <summary>A spot and direction with this much free floor ahead and to the sides.</summary>
        static bool OpenLane(float length, out Vector3 from, out Vector3 dir)
        {
            for (int i = 0; i < 5000; i++)
            {
                from = RandomSpot();
                dir = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f) * Vector3.forward;
                if (RoomShape.LineOfSight(from, from + dir * length, 1.2f, true)) return true;
            }
            from = dir = Vector3.zero;
            Problem("no open lane in this room");
            return false;
        }

        static Vector2 StickFor(Vector3 dir)
        {
            var v = Quaternion.Euler(0f, -TopDownCamera.Yaw, 0f) * dir;
            return new Vector2(v.x, v.z).normalized;
        }

        static Enemy Dummy(string name, Vector3 at, float speed = 0f)
        {
            var def = UnityEngine.Object.Instantiate(MonsterDatabase.Get().Monsters.First(m => m.DisplayName == name));
            def.MoveSpeed = speed;
            return Enemy.Spawn(def, at, GameManager.RunRoot);
        }

        // ---------- Tests ----------

        static IEnumerator JumpAndDash(bool gamepad)
        {
            string device = gamepad ? "gamepad" : "keyboard";
            var load = EmptyRoom(3);
            while (load.MoveNext()) yield return null;
            OpenLane(9f, out var from, out var dir);
            P.Teleport(from);
            float before = 0f;

            Jump(gamepad);
            float peak = 0f, air = 0f;
            for (int f = 0; f < 70; f++)
            {
                yield return null;
                LetGo();
                peak = Mathf.Max(peak, P.FeetHeight);
                if (!P.Grounded) air += 1f / 60f;
            }
            Check(peak > 1.8f && peak < 2f && P.Grounded, $"{device} jump: {peak:0.00} high, {air:0.00} s in the air");

            // Pressing just before landing still jumps again.
            Jump(gamepad);
            yield return null; LetGo(); yield return null;
            while (P.FeetHeight > 0.45f || !Falling()) yield return null;
            Jump(gamepad);
            yield return null; LetGo();
            for (int f = 0; f < 12; f++) yield return null;
            Check(P.FeetHeight > 0.5f, $"{device} jump buffer");
            while (!P.Grounded) yield return null;

            P.Teleport(from);
            var start = P.transform.position;
            Dash(gamepad, StickFor(dir));
            int frames = 0;
            yield return null;
            LetGo();
            for (int f = 0; f < 60; f++) { if (P.IsDashing) frames++; yield return null; }
            float went = Flat(start, P.transform.position);
            Check(went > 4.8f && went < 5.3f && P.DashCharges == 1, $"{device} dash with a direction: {went:0.00} units, about {frames / 60f:0.00} s, one charge used");

            // Without a direction: where the player faces.
            P.Teleport(from);
            P.transform.rotation = Quaternion.LookRotation(dir);
            start = P.transform.position;
            Dash(gamepad);
            yield return null;
            LetGo();
            for (int f = 0; f < 20; f++) yield return null;
            var moved = P.transform.position - start; moved.y = 0f;
            Check(moved.magnitude > 4.8f && Vector3.Dot(moved.normalized, dir) > 0.99f && P.DashCharges == 0, $"{device} dash standing still goes where you face");

            Dash(gamepad);
            yield return null; LetGo(); yield return null;
            Check(!P.IsDashing, $"{device} dash without charges does nothing");
            float wait = 0f;
            while (P.DashCharges < 2 && wait < 10f) { wait += 1f / 60f; yield return null; }
            Check(wait > 3.5f && wait < 5.1f, $"charges refill one after the other, last one {wait:0.0} s later");

            bool Falling() { bool down = P.FeetHeight < before; before = P.FeetHeight; return down; }
        }

        static IEnumerator JumpFrameRates()
        {
            string heights = "";
            float low = 9f, high = 0f;
            foreach (int fps in new[] { 25, 60, 240 })
            {
                var load = EmptyRoom(3, 1f / fps);
                while (load.MoveNext()) yield return null;
                Jump(false);
                float peak = 0f;
                for (int f = 0; f < fps; f++) { yield return null; LetGo(); peak = Mathf.Max(peak, P.FeetHeight); }
                heights += $" {peak:0.00} at {fps} fps,";
                low = Mathf.Min(low, peak); high = Mathf.Max(high, peak);
            }
            Check(high - low < 0.1f, "same jump height at every frame rate:" + heights.TrimEnd(','));
        }

        static IEnumerator DashAtWalls()
        {
            int dashes = 0, stuck = 0, falls = 0;
            for (int seed = 41; seed <= 46; seed++)
            {
                var load = EmptyRoom(seed, seed % 2 == 0 ? 1f / 60f : 1f / 15f);
                while (load.MoveNext()) yield return null;
                P.DashRecharge = 0.01f;
                P.DashCrossesCracks = true; // this test is about walls
                for (int i = 0; i < 60; i++)
                {
                    // Next to a wall or pillar, then dash at it from every angle.
                    var spot = RandomSpot();
                    if (i % 2 == 0)
                    {
                        var pillar = RoomShape.Pillars[i / 2 % RoomShape.Pillars.Count];
                        spot = new Vector3(pillar.Center.x, 0f, pillar.Center.y) + Quaternion.Euler(0f, i * 37f, 0f) * Vector3.forward * (pillar.Radius + 1.5f);
                    }
                    else for (int k = 0; k < 40 && RoomShape.Distance(spot) > 1.5f; k++) spot -= RoomShape.Inward(spot.x, spot.z) * 0.4f;
                    P.Teleport(RoomShape.PushInside(spot, 0.6f, true));
                    var inward = RoomShape.Inward(P.transform.position.x, P.transform.position.z);
                    var at = Quaternion.Euler(0f, -80f + i % 9 * 20f, 0f) * -inward;
                    P.Hp = P.MaxHp;
                    var start = P.transform.position;
                    int side = Side(start);
                    Dash(false, StickFor(at));
                    yield return null;
                    LetGo(StickFor(at));
                    for (int f = 0; f < (seed % 2 == 0 ? 18 : 6); f++) { Rules("dashing at walls"); yield return null; }
                    if (Flat(start, P.transform.position) > 5f + 8f * 0.31f) Problem("dash went too far");
                    dashes++;

                    // Not stuck: walking back into the room works.
                    var here = P.transform.position;
                    inward = RoomShape.Inward(here.x, here.z);
                    for (int f = 0; f < 10; f++) { LetGo(StickFor(inward)); yield return null; }
                    if (P.IsFalling || P.Hp < P.MaxHp) falls++; // walked into the crack instead, which puts you back
                    else if (Flat(here, P.transform.position) < 0.4f) { stuck++; Problem($"stuck after a dash | seed {seed} at {here}"); }
                    if (side != Side(P.transform.position)) Problem("dash got through a wall");
                }
            }
            LetGo();
            Say($"{dashes} dashes at walls and pillars at 60 and 15 fps, {stuck} stuck, {falls} walked into the crack afterwards");

            int Side(Vector3 p) => RoomShape.Distance(p) > 0f ? 1 : -1;
        }

        static IEnumerator JumpOverEnemies()
        {
            foreach (var (name, jump, hurt) in new[] { ("Goblin", false, true), ("Goblin", true, false), ("Orc", true, true) })
            {
                var load = EmptyRoom(3);
                while (load.MoveNext()) yield return null;
                OpenLane(9f, out var from, out var dir);
                P.Teleport(from);
                var enemy = Dummy(name, from + dir * 4.5f);
                bool jumped = false;
                for (int f = 0; f < 80; f++)
                {
                    LetGo(StickFor(dir));
                    // Jump so that the top of the arc is right over the enemy.
                    if (jump && !jumped && Flat(P.transform.position, enemy.transform.position) < 2.35f) { jumped = true; Press(Key.Space); }
                    yield return null;
                }
                bool wasHurt = P.Hp < P.MaxHp;
                Check(wasHurt == hurt && Flat(P.transform.position, from) > 6f, $"{(jump ? "jumping over" : "walking through")} a {name.ToLower()}: {(wasHurt ? "hurt" : "no damage")}");
            }
            LetGo();
        }

        static IEnumerator PerfectDodge()
        {
            var load = EmptyRoom(3);
            while (load.MoveNext()) yield return null;
            OpenLane(9f, out var from, out var dir);
            P.Teleport(from);
            Dummy("Goblin", from + dir * 1.6f);
            Dash(false, StickFor(dir));
            yield return null; LetGo();
            for (int f = 0; f < 6 && P.PerfectDodges == 0; f++) yield return null;
            Check(P.PerfectDodges == 1 && P.DashCharges == 2 && Time.timeScale < 0.5f && P.Hp == P.MaxHp, "perfect dodge: slow motion, charge back, no damage");
            ScreenCapture.CaptureScreenshot("Logs/Shots/perfect.png");
            yield return null;

            // Level up in the middle of it: the menu must stay paused.
            G.AddXp(G.XpToNext);
            bool alwaysPaused = true;
            for (int f = 0; f < 120; f++) { alwaysPaused &= Time.timeScale == 0f && G.IsLevelingUp; yield return null; }
            Check(alwaysPaused, "a level-up during a perfect dodge stays paused");
            Press(Key.Digit1); yield return null; yield return null; Press();
            float slow = 0f;
            while (Time.timeScale < 1f && slow < 3f) { slow += Time.deltaTime / Mathf.Max(0.01f, Time.timeScale); yield return null; }
            Check(!G.IsLevelingUp && Time.timeScale == 1f, $"slow motion finishes after the menu ({slow:0.00} s more), then normal speed");

            // Again right away: still no damage, but no refund.
            P.Hp = P.MaxHp;
            P.Teleport(from);
            int charges = P.DashCharges;
            Dash(false, StickFor(dir));
            yield return null; LetGo();
            for (int f = 0; f < 8; f++) yield return null;
            Check(P.PerfectDodges == 1 && P.DashCharges == charges - 1 && Time.timeScale == 1f, "a second one within 3 s gives nothing");
        }

        static IEnumerator Slam()
        {
            foreach (bool gamepad in new[] { false, true })
            {
                var load = EmptyRoom(3);
                while (load.MoveNext()) yield return null;
                OpenLane(9f, out var from, out var dir);
                from += dir * 4.5f;
                P.Teleport(from);
                Jump(gamepad);
                yield return null; LetGo();
                for (int f = 0; f < 18; f++) yield return null;
                var ring = Enumerable.Range(0, 8).Select(i => Dummy("Goblin", RoomShape.PushInside(from + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 1.5f, 0.45f, true))).ToList();
                Dash(gamepad);
                yield return null; LetGo();
                int frames = 0;
                while (!P.Grounded && frames < 60) { frames++; yield return null; }
                yield return null;
                yield return null;
                if (!gamepad) ScreenCapture.CaptureScreenshot("Logs/Shots/slam.png");
                for (int f = 0; f < 60; f++) { Rules("slam"); yield return null; }
                float nearest = ring.Min(e => Flat(e.transform.position, P.transform.position)), farthest = ring.Max(e => Flat(e.transform.position, P.transform.position));
                Check(frames < 8 && P.DashCharges == 1 && P.Hp == P.MaxHp && nearest > 2.5f,
                    $"{(gamepad ? "gamepad" : "keyboard")} slam: down in {frames} frames, goblins pushed from 1.5 to {nearest:0.0}-{farthest:0.0} away, no damage, one charge");
            }
        }

        static IEnumerator CrackFall()
        {
            for (int seed = 1; seed <= 6; seed++)
            {
                var load = EmptyRoom(seed);
                while (load.MoveNext()) yield return null;
                var c = RoomShape.Crack[2].Position;
                var along = (RoomShape.Crack[3].Position - RoomShape.Crack[1].Position).normalized;
                var dir = new Vector3(-along.y, 0f, along.x);
                var middle = new Vector3(c.x, 0f, c.y);
                var from = middle - dir * 2.7f;
                if (!RoomShape.LineOfSight(from, middle + dir * 2.7f, 0.5f)) continue;

                // Walk in.
                P.Teleport(from);
                float lowest = 0f;
                for (int f = 0; f < 60 && P.Hp == P.MaxHp; f++) { LetGo(StickFor(dir)); lowest = Mathf.Min(lowest, P.FeetHeight); if (seed == 1 && f == 28) Shot("crack"); yield return null; }
                LetGo(); yield return null;
                if (P.Hp != P.MaxHp - 5f || !P.Grounded || RoomShape.CrackDistance(P.transform.position.x, P.transform.position.z) < 0.9f)
                    Problem($"walking into the crack | seed {seed}: HP {P.Hp}, grounded {P.Grounded}");

                // Jump over.
                P.Hp = P.MaxHp;
                P.Teleport(from);
                bool jumped = false;
                for (int f = 0; f < 60; f++)
                {
                    LetGo(StickFor(dir));
                    if (!jumped && RoomShape.CrackDistance(P.transform.position.x, P.transform.position.z) < 0.4f) { jumped = true; Press(Key.Space); }
                    yield return null;
                }
                if (P.Hp != P.MaxHp || Vector3.Dot(P.transform.position - middle, dir) < 1f) Problem($"jumping the crack | seed {seed}: HP {P.Hp}");

                // Dash in.
                P.Hp = P.MaxHp;
                P.Teleport(from);
                Dash(false, StickFor(dir));
                yield return null; LetGo();
                for (int f = 0; f < 60; f++) yield return null;
                if (P.Hp != P.MaxHp - 5f) Problem($"dashing into the crack | seed {seed}: HP {P.Hp}");
            }
            Say("crack: walking or dashing in costs 5 HP and puts you back, jumping clears it");
        }

        static void Shot(string name) => ScreenCapture.CaptureScreenshot($"Logs/Shots/{name}.png");

        static IEnumerator Menus()
        {
            var load = EmptyRoom(5);
            while (load.MoveNext()) yield return null;
            G.AddXp(G.XpToNext);
            yield return null;
            PadState(Vector2.zero, 0f, GamepadButton.South); yield return null; yield return null; LetGo(); yield return null;
            Check(G.IsLevelingUp, "the jump button doesn't pick an upgrade by accident as the menu opens");
            float opened = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < opened + 0.6f) yield return null;
            PadState(Vector2.zero, 0f, GamepadButton.DpadRight); yield return null; yield return null; LetGo(); yield return null;
            Shot("levelup"); yield return null; yield return null;
            PadState(Vector2.zero, 0f, GamepadButton.South); yield return null; yield return null; LetGo();
            for (int f = 0; f < 5; f++) yield return null;
            Check(!G.IsLevelingUp && Time.timeScale == 1f && P.Grounded, "gamepad picks an upgrade, without also jumping");

            P.Hp = 1f;
            Dummy("Goblin", P.transform.position);
            for (int f = 0; f < 10 && !G.IsGameOver; f++) yield return null;
            Check(G.IsGameOver && Time.timeScale == 0f, "dying pauses the game");
            PadState(Vector2.zero, 0f, GamepadButton.Start); yield return null; yield return null; LetGo(); yield return null;
            Check(!G.IsGameOver && G.Rng.Seed == 5 && Time.timeScale == 1f && P.DashCharges == 2, "gamepad Start restarts after game over");
        }

        static IEnumerator EnemiesToggle()
        {
            GameManager.EnemiesOff = false;
            var load = Load(7);
            while (load.MoveNext()) yield return null;
            LetGo();
            for (int f = 0; f < 60 * 4; f++) { P.Hp = P.MaxHp; yield return null; }
            int before = Enemy.All.Count;
            Press(Key.F1); yield return null; yield return null; Press();
            for (int f = 0; f < 60 * 4; f++) yield return null;
            bool off = GameManager.EnemiesOff && Enemy.All.Count == 0 && !G.IsRoomClear;
            PadState(Vector2.zero, 0f, GamepadButton.DpadDown); yield return null; yield return null; LetGo();
            for (int f = 0; f < 60 * 3; f++) { P.Hp = P.MaxHp; yield return null; }
            Check(before > 0 && off && Enemy.All.Count > 0 && G.Spawner.Remaining == 30, $"enemies off (F1) and back on (d-pad down): {before}, 0, {Enemy.All.Count}");
        }
    }
}
