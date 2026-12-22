using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace SwarmRogue.EditorTools
{
    /// <summary>The room-chain part of the play-test bot. Menu: Rogue Swarm > Room Chain Test Bot.</summary>
    public static partial class PlayChecks
    {
        const int ChainRooms = 24;

        [MenuItem("Rogue Swarm/Room Chain Test Bot")]
        static void ChainFromMenu() { exitWhenDone = false; Begin(Chain); }
        public static void ChainFromCommandLine() { exitWhenDone = true; Begin(Chain); }

        public static void PaceFromCommandLine() { exitWhenDone = true; Begin(() => new[] { Pace() }); }

        /// <summary>How long 7 rooms take with the normal weapon and whatever upgrades come up. The bot can't die.</summary>
        static IEnumerator Pace()
        {
            var load = Load(501);
            while (load.MoveNext()) yield return null;
            for (int n = 1; n <= 7; n++)
            {
                Time.captureDeltaTime = 1f / 40f;
                float start = G.RunTime, hurt = 0f, hp = P.Hp;
                int most = 0;
                var goal = RandomSpot();
                for (int f = 0; f < 40 * 400 && !(G.IsRoomClear && !G.IsLevelingUp); f++)
                {
                    if (P.Hp < hp) hurt += hp - P.Hp;
                    P.Hp = hp = P.MaxHp;
                    most = Mathf.Max(most, Enemy.All.Count);
                    if (f % 80 == 0) goal = RandomSpot();
                    Steer(goal);
                    PickUpgrade();
                    yield return null;
                }
                Say($"room {n} {G.Offer.Type} danger {G.Offer.Danger}: {G.Spawner.RoomBudget} goblins, {G.RunTime - start:0} s, most alive {most}, bot lost {hurt:0} HP, level {G.Level}");
                if (!G.IsRoomClear) { Problem("room never cleared"); yield break; }
                if (n == 7) yield break;
                int pick = Mathf.Max(0, G.Offers.FindIndex(o => o.IsFight));
                Press();
                P.Teleport(G.Room.Exits[pick].Position + G.Room.Exits[pick].Inward * 1.6f);
                for (int f = 0; f < 800; f++)
                {
                    LetGo(StickFor(G.Room.Number > n ? G.Room.Entrance.Inward : -G.Room.Exits[pick].Inward));
                    if (G.IsLevelingUp) PickUpgrade();
                    yield return null;
                    if (G.Room.Number > n && G.Spawner.Phase != RoomPhase.Entering) break;
                }
            }
        }

        static IEnumerator[] Chain() => new[] { OfferRules(), RoomsInARow(), SameRunTwice() };

        static IEnumerator OfferRules()
        {
            var seen = new Dictionary<RoomType, int>();
            for (int i = 0; i < 20000; i++)
            {
                bool quiet = i % 3 == 0;
                var offers = DoorOffer.Roll(new RunRng(i).Doors, 2 + i % 2, quiet);
                if (offers.Select(o => o.Type).Distinct().Count() != offers.Count) Problem("two doors with the same type");
                if (!offers.Any(o => o.IsFight)) Problem("no fight on offer");
                if (quiet && offers.Any(o => !o.IsFight)) Problem("two quiet rooms in a row on offer");
                foreach (var o in offers) seen[o.Type] = seen.TryGetValue(o.Type, out int n) ? n + 1 : 1;
            }
            Say("ok: 20000 sets of doors follow the rules. " + string.Join(", ", seen.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            yield return null;
        }

        /// <summary>Walks to a point around pillars and cracks, then straight on.</summary>
        static void WalkTo(FlowField way, Vector3 goal)
        {
            var p = P.transform.position;
            var dir = RoomShape.LineOfSight(p, goal, 0.45f, true) ? goal - p : way.Direction(p);
            dir.y = 0f;
            Stick(StickFor(dir.normalized));
        }

        static IEnumerator RoomsInARow()
        {
            GameManager.EnemiesOff = false;
            var load = Load(77);
            while (load.MoveNext()) yield return null;
            var layouts = new HashSet<string>();
            var swaps = new List<float>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var fight = new List<float>();
            int objects2 = 0, meshes2 = 0, textures2 = 0, materials2 = 0, mostAlive = 0, waited = 0;
            long memory2 = 0;
            string types = "", budgets = "";
            float early = 0f, late = 0f;

            for (int n = 1; n <= ChainRooms; n++)
            {
                if (G.Room.Number != n) { Problem($"expected room {n}, got {G.Room.Number}"); yield break; }
                if (!layouts.Add(Fingerprint())) Problem("the same room twice in one run");
                types += G.Offer.Type.ToString()[0];
                budgets += G.Spawner.RoomBudget + " ";
                bool wasFight = G.Offer.IsFight;

                // Fight, with a strong wizard so it doesn't take all day.
                Time.captureDeltaTime = 1f / 40f;
                fight.Clear();
                var goal = RandomSpot();
                int f = 0;
                for (; f < 40 * 150 && !(G.IsRoomClear && !G.IsLevelingUp); f++)
                {
                    P.Hp = P.MaxHp;
                    G.Weapon.Cooldown = Upgrades.MinWeaponCooldown; G.Weapon.Darts = 10; G.Weapon.DamageBonus = 20; G.Weapon.MissileSpeed = 24;
                    if (f % 80 == 0) goal = RandomSpot();
                    Steer(goal);
                    PickUpgrade();
                    Rules("chain fight");
                    mostAlive = Mathf.Max(mostAlive, Enemy.All.Count);
                    clock.Restart();
                    yield return null;
                    fight.Add((float)clock.Elapsed.TotalMilliseconds);
                }
                if (!G.IsRoomClear) { Problem($"room never cleared | {n}, {G.Spawner.Remaining} left, {G.Spawner.Phase}"); yield break; }
                if (fight.Count > 20) { fight.Sort(); if (n == 2 || n == 3 || (early == 0f && n < 6)) early = Mathf.Max(early, fight[fight.Count / 2]); if (n > ChainRooms - 3) late = Mathf.Max(late, fight[fight.Count / 2]); }
                if (n == 3) { Shot("doors_a"); yield return null; yield return null; }

                // Pick a door, walk there and through it.
                Time.captureDeltaTime = 1f / 60f;
                int pick = n % G.Room.Exits.Count;
                var door = G.Room.Exits[pick];
                var offer = G.Offers[pick];
                var way = new FlowField(G.Room.Bounds, G.Room.Shape);
                var front = door.Position + door.Inward * 1.6f;
                way.Rebuild(front);
                for (f = 0; f < 60 * 40 && Flat(P.transform.position, front) > 0.5f; f++)
                {
                    PickUpgrade(); WalkTo(way, front); Rules("walking to a door");
                    if (n == 4 && Flat(P.transform.position, front) > 5f && Flat(P.transform.position, front) < 5.15f) { TurnCamera(-door.Inward); Shot("doors_b"); }
                    yield return null;
                }
                if (Flat(P.transform.position, front) > 0.5f) { Problem($"could not reach the door | room {n}"); yield break; }

                TurnCamera(-door.Inward); // mostly; the bot also tries odd angles below
                if (n % 4 == 0) TurnCamera(Quaternion.Euler(0f, 70f * (n % 3), 0f) * -door.Inward);
                if (n % 5 == 0) Jump(false); // jump into the corridor
                Vector3 outward = -door.Inward;
                bool swapped = false, dashed = false;
                // In real time: the camera and the preparing of the next room don't follow the bot's faster clock.
                Time.captureDeltaTime = 0f;
                float began = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - began < 12f)
                {
                    var room = G.Room;
                    // Off the middle on purpose, and sometimes dashing in.
                    var aim = (swapped ? -G.Room.Entrance.Position + G.Room.PlayerStart : outward).normalized;
                    if (n % 3 == 0 && !dashed && Time.realtimeSinceStartup - began > 0.2f) { dashed = true; Dash(false, StickFor(aim)); } else LetGo(StickFor(aim));
                    if (!swapped && !G.Chain.NextIsReady) waited++;
                    var before = View(room, swapped, swapped ? 0 : pick);
                    clock.Restart();
                    yield return null;
                    float ms = (float)clock.Elapsed.TotalMilliseconds;
                    PickUpgrade();
                    Rules("corridor");
                    if (G.Room != room)
                    {
                        swapped = true;
                        swaps.Add(ms);
                        // The picture must not jump: same place in the corridor, same camera, apart from one frame of walking.
                        var after = View(G.Room, true, 0);
                        float jump = Mathf.Max(Vector3.Distance(before.player, after.player), Vector3.Distance(before.camera, after.camera));
                        if (jump > (n % 3 == 0 ? 0.7f : 0.35f) || Mathf.Abs(Mathf.DeltaAngle(before.yaw, after.yaw)) > 3f)
                            Problem($"the swap is visible | room {n}: player {before.player} to {after.player}, camera {before.camera} to {after.camera}, turned {Mathf.DeltaAngle(before.yaw, after.yaw):0.0}");
                        if (G.Offer != offer) Problem("got a different room than the door said");
                        if (n == 6) Shot("corridor");
                    }
                    if (swapped && G.Spawner.Phase != RoomPhase.Entering) break;
                }
                LetGo();
                if (!swapped || G.Spawner.Phase == RoomPhase.Entering) { Problem($"never arrived in the next room | from room {n}, swapped {swapped}, at {P.transform.position}"); yield break; }
                if (RoomShape.Current.Passages.Any(c => c.Open) && G.Offer.IsFight) Problem("a door is open during a fight");

                if (n == 2 || n == ChainRooms)
                {
                    while (Resources.UnloadUnusedAssets() is AsyncOperation op && !op.isDone) { yield return null; break; }
                    for (int k = 0; k < 10; k++) yield return null;
                    int objects = SceneManager.GetActiveScene().GetRootGameObjects().Sum(g => g.GetComponentsInChildren<Transform>(true).Length);
                    int meshes = Count<Mesh>(), textures = Count<Texture2D>(), materials = Count<Material>();
                    System.GC.Collect();
                    long memory = Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
                    if (n == 2) { objects2 = objects; meshes2 = meshes; textures2 = textures; materials2 = materials; memory2 = memory; }
                    else Say($"after room 2 / after room {n}: objects {objects2} / {objects}, meshes {meshes2} / {meshes}, textures {textures2} / {textures}, " +
                             $"materials {materials2} / {materials}, memory {memory2} / {memory} MB");
                    if (n > 2 && (meshes > meshes2 + 25 || textures > textures2 + 15 || materials > materials2 + 25)) Problem("something leaks between rooms");
                }
            }

            swaps.Sort();
            Say($"ok: {ChainRooms} rooms in a row, all different. Types {types}, monsters {budgets.Trim()}, most alive {mostAlive}");
            Say($"frame that swaps the room: usually {swaps[swaps.Count / 2]:0.0} ms, worst {swaps[swaps.Count - 1]:0.0} ms. Next room not ready in time on {waited} frames");
            Say($"middle frame time in fights, test bot included: {early:0.0} ms in the first rooms, {late:0.0} ms in the last ones");
            if (mostAlive > G.Spawner.MaxAlive) Problem($"more alive than allowed | {mostAlive}");
            if (swaps[swaps.Count - 1] > 50f) Problem($"slow swap | {swaps[swaps.Count - 1]:0} ms");
        }

        static int Count<T>() where T : Object => Resources.FindObjectsOfTypeAll<T>().Length;

        static void TurnCamera(Vector3 dir) => typeof(TopDownCamera).GetProperty("Yaw").SetValue(null, Quaternion.LookRotation(dir).eulerAngles.y);

        /// <summary>Player and camera as seen from the corridor, which must be the same before and after a swap.</summary>
        static (Vector3 player, Vector3 camera, float yaw) View(Room room, bool arriving, int exit)
        {
            var d = arriving ? room.Entrance : room.Exits[exit];
            var forward = arriving ? d.Inward : -d.Inward;
            var start = arriving ? d.Position - d.Inward * RoomGeometry.Passage.Length : d.Position;
            var back = Quaternion.Inverse(Quaternion.LookRotation(forward));
            var cam = Camera.main.transform;
            return (back * (P.transform.position - start), back * (cam.position - start), (back * cam.rotation).eulerAngles.y);
        }

        static IEnumerator SameRunTwice()
        {
            var runs = new List<string>();
            for (int run = 0; run < 2; run++)
            {
                var load = Load(4242);
                while (load.MoveNext()) yield return null;
                Time.captureDeltaTime = 1f / 60f;
                string log = "";
                for (int n = 1; n <= 4; n++)
                {
                    log += Fingerprint() + string.Join(",", G.Offers.Select(o => $"{o.Type}{o.Reward}{o.Danger}")) + ";";
                    // F2 clears a room at once.
                    for (int f = 0; f < 600 && !(G.IsRoomClear && !G.IsLevelingUp); f++)
                    {
                        if (G.IsLevelingUp) PickUpgrade(); else Press(f % 20 == 10 ? new[] { Key.F2 } : new Key[0]);
                        yield return null;
                    }
                    Press();
                    P.Teleport(G.Room.Exits[0].Position + G.Room.Exits[0].Inward * 1.6f);
                    for (int f = 0; f < 600; f++)
                    {
                        bool there = G.Room.Number > n;
                        LetGo(StickFor(there ? G.Room.Entrance.Inward : -G.Room.Exits[0].Inward));
                        if (G.IsLevelingUp) PickUpgrade();
                        yield return null;
                        if (G.Room.Number > n && G.Spawner.Phase != RoomPhase.Entering) break;
                    }
                }
                runs.Add(log);
            }
            Check(runs[0] == runs[1] && G.Room.Number == 5, "the same seed and doors give the same 4 rooms and offers again");
        }
    }
}
