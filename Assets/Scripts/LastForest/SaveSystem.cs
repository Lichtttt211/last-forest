using System;
using System.IO;
using UnityEngine;

namespace LastForest
{
    [Serializable]
    public class SaveData
    {
        public string sceneName = "Map1_Showcase";
        public string checkpointName = "Dry Forest";
        public string checkpointObjectName = "";
        public float playerX = 1.55f;
        public float playerY = 0f;
        public float playerZ = 0.85f;
        public float playerRotY = 90f;
        public bool doorOpened = false;
        public string savedAt = "";
        public float playTimeSeconds = 0f;
    }

    public static class SaveSystem
    {
        public const int MaxSlots = 3;
        private const string LegacyFileName = "last_forest_save.json";

        /// <summary>
        /// Slot aktif saat ini (0, 1, atau 2). Otomatis dipakai oleh gameplay auto-save & checkpoint.
        /// </summary>
        public static int ActiveSlot { get; set; } = 0;

        /// <summary>
        /// Set before loading Gameplay scene so GameplayController knows whether to restore saved state.
        /// </summary>
        public static bool ShouldLoadSave { get; set; } = false;

        public static string GetSlotPath(int slot)
        {
            slot = Mathf.Clamp(slot, 0, MaxSlots - 1);
            return Path.Combine(Application.persistentDataPath, $"last_forest_save_slot_{slot}.json");
        }

        public static string SavePath => GetSlotPath(ActiveSlot);

        private static void MigrateLegacyIfNeeded()
        {
            string legacyPath = Path.Combine(Application.persistentDataPath, LegacyFileName);
            string slot0 = GetSlotPath(0);
            if (File.Exists(legacyPath) && !File.Exists(slot0))
            {
                try
                {
                    File.Copy(legacyPath, slot0);
                }
                catch { }
            }
        }

        public static bool HasSave() => HasSave(ActiveSlot);

        public static bool HasSave(int slot)
        {
            MigrateLegacyIfNeeded();
            return File.Exists(GetSlotPath(slot));
        }

        public static bool HasAnySave()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (HasSave(i)) return true;
            }
            return false;
        }

        public static int FindSlotForNewGame()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (!HasSave(i)) return i;
            }
            // Jika semua 3 slot penuh, timpa slot terakhir aktif (atau 0)
            return Mathf.Clamp(ActiveSlot, 0, MaxSlots - 1);
        }

        public static void Save(SaveData data) => Save(ActiveSlot, data);

        public static void Save(int slot, SaveData data)
        {
            if (data == null) return;
            slot = Mathf.Clamp(slot, 0, MaxSlots - 1);
            ActiveSlot = slot;
            data.savedAt = DateTime.Now.ToString("yyyy MM dd - HH:mm");
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(GetSlotPath(slot), json);
            Debug.Log($"[LastForest] Game saved to slot {slot} ({GetSlotPath(slot)})");
        }

        public static SaveData Load() => Load(ActiveSlot);

        public static SaveData Load(int slot)
        {
            MigrateLegacyIfNeeded();
            string path = GetSlotPath(slot);
            if (!File.Exists(path)) return null;
            try
            {
                string json = File.ReadAllText(path);
                return JsonUtility.FromJson<SaveData>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LastForest] Failed to load save slot {slot}: {ex.Message}");
                return null;
            }
        }

        public static void DeleteSave() => DeleteSave(ActiveSlot);

        public static void DeleteSave(int slot)
        {
            string path = GetSlotPath(slot);
            if (File.Exists(path))
            {
                File.Delete(path);
                Debug.Log($"[LastForest] Save slot {slot} deleted.");
            }
            // Hapus juga legacy file jika slot 0 dihapus agar tidak ter-migrasi ulang
            if (slot == 0)
            {
                string legacyPath = Path.Combine(Application.persistentDataPath, LegacyFileName);
                if (File.Exists(legacyPath)) File.Delete(legacyPath);
            }
        }

        public static SaveData CreateNewGameSave(int slot = -1, string sceneName = "Map1_Showcase")
        {
            int targetSlot = slot >= 0 ? Mathf.Clamp(slot, 0, MaxSlots - 1) : FindSlotForNewGame();
            ActiveSlot = targetSlot;
            var data = new SaveData
            {
                sceneName = sceneName,
                checkpointName = sceneName == "Map2_Showcase" ? "Hunter's Woods" : "Dry Forest",
                playerX = 1.55f,
                playerY = 0f,
                playerZ = 0.85f,
                playerRotY = 85f,
                doorOpened = false,
                playTimeSeconds = 0f
            };
            Save(targetSlot, data);
            return data;
        }

        public static string GetDisplayAreaName(SaveData data)
        {
            if (data == null) return "Empty";
            if (!string.IsNullOrEmpty(data.sceneName))
            {
                if (data.sceneName.Contains("Map2")) return "Hunter's Woods";
                if (data.sceneName.Contains("Map1")) return "Dry Forest";
            }
            return string.IsNullOrEmpty(data.checkpointName) ? "Dry Forest" : data.checkpointName;
        }
    }
}
