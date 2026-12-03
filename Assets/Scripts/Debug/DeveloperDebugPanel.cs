using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// PANEL DEVELOPER SEMENTARA (hapus file ini saja jika sudah tidak dibutuhkan).
/// Otomatis muncul saat Play Mode tanpa perlu dipasang ke scene/prefab mana pun.
/// - F1 : Buka / sembunyikan panel
/// - F2 : Toggle Mode Terbang (WASD = gerak ikut kamera, Space = naik, Ctrl/C = turun, Shift = ngebut)
/// - Tombol Teleport ke Map 1 (Map1_Showcase) & Map 2 (Map2_Showcase)
/// </summary>
public class DeveloperDebugPanel : MonoBehaviour
{
    private static DeveloperDebugPanel instance;

    private bool panelTerbuka = true;
    private bool modeTerbang = false;
    private float kecepatanTerbang = 14f;
    private bool sedangTeleportMap = false;

    private PlayerMovement cachedPM;
    private CharacterController cachedCC;
    private Animator cachedAnim;
    private BridgeDeathManager cachedBridgeDeath;
    private bool prevBridgeDeathEnabled = true;

    private GUIStyle boxStyle;
    private GUIStyle headerStyle;
    private GUIStyle labelStyle;
    private GUIStyle btnStyle;
    private GUIStyle btnActiveStyle;
    private Texture2D darkBgTex;
    private Texture2D btnBgTex;
    private Texture2D btnActiveTex;
    private bool stylesReady = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoSpawnDevPanel()
    {
        if (instance != null) return;
        GameObject go = new GameObject("_TempDeveloperDebugPanel");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<DeveloperDebugPanel>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (modeTerbang) SetModeTerbang(false);
        if (instance == this) instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        cachedPM = null;
        cachedCC = null;
        cachedAnim = null;
        cachedBridgeDeath = null;
        if (modeTerbang) SetModeTerbang(false);
    }

    private void RefreshPlayerRefs()
    {
        if (cachedPM == null)
        {
            cachedPM = FindFirstObjectByType<PlayerMovement>();
            if (cachedPM != null)
            {
                cachedCC = cachedPM.GetComponent<CharacterController>();
                cachedAnim = cachedPM.GetComponent<Animator>();
            }
        }
        if (cachedBridgeDeath == null)
        {
            cachedBridgeDeath = FindFirstObjectByType<BridgeDeathManager>();
        }
    }

    private void Update()
    {
        RefreshPlayerRefs();

        if (WasKeyPressed(KeyCode.F1))
        {
            panelTerbuka = !panelTerbuka;
        }

        if (WasKeyPressed(KeyCode.F2) && !sedangTeleportMap)
        {
            SetModeTerbang(!modeTerbang);
        }

        if (panelTerbuka)
        {
            // Pastikan kursor bisa mengklik tombol panel developer
            Cursor.visible = true;
            if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
        }

        if (modeTerbang && cachedPM != null && !sedangTeleportMap)
        {
            UpdateFlyMovement();
        }
    }

    private void SetModeTerbang(bool aktif)
    {
        RefreshPlayerRefs();
        modeTerbang = aktif;

        if (cachedPM == null)
        {
            modeTerbang = false;
            return;
        }

        if (aktif)
        {
            cachedPM.ForceFallingState(false);
            cachedPM.ResetFluidPhysicsState();
            cachedPM.enabled = false;
            if (cachedCC != null) cachedCC.enabled = false;

            if (cachedBridgeDeath != null)
            {
                prevBridgeDeathEnabled = cachedBridgeDeath.enabled;
                cachedBridgeDeath.enabled = false;
            }

            if (cachedAnim != null)
            {
                cachedAnim.SetBool("isMoving", false);
                cachedAnim.SetBool("isFalling", false);
                cachedAnim.SetBool("isCrouching", false);
            }
        }
        else
        {
            if (cachedCC != null) cachedCC.enabled = true;
            cachedPM.ForceFallingState(false);
            cachedPM.ResetFluidPhysicsState();
            cachedPM.enabled = true;

            if (cachedBridgeDeath != null)
            {
                cachedBridgeDeath.enabled = prevBridgeDeathEnabled;
            }
        }
    }

    private void UpdateFlyMovement()
    {
        float h = 0f;
        float v = 0f;
        float up = 0f;
        bool boost = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) h += 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) h -= 1f;
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) v += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) v -= 1f;
            if (Keyboard.current.spaceKey.isPressed || Keyboard.current.eKey.isPressed) up += 1f;
            if (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.cKey.isPressed || Keyboard.current.qKey.isPressed) up -= 1f;
            boost = Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
        if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.E)) up += 1f;
        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.Q)) up -= 1f;
        boost = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif

        Camera cam = Camera.main;
        Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 camRight = cam != null ? cam.transform.right : Vector3.right;
        camFwd.y = 0f;
        camRight.y = 0f;
        if (camFwd.sqrMagnitude > 0.001f) camFwd.Normalize(); else camFwd = Vector3.forward;
        if (camRight.sqrMagnitude > 0.001f) camRight.Normalize(); else camRight = Vector3.right;

        Vector3 moveDir = camRight * h + camFwd * v + Vector3.up * up;
        if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

        float spd = kecepatanTerbang * (boost ? 2.4f : 1f);
        cachedPM.transform.position += moveDir * (spd * Time.unscaledDeltaTime);

        Vector3 flatMove = camRight * h + camFwd * v;
        if (flatMove.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatMove.normalized, Vector3.up);
            cachedPM.transform.rotation = Quaternion.Slerp(cachedPM.transform.rotation, targetRot, 12f * Time.unscaledDeltaTime);
        }
    }

    private void TeleportKeMap1()
    {
        if (sedangTeleportMap) return;
        StartCoroutine(TeleportMap1Routine());
    }

    private IEnumerator TeleportMap1Routine()
    {
        sedangTeleportMap = true;
        if (modeTerbang) SetModeTerbang(false);
        ZonaCheckpoint.ResetCheckpoint();

        // Jika player/kamera/lampu berasal dari DontDestroyOnLoad (transisi Map 1 -> Map 2),
        // hapus dulu sebelum load Map 1 supaya Map 1 termuat bersih tanpa objek dobel!
        RefreshPlayerRefs();
        if (cachedPM != null && cachedPM.gameObject.scene.name == "DontDestroyOnLoad")
        {
            Destroy(cachedPM.gameObject);
        }
        Camera cam = Camera.main;
        if (cam != null && cam.gameObject.scene.name == "DontDestroyOnLoad")
        {
            Destroy(cam.gameObject);
        }
        PathMoonlightFollow lightFollow = FindFirstObjectByType<PathMoonlightFollow>();
        if (lightFollow != null && lightFollow.gameObject.scene.name == "DontDestroyOnLoad")
        {
            Destroy(lightFollow.gameObject);
        }

        yield return null;

        AsyncOperation op = SceneManager.LoadSceneAsync("Map1_Showcase", LoadSceneMode.Single);
        if (op != null)
        {
            while (!op.isDone) yield return null;
        }
        yield return null;
        sedangTeleportMap = false;
    }

    private void TeleportKeMap2()
    {
        if (sedangTeleportMap) return;

        string activeScene = SceneManager.GetActiveScene().name;
        if (activeScene == "Map2_Showcase")
        {
            // Sudah di Map 2 -> langsung pindahkan Aru ke Map2_SpawnPoint
            RefreshPlayerRefs();
            GameObject sp = GameObject.Find("Map2_SpawnPoint");
            if (cachedPM != null && sp != null)
            {
                TeleportPlayerKePosisi(sp.transform.position, sp.transform.rotation);
            }
            return;
        }

        StartCoroutine(TeleportMap2Routine());
    }

    private IEnumerator TeleportMap2Routine()
    {
        sedangTeleportMap = true;
        if (modeTerbang) SetModeTerbang(false);
        ZonaCheckpoint.ResetCheckpoint();
        RefreshPlayerRefs();

        // Pakai MapTransitionManager resmi (fade cepat 0.2s) supaya Aru, Kamera, dan Lampu terbawa bersih ke Map 2!
        MapTransitionManager mgr = MapTransitionManager.GetOrCreate(null);
        mgr.StartMapTransition(
            targetSceneName: "Map2_Showcase",
            spawnPointObjectName: "Map2_SpawnPoint",
            fallbackSpawnPos: new Vector3(-14.8f, 0.50f, 0f),
            fallbackSpawnEuler: new Vector3(0f, 90f, 0f),
            player: cachedPM != null ? cachedPM.transform : null,
            mainCamera: Camera.main,
            playerMoonlight: FindFirstObjectByType<PathMoonlightFollow>(),
            fadeOutDuration: 0.20f,
            blackHoldDuration: 0.05f,
            fadeInDuration: 0.25f,
            irisMaterialAsset: null
        );

        while (SceneManager.GetActiveScene().name != "Map2_Showcase")
        {
            yield return null;
        }
        yield return new WaitForSecondsRealtime(0.4f);
        sedangTeleportMap = false;
    }

    private void TeleportKePantaiTimurMap2()
    {
        RefreshPlayerRefs();
        if (cachedPM == null) return;

        GameObject cpEast = GameObject.Find("Checkpoint_PantaiTimur");
        Vector3 targetPos = cpEast != null ? cpEast.transform.position : new Vector3(48.5f, 1.0f, 0f);
        if (ZonaCheckpoint.CariTinggiTanahAman(targetPos, out float gy))
        {
            targetPos.y = gy + 0.05f;
        }
        TeleportPlayerKePosisi(targetPos, Quaternion.Euler(0f, 90f, 0f));

        if (cpEast != null)
        {
            ZonaCheckpoint zc = cpEast.GetComponent<ZonaCheckpoint>();
            if (zc != null) zc.AktifkanCheckpointIni();
        }
        ZonaSpawnHunter zona = FindFirstObjectByType<ZonaSpawnHunter>();
        if (zona != null) zona.AktifkanHunterSekarang(cachedPM);
    }

    private void TeleportPlayerKePosisi(Vector3 pos, Quaternion rot)
    {
        if (cachedPM == null) return;
        bool wasFlying = modeTerbang;
        if (wasFlying) SetModeTerbang(false);

        if (cachedCC != null) cachedCC.enabled = false;
        cachedPM.transform.position = pos;
        cachedPM.transform.rotation = rot;
        if (cachedCC != null) cachedCC.enabled = true;

        cachedPM.ForceFallingState(false);
        cachedPM.ResetFluidPhysicsState();

        Camera cam = Camera.main;
        if (cam != null)
        {
            CameraMove cm = cam.GetComponent<CameraMove>();
            if (cm != null) cm.SnapToTargetImmediate();
        }

        if (wasFlying) SetModeTerbang(true);
    }

    private void EnsureStyles()
    {
        if (stylesReady) return;
        stylesReady = true;

        darkBgTex = MakeSolidTex(new Color(0.07f, 0.09f, 0.12f, 0.84f));
        btnBgTex = MakeSolidTex(new Color(0.18f, 0.23f, 0.30f, 0.92f));
        btnActiveTex = MakeSolidTex(new Color(0.14f, 0.56f, 0.32f, 0.95f));

        boxStyle = new GUIStyle(GUI.skin.box);
        boxStyle.normal.background = darkBgTex;
        boxStyle.padding = new RectOffset(10, 10, 8, 10);

        headerStyle = new GUIStyle(GUI.skin.label);
        headerStyle.fontStyle = FontStyle.Bold;
        headerStyle.fontSize = 13;
        headerStyle.normal.textColor = new Color(1f, 0.86f, 0.35f, 1f);

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = 11;
        labelStyle.wordWrap = true;
        labelStyle.normal.textColor = new Color(0.88f, 0.92f, 0.96f, 1f);

        btnStyle = new GUIStyle(GUI.skin.button);
        btnStyle.fontSize = 12;
        btnStyle.fontStyle = FontStyle.Bold;
        btnStyle.normal.background = btnBgTex;
        btnStyle.hover.background = MakeSolidTex(new Color(0.25f, 0.32f, 0.42f, 0.96f));
        btnStyle.normal.textColor = Color.white;
        btnStyle.hover.textColor = Color.white;

        btnActiveStyle = new GUIStyle(btnStyle);
        btnActiveStyle.normal.background = btnActiveTex;
        btnActiveStyle.hover.background = MakeSolidTex(new Color(0.18f, 0.68f, 0.38f, 0.98f));
    }

    private static Texture2D MakeSolidTex(Color col)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, col);
        tex.Apply();
        return tex;
    }

    private void OnGUI()
    {
        string sc = SceneManager.GetActiveScene().name;
        if (sc == "MainMenu" || sc == "IntroCutscene" || LastForest.Map2EndingTrigger.IsEndingActive) return;
        EnsureStyles();

        if (!panelTerbuka)
        {
            if (GUI.Button(new Rect(12, 12, 130, 26), "Dev Panel [F1]", btnStyle))
            {
                panelTerbuka = true;
            }
            return;
        }

        string sceneName = SceneManager.GetActiveScene().name;
        bool isMap2 = sceneName == "Map2_Showcase";
        float panelHeight = isMap2 ? 275f : 240f;

        GUILayout.BeginArea(new Rect(12, 12, 265, panelHeight), boxStyle);

        GUILayout.BeginHorizontal();
        GUILayout.Label("DEV PANEL (Sementara)", headerStyle);
        if (GUILayout.Button("X [F1]", btnStyle, GUILayout.Width(54), GUILayout.Height(20)))
        {
            panelTerbuka = false;
        }
        GUILayout.EndHorizontal();

        string posTxt = cachedPM != null
            ? $"({cachedPM.transform.position.x:F1}, {cachedPM.transform.position.y:F1}, {cachedPM.transform.position.z:F1})"
            : "(Aru belum ditemukan)";
        GUILayout.Label($"Scene: {sceneName}\nPos Aru: {posTxt}", labelStyle);

        GUILayout.Space(6);

        // 1. Mode Terbang
        string flyLabel = modeTerbang ? "Terbang (Fly) [F2]: ON" : "Terbang (Fly) [F2]: OFF";
        if (GUILayout.Button(flyLabel, modeTerbang ? btnActiveStyle : btnStyle, GUILayout.Height(30)))
        {
            SetModeTerbang(!modeTerbang);
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Speed: {kecepatanTerbang:F0}", labelStyle, GUILayout.Width(65));
        kecepatanTerbang = GUILayout.HorizontalSlider(kecepatanTerbang, 4f, 35f);
        GUILayout.EndHorizontal();

        if (modeTerbang)
        {
            GUILayout.Label("WASD: Gerak | Space/E: Naik | Ctrl/C: Turun | Shift: Cepat", labelStyle);
        }

        GUILayout.Space(8);

        // 2. Teleport Map 1 / Map 2
        GUI.enabled = !sedangTeleportMap;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Teleport Map 1", btnStyle, GUILayout.Height(30)))
        {
            TeleportKeMap1();
        }
        if (GUILayout.Button("Teleport Map 2", btnStyle, GUILayout.Height(30)))
        {
            TeleportKeMap2();
        }
        GUILayout.EndHorizontal();

        if (isMap2)
        {
            GUILayout.Space(4);
            if (GUILayout.Button("Map 2 -> Pantai Timur (Hunter)", btnStyle, GUILayout.Height(26)))
            {
                TeleportKePantaiTimurMap2();
            }
        }
        GUI.enabled = true;

        GUILayout.EndArea();
    }

    private static bool WasKeyPressed(KeyCode key)
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (key == KeyCode.F1 && Keyboard.current.f1Key.wasPressedThisFrame) return true;
            if (key == KeyCode.F2 && Keyboard.current.f2Key.wasPressedThisFrame) return true;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(key)) return true;
#endif
        return false;
    }
}
