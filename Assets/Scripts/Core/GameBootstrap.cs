using UnityEngine;
using UnityEngine.SceneManagement;

namespace SwarmRogue
{
    /// <summary>
    /// Builds the gray-box game automatically when you press Play, in any scene.
    /// No prefabs or scene setup needed. Remove this once real scenes exist.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            GameManager.NextSeed = null; // every press of Play is a new room
            GameManager.EnemiesOff = false;
            Ensure();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        static void Ensure()
        {
            if (Object.FindFirstObjectByType<GameManager>() != null) return;
            new GameObject("GameManager").AddComponent<GameManager>();
        }
    }
}
