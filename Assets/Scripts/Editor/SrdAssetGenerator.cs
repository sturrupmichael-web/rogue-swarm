using System.IO;
using UnityEditor;
using UnityEngine;

namespace SwarmRogue.EditorTools
{
    /// <summary>
    /// Menu: Rogue Swarm > Generate SRD Assets.
    /// Creates (or updates) one .asset per SRD monster in Assets/Data/Monsters, one per spell in
    /// Assets/Data/Spells, and the MonsterDatabase in Assets/Resources that the game loads.
    /// Also runs once by itself the first time the project compiles without a database.
    /// </summary>
    [InitializeOnLoad]
    public static class SrdAssetGenerator
    {
        const string MonsterFolder = "Assets/Data/Monsters";
        const string SpellFolder = "Assets/Data/Spells";
        const string DatabasePath = "Assets/Resources/MonsterDatabase.asset";

        static SrdAssetGenerator()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<MonsterDatabase>(DatabasePath) != null) return;
                if (File.Exists(DatabasePath)) return; // exists but not imported yet
                Generate(overwrite: false);
                Debug.Log("Rogue Swarm: created the SRD monster and spell data files (first run).");
            };
        }

        [MenuItem("Rogue Swarm/Generate SRD Assets")]
        static void GenerateFromMenu()
        {
            if (!EditorUtility.DisplayDialog("Generate SRD Assets",
                    "Create any missing monster and spell files, and reset the built-in SRD monsters " +
                    "(Goblin, Kobold, ... Ogre) to their default numbers?\n\nMonsters you added yourself are kept.",
                    "Generate", "Cancel"))
                return;
            Generate(overwrite: true);
            Debug.Log("Rogue Swarm: SRD monster and spell data files generated.");
        }

        /// <param name="overwrite">Reset existing built-in assets to the catalog numbers.</param>
        public static void Generate(bool overwrite)
        {
            EnsureFolder(MonsterFolder);
            EnsureFolder(SpellFolder);
            EnsureFolder("Assets/Resources");

            var db = AssetDatabase.LoadAssetAtPath<MonsterDatabase>(DatabasePath);
            if (db == null)
            {
                db = ScriptableObject.CreateInstance<MonsterDatabase>();
                AssetDatabase.CreateAsset(db, DatabasePath);
            }

            foreach (var e in SrdCatalog.Monsters)
            {
                string path = $"{MonsterFolder}/{e.Name}.asset";
                var m = AssetDatabase.LoadAssetAtPath<MonsterData>(path);
                bool isNew = m == null;
                if (isNew)
                {
                    m = ScriptableObject.CreateInstance<MonsterData>();
                    SrdCatalog.Apply(e, m);
                    AssetDatabase.CreateAsset(m, path);
                }
                else if (overwrite)
                {
                    SrdCatalog.Apply(e, m);
                    EditorUtility.SetDirty(m);
                }
                if (!db.Monsters.Contains(m)) db.Monsters.Add(m);
                if (e.Name == "Goblin" && db.HordeMonster == null) db.HordeMonster = m;
            }

            foreach (var e in SrdCatalog.Spells)
            {
                string path = $"{SpellFolder}/{e.Name}.asset";
                var s = AssetDatabase.LoadAssetAtPath<SpellData>(path);
                if (s == null)
                {
                    s = ScriptableObject.CreateInstance<SpellData>();
                    SrdCatalog.Apply(e, s);
                    AssetDatabase.CreateAsset(s, path);
                }
                else if (overwrite)
                {
                    SrdCatalog.Apply(e, s);
                    EditorUtility.SetDirty(s);
                }
                if (!db.Spells.Contains(s)) db.Spells.Add(s);
            }

            db.Monsters.RemoveAll(x => x == null);
            db.Spells.RemoveAll(x => x == null);
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
