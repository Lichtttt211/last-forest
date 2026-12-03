using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace LastForest
{
    /// <summary>
    /// Penghubung ringan antara seluruh UI LastForest (PauseMenu, GameOver, HUDPrompts,
    /// GuideSystem, SaveSystem, SceneLoader) dengan sistem gameplay Map 1 & Map 2.
    /// </summary>
    public class LastForestGameplayBridge : MonoBehaviour
    {
        public static LastForestGameplayBridge Instance { get; private set; }
        public static bool IsStagingPlayerForAnotherScene { get; set; } = false;

        [Header("Konfigurasi Area Scene (Kosong = Otomatis dari Nama Scene)")]
        public string chapterTitleOverride = "";
        public string areaNameOverride = "";
        public string objectiveTitleOverride = "";
        public string objectiveSubOverride = "";

        private PlayerMovement cachedPlayer;
        private float accumulatedPlayTime = 0f;
        private bool bridgeInitialized = false;
        private bool initialSaveApplied = false;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureEventSystem();
        }

        private void OnEnable()
        {
            ZonaCheckpoint.OnCheckpointActivated += HandleCheckpointActivated;
        }

        private void OnDisable()
        {
            ZonaCheckpoint.OnCheckpointActivated -= HandleCheckpointActivated;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (IsStagingPlayerForAnotherScene) return;
            InitializeBridgeIfNeeded();
            ApplyLoadedSaveIfRequested();
        }

        private void InitializeBridgeIfNeeded()
        {
            if (bridgeInitialized) return;
            bridgeInitialized = true;

            Time.timeScale = 1f;
            cachedPlayer = FindAnyObjectByType<PlayerMovement>();

            // Muat total play time dari save terakhir jika ada
            var existingSave = SaveSystem.Load();
            if (existingSave != null) accumulatedPlayTime = existingSave.playTimeSeconds;

            WireUiCallbacks();
            HideClutterGameplayUI();
        }

        private void HideClutterGameplayUI()
        {
            // Layar gameplay bersih ala Little Nightmares II: sembunyikan Objective, Checklist Guide 1/6,
            // Legend pojok kiri bawah, Waypoint, Hint otomatis, dan Banner "Chapter I" yang mengganggu imersi!
            if (GuideSystemUI.Instance != null)
            {
                var g = GuideSystemUI.Instance;
                g.listenForTutorialInputs = false;
                g.syncBottomPromptWithActiveStep = false;
                g.idleHintSeconds = 0f;

                if (g.objectiveGroup != null) g.objectiveGroup.gameObject.SetActive(false);
                if (g.checklistGroup != null) g.checklistGroup.gameObject.SetActive(false);
                if (g.waypointGroup != null) g.waypointGroup.gameObject.SetActive(false);
                if (g.hintBannerGroup != null) g.hintBannerGroup.gameObject.SetActive(false);
                if (g.quickLegendText != null) g.quickLegendText.gameObject.SetActive(false);
            }

            if (HUDPromptsUI.Instance != null)
            {
                HUDPromptsUI.Instance.HidePrompt();
                HUDPromptsUI.Instance.SetDangerLevel(0f);
                if (HUDPromptsUI.Instance.bannerGroup != null)
                    HUDPromptsUI.Instance.bannerGroup.gameObject.SetActive(false);
                if (HUDPromptsUI.Instance.dangerVignette != null)
                    HUDPromptsUI.Instance.dangerVignette.gameObject.SetActive(false);
            }

            if (GameOverUI.Instance != null)
            {
                GameOverUI.Instance.Hide();
                GameOverUI.Instance.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            bool paused = PauseMenuUI.Instance != null && PauseMenuUI.Instance.IsPaused;
            bool gameOver = GameOverUI.Instance != null && GameOverUI.Instance.IsVisible;
            if (!paused && !gameOver)
            {
                accumulatedPlayTime += Time.unscaledDeltaTime;
            }
        }

        private void WireUiCallbacks()
        {
            if (PauseMenuUI.Instance != null)
            {
                PauseMenuUI.Instance.mainMenuSceneName = "MainMenu";
                PauseMenuUI.Instance.openOnStart = false;
                PauseMenuUI.Instance.customRestartHandler = RestartAtCheckpoint;
                PauseMenuUI.Instance.onBeforeExitMainMenu = CleanupPersistentGameplayBeforeMainMenu;
            }

            if (GameOverUI.Instance != null)
            {
                GameOverUI.Instance.mainMenuSceneName = "MainMenu";
                GameOverUI.Instance.customRestartHandler = RestartAtCheckpoint;
                GameOverUI.Instance.onBeforeExitMainMenu = CleanupPersistentGameplayBeforeMainMenu;
            }
        }

        public void ApplyLoadedSaveIfRequested()
        {
            if (IsStagingPlayerForAnotherScene) return;
            InitializeBridgeIfNeeded();
            if (initialSaveApplied) return;

            if (cachedPlayer == null) cachedPlayer = FindAnyObjectByType<PlayerMovement>();

            string activeScene = SceneManager.GetActiveScene().name;
            if (SaveSystem.ShouldLoadSave)
            {
                // Jika Aru belum tersedia (misal sedang proses staging), tunggu dipanggil lagi oleh SceneLoader
                if (cachedPlayer == null) return;

                initialSaveApplied = true;
                SaveSystem.ShouldLoadSave = false;

                SaveData data = SaveSystem.Load();
                if (data != null && data.sceneName == activeScene)
                {
                    bool hasValidTarget = false;
                    Vector3 targetPos = cachedPlayer.transform.position;
                    Quaternion targetRot = cachedPlayer.transform.rotation;
                    ZonaCheckpoint matchedCp = null;
                    ZonaCheckpoint[] allCps = FindObjectsByType<ZonaCheckpoint>(FindObjectsSortMode.None);

                    // Prioritas 1: cocokkan objek ZonaCheckpoint persis yang terakhir dilewati!
                    if (!string.IsNullOrEmpty(data.checkpointObjectName))
                    {
                        for (int i = 0; i < allCps.Length; i++)
                        {
                            if (allCps[i] != null && allCps[i].gameObject.name == data.checkpointObjectName)
                            {
                                matchedCp = allCps[i];
                                break;
                            }
                        }
                    }

                    // Prioritas 2: LOAD HANYA BOLEH MUNCUL DI ZONACHECKPOINT TERAKHIR YANG DILEWATI!
                    // (Sekaligus memperbaiki file save lama yang belum menyimpan checkpointObjectName)
                    if (matchedCp == null && allCps.Length > 0)
                    {
                        bool isDummyCoord = Mathf.Abs(data.playerX - 1.55f) < 0.02f
                                         && Mathf.Abs(data.playerY) < 0.02f
                                         && Mathf.Abs(data.playerZ - 0.85f) < 0.02f;

                        if (!isDummyCoord)
                        {
                            // Cari ZonaCheckpoint terjauh yang posisinya sudah dilewati (spawnX <= savedX + 2.0f)
                            float bestX = float.NegativeInfinity;
                            for (int i = 0; i < allCps.Length; i++)
                            {
                                ZonaCheckpoint cp = allCps[i];
                                if (cp == null || !cp.isActiveAndEnabled) continue;
                                Vector3 cpPos = cp.HitungPosisiSpawn();
                                if (cpPos.x <= data.playerX + 2.0f && cpPos.x > bestX)
                                {
                                    bestX = cpPos.x;
                                    matchedCp = cp;
                                }
                            }
                        }

                        // Di Map 2, jika belum ada yang cocok (misal save awal Map 2), selalu gunakan ZonaCheckpoint pertama (Checkpoint_AwalMap2)
                        if (matchedCp == null && activeScene == "Map2_Showcase")
                        {
                            for (int i = 0; i < allCps.Length; i++)
                            {
                                ZonaCheckpoint cp = allCps[i];
                                if (cp == null || !cp.isActiveAndEnabled) continue;
                                if (matchedCp == null || cp.urutanCheckpoint < matchedCp.urutanCheckpoint)
                                    matchedCp = cp;
                            }
                        }
                    }

                    if (matchedCp != null)
                    {
                        targetPos = matchedCp.HitungPosisiSpawn();
                        targetRot = matchedCp.HitungRotasiSpawn();
                        hasValidTarget = true;

                        // Perbaiki file save lama secara otomatis agar checkpointObjectName & koordinat tersimpan tepat di spawn checkpoint
                        if (string.IsNullOrEmpty(data.checkpointObjectName) || data.checkpointObjectName != matchedCp.gameObject.name)
                        {
                            SaveProgress(
                                activeScene,
                                string.IsNullOrEmpty(matchedCp.namaCheckpoint) ? matchedCp.gameObject.name : matchedCp.namaCheckpoint,
                                matchedCp.gameObject.name,
                                targetPos,
                                targetRot);
                        }
                    }

                    if (hasValidTarget)
                    {
                        if (ZonaCheckpoint.CariTinggiTanahAman(targetPos, out float safeY))
                        {
                            targetPos.y = safeY + 0.05f;
                        }

                        CharacterController cc = cachedPlayer.GetComponent<CharacterController>();
                        if (cc != null) cc.enabled = false;
                        cachedPlayer.transform.position = targetPos;
                        cachedPlayer.transform.rotation = targetRot;
                        if (cc != null) cc.enabled = true;

                        cachedPlayer.ForceFallingState(false);
                        cachedPlayer.ResetFluidPhysicsState();

                        // Pulihkan status ZonaCheckpoint aktif agar jika mati setelah Load tetap respawn di checkpoint ini!
                        ZonaCheckpoint.RestoreSavedCheckpoint(
                            activeScene,
                            matchedCp != null ? matchedCp.namaCheckpoint : data.checkpointName,
                            matchedCp != null ? matchedCp.gameObject.name : data.checkpointObjectName,
                            targetPos,
                            targetRot,
                            matchedCp != null ? matchedCp.urutanCheckpoint : int.MinValue,
                            matchedCp);

                        // Jika checkpoint tersimpan berada sesudah ZonaSpawnHunter, pastikan Hunter & ShootableTarget aktif
                        ZonaSpawnHunter zonaHunter = FindFirstObjectByType<ZonaSpawnHunter>();
                        if (zonaHunter != null && targetPos.x >= zonaHunter.transform.position.x - 1.0f)
                        {
                            zonaHunter.AktifkanHunterSekarang(cachedPlayer);
                        }

                        Camera cam = Camera.main;
                        CameraMove cm = cam != null ? cam.GetComponent<CameraMove>() : null;
                        if (cm != null) cm.SnapToTargetImmediate();

                        PathMoonlightFollow moon = FindFirstObjectByType<PathMoonlightFollow>();
                        if (moon != null)
                        {
                            moon.target = cachedPlayer.transform;
                            moon.transform.position = cachedPlayer.transform.position + moon.lightOffset;
                            moon.transform.LookAt(cachedPlayer.transform.position + moon.lookOffset);
                        }
                    }
                }
            }
            else if (activeScene == "Map2_Showcase" && cachedPlayer != null)
            {
                initialSaveApplied = true;

                // Hanya auto-save saat PERTAMA KALI memasuki Map 2 dari Map 1!
                // JANGAN pernah menimpa save Map 2 yang sudah melewati checkpoint lebih jauh (misal saat mati & reload scene).
                SaveData existing = SaveSystem.Load();
                if (existing == null || existing.sceneName != "Map2_Showcase")
                {
                    Vector3 initPos = cachedPlayer.transform.position;
                    Quaternion initRot = cachedPlayer.transform.rotation;
                    string initCpName = "Awal Map 2 (Puncak Lereng)";
                    string initCpObj = "";

                    if (ZonaCheckpoint.TryGetFallbackSpawnInScene(out Vector3 cpPos, out Quaternion cpRot))
                    {
                        initPos = cpPos;
                        initRot = cpRot;
                        ZonaCheckpoint[] allCps = FindObjectsByType<ZonaCheckpoint>(FindObjectsSortMode.None);
                        ZonaCheckpoint first = null;
                        for (int i = 0; i < allCps.Length; i++)
                        {
                            if (allCps[i] == null || !allCps[i].isActiveAndEnabled) continue;
                            if (first == null || allCps[i].urutanCheckpoint < first.urutanCheckpoint) first = allCps[i];
                        }
                        if (first != null)
                        {
                            initCpName = string.IsNullOrEmpty(first.namaCheckpoint) ? first.gameObject.name : first.namaCheckpoint;
                            initCpObj = first.gameObject.name;
                        }
                    }

                    SaveProgress(activeScene, initCpName, initCpObj, initPos, initRot);
                }
            }
            else
            {
                initialSaveApplied = true;
            }
        }

        private void HandleCheckpointActivated(string sceneName, string checkpointName, Vector3 pos, Quaternion rot)
        {
            if (IsStagingPlayerForAnotherScene) return;
            SaveProgress(sceneName, checkpointName, ZonaCheckpoint.CheckpointObjectNameAktif, pos, rot);
            if (HUDPromptsUI.Instance != null)
            {
                HUDPromptsUI.Instance.ShowToast($"Checkpoint — {checkpointName}");
            }
        }

        private void SaveProgress(string sceneName, string checkpointName, string checkpointObjectName, Vector3 pos, Quaternion rot)
        {
            SaveData data = SaveSystem.Load() ?? new SaveData();
            data.sceneName = sceneName;
            data.checkpointName = string.IsNullOrEmpty(checkpointName) ? sceneName : checkpointName;
            data.checkpointObjectName = checkpointObjectName ?? "";
            data.playerX = pos.x;
            data.playerY = pos.y;
            data.playerZ = pos.z;
            data.playerRotY = rot.eulerAngles.y;
            data.playTimeSeconds = accumulatedPlayTime;
            SaveSystem.Save(data);
        }

        public void RestartAtCheckpoint()
        {
            Time.timeScale = 1f;
            if (cachedPlayer == null) cachedPlayer = FindAnyObjectByType<PlayerMovement>();

            AruRagdollDeath ragdoll = cachedPlayer != null ? cachedPlayer.GetComponent<AruRagdollDeath>() : null;
            if (ragdoll != null)
            {
                ragdoll.RestartFromCheckpointNow();
                return;
            }

            SceneLoader.LoadScene(SceneManager.GetActiveScene().name);
        }

        /// <summary>
        /// Membersihkan objek gameplay yang masuk DontDestroyOnLoad (misal setelah transisi Map 1 -> Map 2)
        /// sebelum kembali ke MainMenu agar kamera & AudioListener MainMenu tidak bentrok!
        /// </summary>
        public static void CleanupPersistentGameplayBeforeMainMenu()
        {
            Time.timeScale = 1f;

            var players = FindObjectsByType<PlayerMovement>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].gameObject.scene.name == "DontDestroyOnLoad")
                    Destroy(players[i].gameObject);
            }

            var cams = FindObjectsByType<CameraMove>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].gameObject.scene.name == "DontDestroyOnLoad")
                    Destroy(cams[i].gameObject);
            }

            var lights = FindObjectsByType<PathMoonlightFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].gameObject.scene.name == "DontDestroyOnLoad")
                    Destroy(lights[i].gameObject);
            }

            if (MapTransitionManager.Instance != null)
            {
                Destroy(MapTransitionManager.Instance.gameObject);
            }

            InGameMusicController.StopMusicNow();
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }
            else if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                var legacy = es.GetComponent<StandaloneInputModule>();
                if (legacy != null) Destroy(legacy);
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
        }
    }
}
