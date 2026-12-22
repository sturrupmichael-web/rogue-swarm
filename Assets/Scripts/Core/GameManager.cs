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

        public RunRng Rng { get; private set; }
        public Room Room { get; private set; }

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

        void Awake()
        {
            I = this;
            Time.timeScale = 1f;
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
            Room = RoomBuilder.Generate(Rng);
            WorldTerrain.SetRoom(Room);
            RoomBuilder.BuildVisuals(Room);

            if (FindFirstObjectByType<Light>() == null)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(RunRoot, false);
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }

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
        }

        void Update()
        {
            if (GameInput.NewSeedPressed()) { Restart(RunRng.NewSeed()); return; }

            if (IsGameOver)
            {
                if (GameInput.RestartPressed()) Restart(Rng.Seed);
                return;
            }

            if (IsLevelingUp)
            {
                int pick = GameInput.ChoicePressed();
                if (pick >= 0 && pick < choices.Count) Choose(pick);
                return;
            }

            if (IsRoomClear)
            {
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
            IsLevelingUp = true;
            Time.timeScale = 0f;
        }

        void Choose(int index)
        {
            choices[index].Apply();
            pendingLevelUps--;
            IsLevelingUp = false;
            Time.timeScale = 1f;
            if (pendingLevelUps > 0) OpenLevelUp();
        }

        /// <summary>The whole monster budget is dead: call in the gems and show the banner.</summary>
        public void RoomClear()
        {
            if (IsRoomClear || IsGameOver) return;
            IsRoomClear = true;
            XpGem.CollectAll();
        }

        public void GameOver()
        {
            IsGameOver = true;
            IsLevelingUp = false;
            Time.timeScale = 0f;
        }

        /// <summary>Wipes the run and builds a fresh one. Works in unsaved scenes too.</summary>
        void Restart(int seed)
        {
            Time.timeScale = 1f;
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
            GUI.Label(new Rect(20, 66, 600, 36), $"Level {Level}    Kills {Kills}    {mins:00}:{secs:00}    Enemies left {Spawner.Remaining}", label);
            GUI.Label(new Rect(20, 98, 600, 36), $"Seed {Rng.Seed:000000}    {Spawner.Phase}", label);

            if (IsRoomClear && !IsLevelingUp && !IsGameOver)
            {
                GUI.Label(new Rect(0, 200, w, 80), "ROOM CLEAR", big);
                GUI.Label(new Rect(0, 280, w, 40), "R: same room again    N: new room", center);
            }

            if (IsLevelingUp)
            {
                Dim(w);
                GUI.Label(new Rect(0, 220, w, 80), "LEVEL UP! Pick one (1, 2, 3)", big);
                float bw = 380, bh = 200, gap = 40;
                float x0 = (w - (bw * choices.Count + gap * (choices.Count - 1))) / 2f;
                for (int i = 0; i < choices.Count; i++)
                {
                    var r = new Rect(x0 + i * (bw + gap), 380, bw, bh);
                    if (GUI.Button(r, $"[{i + 1}]  {choices[i].Name}\n\n{choices[i].Description}", button))
                        Choose(i);
                }
            }

            if (IsGameOver)
            {
                Dim(w);
                GUI.Label(new Rect(0, 300, w, 80), "YOU DIED", big);
                GUI.Label(new Rect(0, 400, w, 60), $"Survived {mins:00}:{secs:00}  ·  Level {Level}  ·  {Kills} kills", center);
                if (GUI.Button(new Rect(w / 2f - 160, 500, 320, 80), "Restart (R)", button)) Restart(Rng.Seed);
                GUI.Label(new Rect(0, 600, w, 40), "N: new room", center);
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

        static void Dim(float w)
        {
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.65f);
            GUI.DrawTexture(new Rect(0, 0, w, 1080), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
