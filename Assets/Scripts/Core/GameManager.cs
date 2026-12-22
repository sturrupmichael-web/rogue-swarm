using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    /// <summary>
    /// Owns the run: builds the room, tracks XP, levels, kills and time,
    /// pauses for level-up choices, and handles room clear, game over and restart.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        /// <summary>Everything a run creates lives under this, so restart can wipe it in one go.</summary>
        public static Transform RunRoot { get; private set; }

        public PlayerController Player { get; private set; }
        public MagicMissileWeapon Weapon { get; private set; }
        public EnemySpawner Spawner { get; private set; }

        /// <summary>The seed the next run will use. Empty = pick a random one.</summary>
        public static int? NextSeed;

        /// <summary>Debug: an empty room for trying out movement. Stays on through restarts.</summary>
        public static bool EnemiesOff;

        public RunRng Rng { get; private set; }
        public Room Room { get; private set; }
        public RoomView View { get; private set; }
        public RoomChain Chain { get; private set; }

        /// <summary>What the current room is, and what is behind each of its exits.</summary>
        public DoorOffer Offer { get; private set; }
        public List<DoorOffer> Offers { get; private set; }

        public Pool<Enemy> EnemyPool { get; private set; }
        public Pool<MagicMissile> MissilePool { get; private set; }
        public Pool<XpGem> GemPool { get; private set; }

        public int Level { get; private set; } = 1;
        public int Xp { get; private set; }
        public int XpToNext { get; private set; } = 5;
        public int Kills { get; private set; }
        public float RunTime { get; private set; }
        public bool IsLevelingUp { get; private set; }
        public bool IsGameOver { get; private set; }
        public bool IsRoomClear { get; private set; }

        int pendingLevelUps;
        List<Upgrade> choices = new List<Upgrade>();
        int selected;
        float menuOpenFor;
        float clearFor;
        const float ClearBannerSeconds = 2.5f;

        // The jump button also confirms, so ignore it for a moment: a level-up can pop up mid-jump.
        const float ConfirmDelay = 0.35f;

        void Awake()
        {
            I = this;
            TimeControl.Reset();
            RunRoot = new GameObject("Run").transform;
            Rng = new RunRng(NextSeed ?? RunRng.NewSeed());
            NextSeed = null;
            EnemyPool = new Pool<Enemy>(Enemy.Create);
            MissilePool = new Pool<MagicMissile>(MagicMissile.Create);
            GemPool = new Pool<XpGem>(XpGem.Create);
            BuildWorld();
        }

        void OnDestroy()
        {
            if (I == this) I = null;
        }

        void BuildWorld()
        {
            UseRoom(RoomBuilder.Generate(Rng), DoorOffer.Opening());

            var sun = FindFirstObjectByType<Light>();
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(RunRoot, false);
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
            }
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f); // RoomChain turns it

            // Player: a blue capsule (the wizard) with a small "nose" showing which way it faces.
            var p = Prims.Make(PrimitiveType.Capsule, "Player", new Color(0.3f, 0.5f, 1f));
            p.transform.SetPositionAndRotation(WorldTerrain.OnGround(Room.PlayerStart, 1f), Quaternion.LookRotation(Room.Entrance.Inward));
            var nose = Prims.Make(PrimitiveType.Cube, "Nose", new Color(0.9f, 0.9f, 1f), p.transform);
            nose.transform.localPosition = new Vector3(0f, 0.4f, 0.5f);
            nose.transform.localScale = new Vector3(0.25f, 0.25f, 0.3f);
            Player = p.AddComponent<PlayerController>();
            Weapon = p.AddComponent<MagicMissileWeapon>();

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
            }
            var follow = cam.GetComponent<TopDownCamera>();
            if (follow == null) follow = cam.gameObject.AddComponent<TopDownCamera>();
            follow.Follow(p.transform);

            Spawner = gameObject.AddComponent<EnemySpawner>();
            Spawner.BeginRoom(Room, View.Root, Offer);
            Spawner.StartFight();
            Chain = gameObject.AddComponent<RoomChain>();
            Chain.Begin(follow, sun);
        }

        /// <summary>Makes this the room that everything asks about, and builds it.</summary>
        void UseRoom(Room room, DoorOffer offer)
        {
            Room = room;
            Offer = offer;
            Offers = DoorOffer.Roll(Rng.Doors, room.Exits.Count, !offer.IsFight);
            RoomShape.Current = room.Shape;
            WorldTerrain.SetRoom(room);
            View = RoomBuilder.BuildVisuals(room);
            for (int i = 0; i < room.Exits.Count; i++) RoomBuilder.BuildSign(room.Exits[i], Offers[i], View.Root);
        }

        /// <summary>Swaps the old room for the next one. The player keeps everything; RoomChain moves it over.</summary>
        public void EnterRoom(Room room, DoorOffer offer)
        {
            MagicMissile.RemoveAll();
            XpGem.GrantAll();
            View.Root.gameObject.SetActive(false);
            Destroy(View.Root.gameObject);
            Rng = new RunRng(Rng.Seed, Rng.Floor, room.Number);
            IsRoomClear = false;
            UseRoom(room, offer);
            Spawner.BeginRoom(room, View.Root, offer);
        }

        void Update()
        {
            TimeControl.Tick();
            if (GameInput.NewSeedPressed()) { Restart(RunRng.NewSeed()); return; }

            if (GameInput.ToggleEnemiesPressed())
            {
                EnemiesOff = !EnemiesOff;
                Spawner.EnemiesToggled();
            }

            if (IsGameOver)
            {
                if (GameInput.RestartPressed()) Restart(Rng.Seed);
                return;
            }

            if (IsLevelingUp)
            {
                int pick = GameInput.ChoicePressed();
                menuOpenFor += Time.unscaledDeltaTime;
                selected = (selected + GameInput.MenuMove() + choices.Count) % choices.Count;
                if (pick < 0 && menuOpenFor > ConfirmDelay && GameInput.ConfirmPressed()) pick = selected;
                if (pick >= 0 && pick < choices.Count) Choose(pick);
                return;
            }

            if (GameInput.ClearRoomPressed()) Spawner.ClearNow();

            if (IsRoomClear)
            {
                clearFor += Time.deltaTime;
                if (GameInput.RestartPressed()) Restart(Rng.Seed);
                return;
            }

            RunTime += Time.deltaTime;
        }

        public void OnEnemyKilled(Enemy e)
        {
            Kills++;
            XpGem.Spawn(e.transform.position, e.Def.Xp);
        }

        public void AddXp(int amount)
        {
            if (IsGameOver) return;
            Xp += amount;
            while (Xp >= XpToNext)
            {
                Xp -= XpToNext;
                Level++;
                XpToNext = 5 + (Level - 1) * 4;
                pendingLevelUps++;
            }
            if (pendingLevelUps > 0 && !IsLevelingUp) OpenLevelUp();
        }

        void OpenLevelUp()
        {
            choices = Upgrades.RollChoices(this, 3);
            if (choices.Count == 0) { pendingLevelUps = 0; return; }
            selected = 0;
            menuOpenFor = 0f;
            IsLevelingUp = true;
            TimeControl.Paused = true;
        }

        void Choose(int index)
        {
            choices[index].Apply();
            pendingLevelUps--;
            IsLevelingUp = false;
            TimeControl.Paused = false;
            if (pendingLevelUps > 0) OpenLevelUp();
        }

        /// <summary>The whole monster budget is dead: call in the gems and show the banner.</summary>
        public void RoomClear()
        {
            if (IsRoomClear || IsGameOver) return;
            IsRoomClear = true;
            clearFor = 0f;
            XpGem.CollectAll();
            Chain.OpenExits();
            switch (Offer.Reward)
            {
                case RoomReward.Heal: Player.Heal(DoorOffer.HealAmount); break;
                case RoomReward.Xp: AddXp(DoorOffer.XpAmount); break;
                case RoomReward.Upgrade:
                    pendingLevelUps++;
                    if (!IsLevelingUp) OpenLevelUp();
                    break;
            }
        }

        public void GameOver()
        {
            IsGameOver = true;
            IsLevelingUp = false;
            TimeControl.Paused = true;
        }

        /// <summary>Wipes the run and builds a fresh one. Works in unsaved scenes too.</summary>
        void Restart(int seed)
        {
            NextSeed = seed;
            // Destroy only happens at the end of the frame, so switch the old run off first:
            // it must not move, spawn or be found while the new one is being built.
            if (RunRoot != null)
            {
                RunRoot.gameObject.SetActive(false);
                Destroy(RunRoot.gameObject);
            }
            RunRoot = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
            new GameObject("GameManager").AddComponent<GameManager>();
        }

        // ---------- Gray-box HUD (Unity IMGUI, no setup needed) ----------

        GUIStyle label, big, center, button;

        void OnGUI()
        {
            if (Player == null) return;
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;

            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
                label.normal.textColor = Color.white;
                big = new GUIStyle(label) { fontSize = 56, alignment = TextAnchor.MiddleCenter };
                center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
                button = new GUIStyle(GUI.skin.button) { fontSize = 26, wordWrap = true, alignment = TextAnchor.MiddleCenter };
            }

            // XP bar across the top.
            Bar(new Rect(0, 0, w, 18), (float)Xp / XpToNext, new Color(0.3f, 0.6f, 1f));
            // HP bar.
            Bar(new Rect(20, 30, 360, 28), Player.Hp / Player.MaxHp, new Color(0.85f, 0.2f, 0.2f));
            GUI.Label(new Rect(28, 28, 360, 32), $"HP {Mathf.CeilToInt(Player.Hp)} / {Mathf.CeilToInt(Player.MaxHp)}", label);

            int mins = (int)(RunTime / 60f), secs = (int)(RunTime % 60f);
            GUI.Label(new Rect(20, 66, 1200, 36), $"Level {Level}    Kills {Kills}    {mins:00}:{secs:00}    Enemies left {Spawner.Remaining}", label);
            GUI.Label(new Rect(20, 98, 1200, 36), $"Room {Room.Number}  {Offer.Type}    Seed {Rng.Seed:000000}    {(EnemiesOff ? "Enemies OFF (F1)" : Spawner.Phase.ToString())}", label);

            // Dash charges, the next one filling up.
            for (int i = 0; i < Player.MaxDashCharges; i++)
            {
                float fill = i < Player.DashCharges ? 1f : i == Player.DashCharges ? Player.RechargeProgress : 0f;
                Bar(new Rect(20 + i * 98, 140, 90, 14), fill, fill >= 1f ? new Color(0.45f, 0.8f, 1f) : new Color(0.3f, 0.45f, 0.6f));
            }

            if (TimeControl.IsSlowed && !TimeControl.Paused)
            {
                Tint(w, new Color(0.3f, 0.6f, 1f, 0.12f));
                GUI.Label(new Rect(0, 320, w, 80), "PERFECT DODGE", big);
            }

            if (IsRoomClear && !IsLevelingUp && !IsGameOver)
            {
                if (clearFor < ClearBannerSeconds)
                {
                    GUI.Label(new Rect(0, 200, w, 80), "ROOM CLEAR", big);
                    GUI.Label(new Rect(0, 280, w, 40), $"Reward: {Offer.RewardText}", center);
                }
                GUI.Label(new Rect(0, 1020, w, 40), "Walk through a door    ·    R (Start): restart the run", center);
            }

            if (IsLevelingUp)
            {
                Dim(w);
                GUI.Label(new Rect(0, 220, w, 80), "Pick an upgrade", big);
                float bw = 380, bh = 200, gap = 40;
                float x0 = (w - (bw * choices.Count + gap * (choices.Count - 1))) / 2f;
                for (int i = 0; i < choices.Count; i++)
                {
                    var r = new Rect(x0 + i * (bw + gap), 380, bw, bh);
                    if (i == selected) Bar(new Rect(r.x - 8, r.y - 8, bw + 16, bh + 16), 1f, new Color(1f, 0.85f, 0.3f));
                    if (GUI.Button(r, $"[{i + 1}]  {choices[i].Name}\n\n{choices[i].Description}", button))
                        Choose(i);
                }
                GUI.Label(new Rect(0, 600, w, 40), "1, 2, 3 or click    ·    gamepad: left / right, then A", center);
            }

            if (IsGameOver)
            {
                Dim(w);
                GUI.Label(new Rect(0, 300, w, 80), "YOU DIED", big);
                GUI.Label(new Rect(0, 400, w, 60), $"Room {Room.Number}  ·  {mins:00}:{secs:00}  ·  Level {Level}  ·  {Kills} kills", center);
                if (GUI.Button(new Rect(w / 2f - 160, 500, 320, 80), "Restart (R / Start)", button)) Restart(Rng.Seed);
                GUI.Label(new Rect(0, 600, w, 40), "N (Select): new room", center);
            }
        }

        static void Bar(Rect r, float fill, Color c)
        {
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fill), r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Dim(float w) => Tint(w, new Color(0, 0, 0, 0.65f));

        static void Tint(float w, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(0, 0, w, 1080), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
