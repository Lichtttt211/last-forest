using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public class BridgeDeathManager : MonoBehaviour
{
    [Header("Player, Camera & Trigger")]
    public Transform player;
    public Camera mainCamera;
    public CameraMove cameraMove;
    public Volume postProcessVolume;
    public BoxCollider bridgeDeathZone;
    [Tooltip("Jika aktif, jatuh ke jurang mana pun di bawah ketinggian ini juga memicu mati (di bawah batas bawah POV kamera)")]
    public bool alsoDieBelowGlobalY = true;
    public float globalFallDeathY = -3.2f;

    [Header("Fase 1: Gelapkan Brightness Dulu -> Sorotan Bertahap Ke Karakter (Little Nightmares 2)")]
    public Image blackFadeImage;
    public Material irisMaterial;
    [Tooltip("Total durasi dari mulai meredup sampai layar 100% hitam pekat")]
    public float deathDarkenDuration = 1.45f;
    [Tooltip("Penurunan exposure/brightness awal agar seluruh layar meredup dulu sebelum lingkaran menyempit")]
    public float deathMinExposure = -3.8f;
    public float deathDesaturation = -35f;
    [Tooltip("Titik mulai (0..1) sorotan mulai menyempit perlahan menuju karakter setelah brightness turun")]
    [Range(0f, 0.5f)]
    public float spotlightStartNormalized = 0.15f;
    public float irisStartRadius = 1.85f;
    [Tooltip("Radius akhir sorotan (tidak menyusut sampai titik kecil; cukup menyempit lembut lalu langsung gelap total)")]
    public float irisEndRadius = 0.42f;
    public float irisStartSoftness = 0.78f;
    public float irisEndSoftness = 0.50f;
    public float playerSpotlightYOffset = 0.95f;
    [Tooltip("Kecepatan jatuh natural saat layar mulai meredup dan sorotan menyempit")]
    public float initialFallSpeed = 4.5f;
    public float fallGravity = 20f;

    [Header("Zoom Kamera Saat Terperangkap Kurungan (Sinkron Spotlight)")]
    [Tooltip("Pengurangan FOV halus saat kamera nge-zoom tipis & lambat ke arah kurungan bersamaan spotlight menyempit")]
    public float trapDeathZoomFovDelta = 3.5f;
    [Tooltip("Jarak kamera maju sangat halus mendekati kurungan (meter)")]
    public float trapDeathZoomPushDistance = 0.65f;

    [Header("Fase 2: UI Tulisan DEAD Putih (Opsional, default mati ala Little Nightmares)")]
    public bool showDeadTitle = false;
    public Image deadGraphicImage;
    public Image deadGlowImage;
    public Image deadEchoImage;
    public float delayBeforeDeadTitle = 0.25f;
    public float deadEntranceDuration = 1.15f;
    public float deadStartScale = 1.42f;
    public float deadTargetScale = 1.0f;
    public float deadHoldDuration = 2.3f;
    public float deadHoldDriftScale = 1.05f;
    public float deadFadeOutDuration = 0.6f;

    [Header("Fase 3: Respawn (Menggunakan Kotak ZonaCheckpoint di Scene)")]
    public bool autoRespawn = true;
    public float respawnRevealDuration = 1.15f;
    public float blackHoldBeforeRespawn = 0.35f;
    [Tooltip("Fallback opsional hanya jika tidak ada satu pun ZonaCheckpoint di scene")]
    public Transform defaultSpawnPoint;

    private static readonly int PropCenter = Shader.PropertyToID("_Center");
    private static readonly int PropRadius = Shader.PropertyToID("_Radius");
    private static readonly int PropSoftness = Shader.PropertyToID("_Softness");
    private static readonly int PropAspect = Shader.PropertyToID("_Aspect");
    private static readonly int PropDarkness = Shader.PropertyToID("_Darkness");

    private PlayerMovement playerMovement;
    private CharacterController playerController;
    private Animator playerAnimator;
    private ColorAdjustments colorAdjustments;
    private Material runtimeIrisMat;

    private float savedExposure = 0f;
    private float savedSaturation = 0f;

    private bool isDead;
    private float stuckInChasmTimer;
    private Vector3 initialPlayerPos;
    private Quaternion initialPlayerRot = Quaternion.Euler(0f, 90f, 0f);
    private bool hasInitialPlayerPose;
    private System.Action onBeforeTrapRespawn;

    void Start()
    {
        if (bridgeDeathZone == null) bridgeDeathZone = GetComponent<BoxCollider>();
        if (mainCamera == null) mainCamera = Camera.main;
        if (cameraMove == null && mainCamera != null) cameraMove = mainCamera.GetComponent<CameraMove>();

        if (player != null)
        {
            playerMovement = player.GetComponent<PlayerMovement>();
            playerController = player.GetComponent<CharacterController>();
            playerAnimator = player.GetComponent<Animator>();
            initialPlayerPos = player.position;
            initialPlayerRot = player.rotation;
            hasInitialPlayerPose = true;
        }

        CachePostProcess();
        SetupIrisMaterial();
        ResetDeathUI();
    }

    void OnDestroy()
    {
        if (runtimeIrisMat != null)
        {
            Destroy(runtimeIrisMat);
        }
    }

    private void CachePostProcess()
    {
        if (postProcessVolume == null)
        {
            postProcessVolume = (cameraMove != null && cameraMove.postProcessVolume != null)
                ? cameraMove.postProcessVolume
                : FindAnyObjectByType<Volume>();
        }

        if (postProcessVolume != null && postProcessVolume.profile != null)
        {
            if (postProcessVolume.profile.TryGet(out colorAdjustments))
            {
                savedExposure = colorAdjustments.postExposure.value;
                savedSaturation = colorAdjustments.saturation.value;
            }
        }
    }

    private void SetupIrisMaterial()
    {
        if (blackFadeImage == null) return;

        if (irisMaterial != null)
        {
            runtimeIrisMat = new Material(irisMaterial);
            blackFadeImage.material = runtimeIrisMat;
            blackFadeImage.color = Color.black;
        }
        else
        {
            Shader s = Shader.Find("Custom/DeathIrisSpotlight");
            if (s != null)
            {
                runtimeIrisMat = new Material(s);
                blackFadeImage.material = runtimeIrisMat;
                blackFadeImage.color = Color.black;
            }
        }
    }

    private void SetIris(Vector2 centerUV, float radius, float softness, float baseDarkness)
    {
        if (runtimeIrisMat != null)
        {
            float aspect = (Screen.height > 0) ? ((float)Screen.width / Screen.height) : 1.777f;
            runtimeIrisMat.SetVector(PropCenter, new Vector4(centerUV.x, centerUV.y, 0f, 0f));
            runtimeIrisMat.SetFloat(PropRadius, radius);
            runtimeIrisMat.SetFloat(PropSoftness, softness);
            runtimeIrisMat.SetFloat(PropAspect, aspect);
            runtimeIrisMat.SetFloat(PropDarkness, baseDarkness);
        }
        else if (blackFadeImage != null)
        {
            SetImageAlpha(blackFadeImage, baseDarkness);
        }
    }

    private void SetBrightnessProgress(float darkAmount01)
    {
        if (colorAdjustments == null) return;
        float clamped = Mathf.Clamp01(darkAmount01);
        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.postExposure.value = Mathf.Lerp(savedExposure, deathMinExposure, clamped);
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.saturation.value = Mathf.Lerp(savedSaturation, deathDesaturation, clamped);
    }

    private Vector2 GetPlayerViewportCenter()
    {
        if (mainCamera == null || player == null) return new Vector2(0.5f, 0.5f);
        Vector3 vp = mainCamera.WorldToViewportPoint(player.position + Vector3.up * playerSpotlightYOffset);
        if (vp.z < 0f) return new Vector2(0.5f, 0.12f);
        return new Vector2(Mathf.Clamp(vp.x, 0.04f, 0.96f), Mathf.Clamp(vp.y, 0.04f, 0.96f));
    }

    private void ResetDeathUI()
    {
        if (blackFadeImage != null) blackFadeImage.gameObject.SetActive(true);
        SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
        SetBrightnessProgress(0f);

        SetImageAlpha(deadGraphicImage, 0f);
        SetImageAlpha(deadGlowImage, 0f);
        SetImageAlpha(deadEchoImage, 0f);

        if (deadGraphicImage != null)
        {
            deadGraphicImage.gameObject.SetActive(true);
            deadGraphicImage.rectTransform.localScale = Vector3.one * deadStartScale;
        }
        if (deadGlowImage != null)
        {
            deadGlowImage.gameObject.SetActive(true);
            deadGlowImage.rectTransform.localScale = Vector3.one * (deadStartScale * 1.08f);
        }
        if (deadEchoImage != null)
        {
            deadEchoImage.gameObject.SetActive(true);
            deadEchoImage.rectTransform.localScale = Vector3.one * deadTargetScale;
        }
    }

    void Update()
    {
        if (player == null || isDead) return;
        if (playerMovement != null && playerMovement.IsClimbing) return;

        bool fellInBridge = bridgeDeathZone != null && bridgeDeathZone.bounds.Contains(player.position);
        bool fellBelowWorld = alsoDieBelowGlobalY && player.position.y < globalFallDeathY;

        // Safeguard: jika terjatuh ke tebing batu di dalam jurang dan tersangkut (tidak bisa turun lagi) di bawah jembatan
        bool stuckLowInChasm = player.position.x > 16.5f && player.position.x < 29.0f
            && player.position.y < 3.5f
            && playerController != null && playerController.isGrounded;
        if (stuckLowInChasm) stuckInChasmTimer += Time.deltaTime;
        else stuckInChasmTimer = 0f;

        if (fellInBridge || fellBelowWorld || stuckInChasmTimer >= 0.45f)
        {
            stuckInChasmTimer = 0f;
            TriggerDeath();
        }
    }

    public void TriggerDeath()
    {
        if (isDead) return;
        isDead = true;
        onBeforeTrapRespawn = null;
        StartCoroutine(DeathSequenceRoutine(true));
    }

    /// <summary>
    /// Memicu efek Game Over ala Little Nightmares 2 saat Aru terperangkap di dalam kurungan / jebakan.
    /// Titik respawn otomatis mengikuti kotak ZonaCheckpoint aktif.
    /// </summary>
    public void TriggerTrapDeath(System.Action beforeRespawnCallback = null)
    {
        if (isDead) return;
        isDead = true;
        onBeforeTrapRespawn = beforeRespawnCallback;
        StartCoroutine(DeathSequenceRoutine(false));
    }

    private IEnumerator DeathSequenceRoutine(bool isFallDeath)
    {
        CachePostProcess();

        // Simpan momentum gerak alami terakhir (khusus jatuh jurang)
        Vector3 inheritedVelocity = playerMovement != null
            ? playerMovement.CurrentWorldVelocity
            : Vector3.down * initialFallSpeed;
        inheritedVelocity.y = Mathf.Min(inheritedVelocity.y, -initialFallSpeed);

        // Kunci kontrol gerak & kamera
        if (playerMovement != null)
        {
            if (isFallDeath)
                playerMovement.ForceFallingState(true);
            else
                playerMovement.SetTrappedSitting(true);
            playerMovement.enabled = false;
        }
        if (cameraMove != null) cameraMove.isPlayerDead = true;
        if (playerAnimator != null)
        {
            playerAnimator.SetBool("isMoving", false);
            playerAnimator.SetBool("isFalling", isFallDeath);
            if (isFallDeath)
                playerAnimator.CrossFade("Falling", 0.10f);
            else
                playerAnimator.CrossFade("Idle_3", 0.12f);
        }

        // Rekam posisi & FOV awal kamera untuk zoom halus ke arah kurungan (sinkron spotlight menyempit!)
        Vector3 camStartPos = mainCamera != null ? mainCamera.transform.position : Vector3.zero;
        Quaternion camStartRot = mainCamera != null ? mainCamera.transform.rotation : Quaternion.identity;
        float camStartFov = mainCamera != null ? mainCamera.fieldOfView : 44f;
        Vector3 cageFocusPoint = player != null ? (player.position + Vector3.up * 0.72f) : Vector3.zero;
        Vector3 camDirToCage = (cageFocusPoint - camStartPos).normalized;
        Vector3 camZoomTargetPos = camStartPos + camDirToCage * trapDeathZoomPushDistance + Vector3.down * 0.35f;
        Quaternion camZoomTargetRot = mainCamera != null
            ? Quaternion.LookRotation((cageFocusPoint - camZoomTargetPos).normalized, Vector3.up)
            : Quaternion.identity;
        float camZoomTargetFov = Mathf.Max(22f, camStartFov - trapDeathZoomFovDelta);

        // ================= FASE 1: BRIGHTNESS MEREDUP DULU -> LINGKARAN BERTAHAP KE KARAKTER =================
        Vector3 currentVel = inheritedVelocity;
        Vector2 spotlightCenter = GetPlayerViewportCenter();
        float elapsed = 0f;

        while (elapsed < deathDarkenDuration)
        {
            float dt = Time.deltaTime;
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, deathDarkenDuration));

            // Hanya gerakkan jatuh jika kematian karena jatuh ke jurang (kalau terperangkap kandang, Aru tetap duduk di dalam kurungan!)
            if (isFallDeath)
            {
                currentVel.y -= fallGravity * dt;
                Vector3 fallStep = currentVel * dt;
                if (playerController != null && playerController.enabled)
                {
                    playerController.Move(fallStep);
                }
                else if (player != null)
                {
                    player.position += fallStep;
                }
            }

            // A) BRIGHTNESS / EXPOSURE turun DULUAN dengan halus
            float brightnessT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f));
            SetBrightnessProgress(brightnessT);

            // Base darkness meredup halus lalu langsung menggelapkan seluruh layar di paruh akhir
            float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(t / 0.48f));
            float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, t));
            float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

            // B) Lingkaran sorotan menyempit SEDIKIT & lembut menuju karakter (khusus kurungan mulai langsung dari t=0 tanpa jeda!)
            float spotStart = isFallDeath ? spotlightStartNormalized : 0.0f;
            float spotT = Mathf.InverseLerp(spotStart, 0.92f, t);
            float radiusCurve = Mathf.SmoothStep(0f, 1f, spotT);
            float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
            float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

            // C) Jika mati terperangkap kurungan: kamera nge-zoom sedikit & lambat ke arah kurungan BERBARENGAN dengan spotlight menyempit
            if (!isFallDeath && mainCamera != null)
            {
                float gentleZoomT = Mathf.Pow(radiusCurve, 1.35f);
                mainCamera.fieldOfView = Mathf.Lerp(camStartFov, camZoomTargetFov, gentleZoomT);
                mainCamera.transform.position = Vector3.Lerp(camStartPos, camZoomTargetPos, gentleZoomT);
                mainCamera.transform.rotation = Quaternion.Slerp(camStartRot, camZoomTargetRot, gentleZoomT * 0.35f);
            }

            // Lacak posisi karakter secara halus (setelah update kamera agar spotlight tepat mengunci Aru yang sedang duduk)
            Vector2 targetCenter = GetPlayerViewportCenter();
            spotlightCenter = Vector2.Lerp(spotlightCenter, targetCenter, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));

            SetIris(spotlightCenter, radius, softness, baseDark);
            yield return null;
        }

        // Pastikan 100% hitam pekat
        SetBrightnessProgress(1f);
        SetIris(spotlightCenter, irisEndRadius, irisEndSoftness, 1f);

        // ================= FASE 2: TULISAN DEAD PUTIH EPIC =================
        if (showDeadTitle)
        {
            if (delayBeforeDeadTitle > 0f)
            {
                yield return new WaitForSecondsRealtime(delayBeforeDeadTitle);
            }

            float entranceElapsed = 0f;
            while (entranceElapsed < deadEntranceDuration)
            {
                entranceElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(entranceElapsed / Mathf.Max(0.1f, deadEntranceDuration));

                float easeOut = 1f - Mathf.Pow(1f - t, 3f);
                float alphaCurve = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.35f));

                if (deadGraphicImage != null)
                {
                    SetImageAlpha(deadGraphicImage, alphaCurve);
                    deadGraphicImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(deadStartScale, deadTargetScale, easeOut);
                }

                if (deadGlowImage != null)
                {
                    float glowPeak = Mathf.Sin(t * Mathf.PI);
                    float glowAlpha = Mathf.Lerp(0.14f * alphaCurve, 0.48f, glowPeak);
                    SetImageAlpha(deadGlowImage, glowAlpha);
                    deadGlowImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(deadStartScale * 1.12f, deadTargetScale * 1.03f, easeOut);
                }

                if (deadEchoImage != null)
                {
                    float echoT = Mathf.Clamp01((t - 0.35f) / 0.65f);
                    float echoEase = 1f - Mathf.Pow(1f - echoT, 2f);
                    float echoAlpha = (echoT > 0f) ? (Mathf.Sin(echoT * Mathf.PI) * 0.38f) : 0f;
                    SetImageAlpha(deadEchoImage, echoAlpha);
                    deadEchoImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(deadTargetScale, deadTargetScale * 1.24f, echoEase);
                }

                yield return null;
            }

            SetImageAlpha(deadGraphicImage, 1f);
            if (deadGraphicImage != null) deadGraphicImage.rectTransform.localScale = Vector3.one * deadTargetScale;
            SetImageAlpha(deadGlowImage, 0.14f);
            SetImageAlpha(deadEchoImage, 0f);

            float holdElapsed = 0f;
            while (holdElapsed < deadHoldDuration)
            {
                holdElapsed += Time.unscaledDeltaTime;
                float ht = Mathf.Clamp01(holdElapsed / Mathf.Max(0.1f, deadHoldDuration));

                if (deadGraphicImage != null)
                {
                    deadGraphicImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(deadTargetScale, deadHoldDriftScale, ht);
                }
                if (deadGlowImage != null)
                {
                    float breathe = 0.12f + 0.05f * Mathf.Sin(holdElapsed * 2.4f);
                    SetImageAlpha(deadGlowImage, breathe);
                    deadGlowImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(deadTargetScale * 1.03f, deadHoldDriftScale * 1.04f, ht);
                }

                if (holdElapsed > 0.65f && Keyboard.current != null &&
                    (Keyboard.current.spaceKey.wasPressedThisFrame ||
                     Keyboard.current.rKey.wasPressedThisFrame ||
                     Keyboard.current.enterKey.wasPressedThisFrame))
                {
                    break;
                }

                yield return null;
            }

            if (!autoRespawn) yield break;

            float outStartScale = (deadGraphicImage != null) ? deadGraphicImage.rectTransform.localScale.x : deadHoldDriftScale;
            float outStartGlowA = (deadGlowImage != null) ? deadGlowImage.color.a : 0.14f;
            float outElapsed = 0f;
            while (outElapsed < deadFadeOutDuration)
            {
                outElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(outElapsed / Mathf.Max(0.05f, deadFadeOutDuration));
                SetImageAlpha(deadGraphicImage, 1f - t);
                SetImageAlpha(deadGlowImage, outStartGlowA * (1f - t));
                if (deadGraphicImage != null)
                {
                    deadGraphicImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(outStartScale, outStartScale + 0.06f, t * t);
                }
                yield return null;
            }

            SetImageAlpha(deadGraphicImage, 0f);
            SetImageAlpha(deadGlowImage, 0f);
            SetImageAlpha(deadEchoImage, 0f);
        }
        else
        {
            if (!autoRespawn) yield break;
            if (blackHoldBeforeRespawn > 0f)
            {
                yield return new WaitForSecondsRealtime(blackHoldBeforeRespawn);
            }
        }

        // ================= FASE 3: RESPAWN — KEBALIKAN PERSIS (SOROTAN MEKAR -> BRIGHTNESS PULIH) =================
        onBeforeTrapRespawn?.Invoke();
        onBeforeTrapRespawn = null;
        RespawnPlayerAndRestoreCamera();
        yield return new WaitForSecondsRealtime(0.12f);

        float openElapsed = 0f;
        while (openElapsed < respawnRevealDuration)
        {
            openElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(openElapsed / Mathf.Max(0.1f, respawnRevealDuration));
            float r = 1f - t;

            Vector2 center = GetPlayerViewportCenter();

            float spotR = Mathf.InverseLerp(spotlightStartNormalized, 0.92f, r);
            float radiusCurve = Mathf.SmoothStep(0f, 1f, spotR);
            float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
            float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

            float brightnessDark = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r / 0.75f));
            SetBrightnessProgress(brightnessDark);

            float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(r / 0.48f));
            float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, r));
            float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

            SetIris(center, radius, softness, baseDark);
            yield return null;
        }

        SetBrightnessProgress(0f);
        SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
        isDead = false;
    }

    private void RespawnPlayerAndRestoreCamera()
    {
        if (player == null) return;

        Vector3 spawnPos;
        Quaternion spawnRot;

        if (ZonaCheckpoint.TryResolveRespawn(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, out Vector3 cpPos, out Quaternion cpRot))
        {
            spawnPos = cpPos;
            spawnRot = cpRot;
        }
        else if (defaultSpawnPoint != null)
        {
            spawnPos = defaultSpawnPoint.position;
            spawnRot = defaultSpawnPoint.rotation;
        }
        else if (hasInitialPlayerPose)
        {
            spawnPos = initialPlayerPos;
            spawnRot = initialPlayerRot;
        }
        else
        {
            spawnPos = player.position;
            spawnRot = player.rotation;
        }

        if (playerController != null) playerController.enabled = false;
        player.position = spawnPos;
        player.rotation = spawnRot;
        if (playerController != null) playerController.enabled = true;

        if (playerAnimator != null)
        {
            playerAnimator.SetBool("isFalling", false);
            playerAnimator.SetBool("isMoving", false);
            playerAnimator.CrossFade("Idle_3", 0.05f);
        }

        if (playerMovement != null)
        {
            playerMovement.ForceFallingState(false);
            playerMovement.enabled = true;
        }

        if (cameraMove != null)
        {
            cameraMove.SnapToTargetImmediate();
        }
    }

    private static void SetImageAlpha(Image img, float alpha)
    {
        if (img == null) return;
        Color c = img.color;
        c.a = alpha;
        img.color = c;
    }

    void OnDrawGizmosSelected()
    {
        BoxCollider box = bridgeDeathZone != null ? bridgeDeathZone : GetComponent<BoxCollider>();
        if (box == null) return;

        Gizmos.color = new Color(1f, 0.15f, 0.15f, 0.35f);
        Gizmos.DrawCube(box.bounds.center, box.bounds.size);
        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
    }
}
