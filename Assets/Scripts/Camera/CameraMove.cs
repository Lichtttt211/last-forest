using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Based on https://github.com/redmeet288/unity_lit_night (Assets/CameraMove.cs)
// Enhanced for Little Nightmares cinematic framing, auto-focus Depth of Field,
// black Vignette, House Interior-to-Exterior transition, and Bridge Center framing zone.
public class CameraMove : MonoBehaviour
{
    [Header("Target & Base Framing (unity_lit_night)")]
    public Transform target;
    public float yPos;
    public float zPos;

    [Tooltip("Tinggi kamera relatif terhadap karakter")]
    public float p_yPos = 4.2f;
    [Tooltip("Jarak kedalaman kamera (-Z) dari karakter. Makin kecil makin dekat/zoom.")]
    public float p_zPos = 10.5f;

    [Header("Map Path Adaptation")]
    public bool followYZ = true;
    public float lookAtHeightOffset = 2.55f;

    [Header("Smoothing")]
    public float smoothTime = 0.28f;
    public float maxSpeed = 16f;

    [Header("Little Nightmares Cinematic Feel")]
    public float followFOV = 44f;
    public float fovSmoothTime = 0.55f;
    [Tooltip("Geseran halus ke arah karakter berjalan agar jalur di depan terlihat")]
    public float lookAheadDistance = 1.25f;
    public float lookAheadSmoothTime = 0.65f;
    [Tooltip("Goyangan halus handheld seperti kamera sinematik Little Nightmares")]
    public float handheldSwayAmount = 0.04f;
    public float handheldSwaySpeed = 0.42f;
    [Tooltip("Sedikit miring yaw halus ke arah target (derajat) sambil tetap bergaya side-scroller")]
    public float maxCinematicYaw = 2.5f;
    public float rotationSmoothSpeed = 6f;

    [Header("House Interior Cinematic Zone")]
    public bool enableHouseZone = true;
    public Vector3 houseBoundsCenter = new Vector3(-68.1f, 10.2f, 0f);
    public Vector3 houseBoundsSize = new Vector3(7.4f, 4.4f, 6.2f);
    [Tooltip("Batas X pintu keluar: lewat kanan nilai ini kamera langsung bergerak keluar rumah")]
    public float houseExitDoorX = -64.35f;
    public float houseReenterBuffer = 0.35f;
    public Vector3 houseCameraPos = new Vector3(-68.2f, 10.35f, -2.65f);
    public Vector3 houseLookTarget = new Vector3(-66.8f, 9.35f, 0.30f);
    [Range(0f, 0.6f)]
    public float housePlayerTrackWeight = 0.25f;
    public float houseFOV = 56f;
    public float houseSmoothTime = 0.72f;
    public float houseFocalLength = 42f;
    public float houseAperture = 4.5f;

    [Header("Bridge Center Cinematic Zone")]
    public bool enableBridgeZone = true;
    [Tooltip("Batas X kiri saat karakter mulai mendekati jembatan")]
    public float bridgeTriggerMinX = 11.0f;
    [Tooltip("Batas X kanan setelah karakter loncat & mencapai sisi seberang jembatan")]
    public float bridgeTriggerMaxX = 30.5f;
    [Tooltip("Buffer mundur ke kiri agar kamera tidak kedip di perbatasan trigger")]
    public float bridgeWestExitBuffer = 1.2f;
    [Tooltip("Tunggu karakter benar-benar mendarat di sisi kanan sebelum kembali following")]
    public bool requireGroundedToExitEast = true;
    public Vector3 bridgeCameraPos = new Vector3(21.5f, 11.0f, -16.5f);
    public Vector3 bridgeLookTarget = new Vector3(21.5f, 8.1f, -1.77f);
    [Range(0f, 0.5f)]
    public float bridgePlayerTrackWeight = 0.18f;
    public float bridgeFOV = 54f;
    public float bridgeSmoothTime = 0.65f;

    [Header("Map 2 River Wide Follow Zone (Meluas Halus Tanpa Berhenti)")]
    public bool enableRiverWideZone = false;
    [Tooltip("Mulai meluas halus saat Aru mendekati sungai dari tepi barat")]
    public float riverApproachStartX = -20.0f;
    [Tooltip("Mencapai bukaan penuh saat Aru tepat di tepian barat sungai")]
    public float riverFullWideStartX = -10.0f;
    [Tooltip("Mulai kembali normal saat Aru tiba di tepian timur sungai")]
    public float riverFullWideEndX = 46.0f;
    [Tooltip("Kembali ke framing hutan normal setelah masuk jalan timur")]
    public float riverExitEndX = 56.0f;
    [Tooltip("Tambahan mundur kamera (-Z) saat menyeberangi sungai (meter)")]
    public float riverExtraPullBackZ = 3.8f;
    [Tooltip("Tambahan tinggi kamera (+Y) agar pijakan kayu & air terlihat jelas")]
    public float riverExtraHeightY = 1.15f;
    [Tooltip("FOV lebih luas halus di area sungai (normal 44 -> 50)")]
    public float riverFOV = 50f;
    [Tooltip("Tinggi titik pandang di sungai (sedikit lebih rendah dari 2.55 agar air & kayu terbingkai bagus)")]
    public float riverLookAtHeightOffset = 1.65f;
    [Tooltip("Tambahan look-ahead ke depan saat melompat antar rakit")]
    public float riverExtraLookAhead = 0.85f;
    [Tooltip("Kehalusan transisi meluas/menyempit (mirip bridgeSmoothTime)")]
    public float riverBlendSmoothTime = 0.72f;
    public float riverFocalLength = 75f;
    public float riverAperture = 3.0f;

    [Header("Map End Camera Stop (Clamp Max X)")]
    [Tooltip("Hentikan kamera di batas X tertentu agar bagian ujung/patahan map tidak terlihat")]
    public bool enableMaxCameraX = false;
    public float maxCameraX = 63.75f;

    [Header("Post-Processing (Dynamic Depth of Field)")]
    public Volume postProcessVolume;
    public bool autoFocusDepthOfField = true;
    public float dofFocusSmoothSpeed = 8f;
    public float followFocalLength = 125f;
    public float followAperture = 2.0f;
    public float bridgeFocalLength = 65f;
    public float bridgeAperture = 3.2f;

    [HideInInspector]
    public bool isPlayerDead = false;

    public bool IsInHouseMode => inHouseMode;

    private Camera cam;
    private UniversalAdditionalCameraData camData;
    private CharacterController targetController;
    private DepthOfField dof;

    private Vector3 velocity = Vector3.zero;
    private float fovVelocity = 0f;
    private float currentLookAheadX = 0f;
    private float lookAheadVel = 0f;
    private float lastTargetX;
    private bool hasLastTargetX;
    private bool inHouseMode;
    private bool inBridgeMode;
    private float currentRiverBlend;
    private float riverBlendVel;

    // Smooth Cinematic Close-Up Override (gaya kamera jembatan/sungai Little Nightmares, tanpa potong/snap!)
    private bool cinematicCloseUpActive;
    private float cinematicCloseUpBlend;
    private float cinematicCloseUpBlendVel;
    private float cinematicCloseUpSmoothTime = 0.85f;
    private float cinematicPullInZ = 3.2f;
    private float cinematicHeightDeltaY = -0.85f;
    private float cinematicLateralOffsetX = 0f;
    private float cinematicTargetFOV = 41f;
    private Transform cinematicSubtleGlanceTarget;
    private float cinematicSubtleGlanceWeight = 0.14f;
    private float cinematicMaxYaw = 9f;

    // Smooth Wide-POV Pull-Back Override (menjauhkan kamera halus untuk POV lebih luas, misal zona Hunter di pathway)
    private bool widePovActive;
    private float widePovBlend;
    private float widePovBlendVel;
    private float widePovSmoothTime = 1.05f;
    private float widePovExtraPullBackZ = 5.5f;
    private float widePovExtraHeightY = 1.65f;
    private float widePovTargetFOV = 54f;
    private float widePovLookAtHeightOffset = 2.0f;
    private float widePovExtraLookAhead = 1.1f;

    // Kunci posisi kamera sementara di anchor tertentu (pemain tetap bebas bergerak!)
    private bool cameraHoldActive;
    private Vector3 cameraHoldAnchor;

    public void SetTemporaryCameraHold(bool active, Vector3 anchorTargetPos = default)
    {
        cameraHoldActive = active;
        if (active)
        {
            cameraHoldAnchor = anchorTargetPos;
        }
    }

    public void SetWidePovZone(
        bool active,
        float extraPullBackZ = 5.5f,
        float extraHeightY = 1.65f,
        float targetFov = 54f,
        float blendSmoothTime = 1.05f,
        float lookAtHeightOverride = 2.0f,
        float extraLookAhead = 1.1f)
    {
        widePovActive = active;
        widePovSmoothTime = Mathf.Max(0.2f, blendSmoothTime);
        if (active)
        {
            widePovExtraPullBackZ = Mathf.Max(0f, extraPullBackZ);
            widePovExtraHeightY = extraHeightY;
            widePovTargetFOV = Mathf.Clamp(targetFov, 35f, 75f);
            widePovLookAtHeightOffset = lookAtHeightOverride;
            widePovExtraLookAhead = extraLookAhead;
        }
    }

    public void SetCinematicCloseUp(
        bool active,
        float pullInZ = 3.2f,
        float heightDeltaY = -0.85f,
        float lateralOffsetX = 0f,
        float targetFov = 41f,
        float blendSmoothTime = 0.85f,
        Transform subtleGlanceTarget = null,
        float subtleGlanceWeight = 0.14f,
        float maxYawDegrees = 9f)
    {
        cinematicCloseUpActive = active;
        if (active)
        {
            cinematicPullInZ = pullInZ;
            cinematicHeightDeltaY = heightDeltaY;
            cinematicLateralOffsetX = lateralOffsetX;
            cinematicTargetFOV = targetFov;
            cinematicCloseUpSmoothTime = Mathf.Max(0.2f, blendSmoothTime);
            cinematicSubtleGlanceTarget = subtleGlanceTarget;
            cinematicSubtleGlanceWeight = Mathf.Clamp01(subtleGlanceWeight);
            cinematicMaxYaw = Mathf.Clamp(maxYawDegrees, 0f, 18f);
        }
        else
        {
            cinematicCloseUpSmoothTime = Mathf.Max(0.2f, blendSmoothTime);
        }
    }
    private float currentFocusDist;

    void Awake()
    {
        cam = GetComponent<Camera>();
        camData = GetComponent<UniversalAdditionalCameraData>();
    }

    void Start()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (camData == null) camData = GetComponent<UniversalAdditionalCameraData>();
        if (camData != null) camData.renderPostProcessing = true;

        if (SceneManager.GetActiveScene().name == "Map2_Showcase")
        {
            enableRiverWideZone = true;
        }

        CachePostProcessOverrides();

        if (target == null) return;

        targetController = target.GetComponent<CharacterController>();
        SnapToTargetImmediate();

        LayerMask volMask = (camData != null) ? camData.volumeLayerMask : (LayerMask)1;
        VolumeManager.instance.Update(transform, volMask);
    }

    public void SnapToTargetImmediate()
    {
        if (target == null) return;

        isPlayerDead = false;
        cameraHoldActive = false;
        velocity = Vector3.zero;
        fovVelocity = 0f;
        currentLookAheadX = 0f;
        lookAheadVel = 0f;
        lastTargetX = target.position.x;
        hasLastTargetX = true;

        inHouseMode = enableHouseZone && IsInsideHouseBounds(target.position, 0f);
        inBridgeMode = !inHouseMode && enableBridgeZone &&
                       target.position.x >= bridgeTriggerMinX &&
                       target.position.x <= bridgeTriggerMaxX;

        currentRiverBlend = (!inHouseMode && !inBridgeMode) ? ComputeTargetRiverBlend(target.position.x) : 0f;
        riverBlendVel = 0f;

        float effYOffset = p_yPos + riverExtraHeightY * currentRiverBlend;
        float effZOffset = p_zPos + riverExtraPullBackZ * currentRiverBlend;
        yPos = target.position.y + effYOffset;
        zPos = target.position.z - effZOffset;

        Vector3 targetPos;
        float startFov;
        if (inHouseMode)
        {
            targetPos = houseCameraPos;
            startFov = houseFOV;
        }
        else if (inBridgeMode)
        {
            targetPos = bridgeCameraPos;
            startFov = bridgeFOV;
        }
        else
        {
            float clampedX = enableMaxCameraX ? Mathf.Min(target.position.x, maxCameraX) : target.position.x;
            targetPos = new Vector3(clampedX, yPos, zPos);
            startFov = Mathf.Lerp(followFOV, riverFOV, currentRiverBlend);
        }

        transform.position = targetPos;
        if (cam != null) cam.fieldOfView = startFov;

        float activeLookAtH = Mathf.Lerp(lookAtHeightOffset, riverLookAtHeightOffset, currentRiverBlend);
        Vector3 playerFocusPoint = target.position + Vector3.up * activeLookAtH;
        Vector3 playerTorsoPoint = target.position + Vector3.up * 1.0f;
        Vector3 lookPoint;
        if (inHouseMode)
            lookPoint = Vector3.Lerp(houseLookTarget, playerTorsoPoint, housePlayerTrackWeight);
        else if (inBridgeMode)
            lookPoint = Vector3.Lerp(bridgeLookTarget, playerFocusPoint, bridgePlayerTrackWeight);
        else
            lookPoint = playerFocusPoint;

        Vector3 toTarget = lookPoint - transform.position;
        if (toTarget.sqrMagnitude > 0.001f)
        {
            Quaternion rawLook = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            if (inHouseMode)
            {
                transform.rotation = rawLook;
            }
            else
            {
                Vector3 euler = rawLook.eulerAngles;
                float deltaYaw = Mathf.DeltaAngle(0f, euler.y);
                float yawLimit = inBridgeMode ? 4.5f : maxCinematicYaw;
                transform.rotation = Quaternion.Euler(euler.x, Mathf.Clamp(deltaYaw, -yawLimit, yawLimit), 0f);
            }
        }

        currentFocusDist = Vector3.Distance(transform.position, playerTorsoPoint);
        if (dof != null)
        {
            dof.focusDistance.value = Mathf.Max(0.5f, currentFocusDist);
            float followFl = Mathf.Lerp(followFocalLength, riverFocalLength, currentRiverBlend);
            float followAp = Mathf.Lerp(followAperture, riverAperture, currentRiverBlend);
            dof.focalLength.value = inHouseMode ? houseFocalLength : (inBridgeMode ? bridgeFocalLength : followFl);
            dof.aperture.value = inHouseMode ? houseAperture : (inBridgeMode ? bridgeAperture : followAp);
        }
    }

    public void ConfigureForNewMap(bool houseZoneEnabled, bool bridgeZoneEnabled, bool maxXEnabled, float newMaxX = 0f, bool riverWideZoneEnabled = false)
    {
        enableHouseZone = houseZoneEnabled;
        enableBridgeZone = bridgeZoneEnabled;
        enableMaxCameraX = maxXEnabled;
        if (maxXEnabled) maxCameraX = newMaxX;
        enableRiverWideZone = riverWideZoneEnabled || (SceneManager.GetActiveScene().name == "Map2_Showcase");

        inHouseMode = false;
        inBridgeMode = false;
        currentRiverBlend = 0f;
        riverBlendVel = 0f;
        cinematicCloseUpActive = false;
        cinematicCloseUpBlend = 0f;
        cinematicCloseUpBlendVel = 0f;
        cinematicSubtleGlanceTarget = null;
        widePovActive = false;
        widePovBlend = 0f;
        widePovBlendVel = 0f;
        cameraHoldActive = false;
        isPlayerDead = false;

        postProcessVolume = null;
        dof = null;
        CachePostProcessOverrides();

        if (target != null && targetController == null)
        {
            targetController = target.GetComponent<CharacterController>();
        }

        SnapToTargetImmediate();

        LayerMask volMask = (camData != null) ? camData.volumeLayerMask : (LayerMask)1;
        VolumeManager.instance.Update(transform, volMask);
    }

    private void CachePostProcessOverrides()
    {
        if (postProcessVolume == null)
        {
            postProcessVolume = FindAnyObjectByType<Volume>();
        }

        if (postProcessVolume != null && postProcessVolume.profile != null)
        {
            postProcessVolume.profile.TryGet(out dof);
        }
    }

    void LateUpdate()
    {
        if (target == null) return;

        float dt = Time.deltaTime;
        if (dt <= 0.00001f) return;

        // Saat pemain jatuh mati, biarkan kamera diam dramatis melihat jurang
        if (isPlayerDead) return;

        // 1. Update zona Rumah, zona Jembatan, & zona Sungai Meluas (Map 2)
        UpdateHouseZoneState();
        UpdateBridgeZoneState();

        float targetRiverBlend = (!inHouseMode && !inBridgeMode) ? ComputeTargetRiverBlend(target.position.x) : 0f;
        currentRiverBlend = Mathf.SmoothDamp(currentRiverBlend, targetRiverBlend, ref riverBlendVel, Mathf.Max(0.05f, riverBlendSmoothTime));
        cinematicCloseUpBlend = Mathf.SmoothDamp(
            cinematicCloseUpBlend,
            cinematicCloseUpActive ? 1f : 0f,
            ref cinematicCloseUpBlendVel,
            Mathf.Max(0.15f, cinematicCloseUpSmoothTime));
        widePovBlend = Mathf.SmoothDamp(
            widePovBlend,
            widePovActive ? 1f : 0f,
            ref widePovBlendVel,
            Mathf.Max(0.15f, widePovSmoothTime));

        // 2. Hitung horizontal look-ahead halus saat mode follow luar ruangan
        if (!hasLastTargetX)
        {
            lastTargetX = target.position.x;
            hasLastTargetX = true;
        }
        float vx = (target.position.x - lastTargetX) / dt;
        lastTargetX = target.position.x;

        float desiredLookAhead = 0f;
        bool atEndStopX = enableMaxCameraX && target.position.x >= maxCameraX;
        if (!inHouseMode && !inBridgeMode && !cameraHoldActive && !atEndStopX && Mathf.Abs(vx) > 0.2f)
        {
            desiredLookAhead = Mathf.Sign(vx) * (lookAheadDistance + riverExtraLookAhead * currentRiverBlend + widePovExtraLookAhead * widePovBlend);
        }
        currentLookAheadX = Mathf.SmoothDamp(currentLookAheadX, desiredLookAhead, ref lookAheadVel, lookAheadSmoothTime);

        // 3. Tentukan posisi tujuan, smoothing, & FOV
        Vector3 desiredPos;
        float activeSmoothTime;
        float desiredFOV;

        if (inHouseMode)
        {
            desiredPos = houseCameraPos;
            activeSmoothTime = houseSmoothTime;
            desiredFOV = houseFOV;
        }
        else if (inBridgeMode)
        {
            desiredPos = bridgeCameraPos;
            activeSmoothTime = bridgeSmoothTime;
            desiredFOV = bridgeFOV;
        }
        else
        {
            Vector3 followPos = cameraHoldActive ? cameraHoldAnchor : target.position;
            if (followYZ)
            {
                float effY = p_yPos + riverExtraHeightY * currentRiverBlend + widePovExtraHeightY * widePovBlend;
                float effZ = p_zPos + riverExtraPullBackZ * currentRiverBlend + widePovExtraPullBackZ * widePovBlend;
                // Saat di atas sungai, stabilkan Y terhadap permukaan air agar kamera tidak naik-turun tajam setiap kali loncat!
                float baseTargetY = Mathf.Lerp(followPos.y, Mathf.Max(followPos.y * 0.45f, 0.04f), currentRiverBlend * 0.55f);
                yPos = baseTargetY + effY;
                zPos = followPos.z - effZ;
            }
            float desiredX = followPos.x + currentLookAheadX;
            if (enableMaxCameraX && desiredX > maxCameraX)
            {
                desiredX = maxCameraX;
            }
            desiredPos = new Vector3(desiredX, yPos, zPos);
            activeSmoothTime = Mathf.Lerp(smoothTime, Mathf.Max(smoothTime, 0.38f), Mathf.Max(currentRiverBlend, widePovBlend * 0.85f));
            desiredFOV = Mathf.Lerp(followFOV, riverFOV, currentRiverBlend);
            if (widePovBlend > 0.0005f)
            {
                desiredFOV = Mathf.Lerp(desiredFOV, widePovTargetFOV, widePovBlend);
            }

            if (cinematicCloseUpBlend > 0.0005f)
            {
                // Mendekat sangat mulus ke arah player ala kamera jembatan/sungai Little Nightmares
                desiredPos += new Vector3(
                    cinematicLateralOffsetX * cinematicCloseUpBlend,
                    cinematicHeightDeltaY * cinematicCloseUpBlend,
                    cinematicPullInZ * cinematicCloseUpBlend);
                activeSmoothTime = Mathf.Lerp(activeSmoothTime, Mathf.Max(0.65f, cinematicCloseUpSmoothTime * 0.85f), cinematicCloseUpBlend);
                desiredFOV = Mathf.Lerp(desiredFOV, cinematicTargetFOV, cinematicCloseUpBlend);
            }
        }

        // Goyangan atmosferik halus ala Little Nightmares
        if (handheldSwayAmount > 0.0001f)
        {
            float t = Time.time * handheldSwaySpeed;
            float amp = inHouseMode ? (handheldSwayAmount * 0.55f) : handheldSwayAmount;
            float swayX = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f * amp;
            float swayY = (Mathf.PerlinNoise(1.73f, t) - 0.5f) * 2f * amp * 0.7f;
            desiredPos += new Vector3(swayX, swayY, 0f);
        }

        transform.position = Vector3.SmoothDamp(
            transform.position,
            desiredPos,
            ref velocity,
            activeSmoothTime,
            maxSpeed
        );

        // 4. Smooth FOV
        if (cam != null)
        {
            cam.fieldOfView = Mathf.SmoothDamp(cam.fieldOfView, desiredFOV, ref fovVelocity, fovSmoothTime);
        }

        // 5. Rotasi sinematik halus
        float activeLookAtH = Mathf.Lerp(lookAtHeightOffset, riverLookAtHeightOffset, currentRiverBlend);
        if (widePovBlend > 0.0005f)
        {
            activeLookAtH = Mathf.Lerp(activeLookAtH, widePovLookAtHeightOffset, widePovBlend);
        }
        Vector3 playerFocusPoint = target.position + Vector3.up * activeLookAtH;
        Vector3 playerTorsoPoint = target.position + Vector3.up * 1.0f;
        Vector3 lookPoint;

        if (inHouseMode)
        {
            lookPoint = Vector3.Lerp(houseLookTarget, playerTorsoPoint, housePlayerTrackWeight);
        }
        else if (inBridgeMode)
        {
            lookPoint = Vector3.Lerp(bridgeLookTarget, playerFocusPoint, bridgePlayerTrackWeight);
        }
        else
        {
            lookPoint = cameraHoldActive
                ? Vector3.Lerp(cameraHoldAnchor + Vector3.up * activeLookAtH, playerFocusPoint, 0.25f)
                : playerFocusPoint;
            if (enableMaxCameraX && lookPoint.x > maxCameraX)
            {
                lookPoint.x = maxCameraX;
            }

            // Sedikit condong sangat halus ke arah latar (TIDAK langsung fokus/menoleh penuh ke musuh)
            if (cinematicCloseUpBlend > 0.001f && cinematicSubtleGlanceTarget != null && cinematicSubtleGlanceTarget.gameObject.activeInHierarchy && cinematicSubtleGlanceWeight > 0.001f)
            {
                Vector3 subtleBgPt = cinematicSubtleGlanceTarget.position + Vector3.up * 2.4f;
                lookPoint = Vector3.Lerp(lookPoint, subtleBgPt, cinematicSubtleGlanceWeight * cinematicCloseUpBlend);
            }
        }

        Vector3 toTarget = lookPoint - transform.position;
        if (toTarget.sqrMagnitude > 0.001f)
        {
            Quaternion rawLook = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            Quaternion targetRot;

            if (inHouseMode)
            {
                targetRot = rawLook;
            }
            else
            {
                Vector3 euler = rawLook.eulerAngles;
                float deltaYaw = Mathf.DeltaAngle(0f, euler.y);
                float baseYawLimit = inBridgeMode ? 4.5f : maxCinematicYaw;
                float yawLimit = Mathf.Lerp(baseYawLimit, cinematicMaxYaw, cinematicCloseUpBlend);
                float clampedYaw = Mathf.Clamp(deltaYaw, -yawLimit, yawLimit);
                targetRot = Quaternion.Euler(euler.x, clampedYaw, 0f);
            }

            float rotSpd = Mathf.Lerp(rotationSmoothSpeed, Mathf.Min(rotationSmoothSpeed, 2.8f), cinematicCloseUpBlend);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-rotSpd * dt));
        }

        // 6. Auto-Focus Depth of Field mengikuti jarak karakter
        UpdateDepthOfField(playerTorsoPoint, dt);
    }

    private bool IsInsideHouseBounds(Vector3 pos, float xMargin)
    {
        Bounds b = new Bounds(houseBoundsCenter, houseBoundsSize);
        return pos.x >= b.min.x && pos.x <= (houseExitDoorX - xMargin) &&
               pos.z >= b.min.z && pos.z <= b.max.z &&
               pos.y >= b.min.y && pos.y <= b.max.y;
    }

    private void UpdateHouseZoneState()
    {
        if (!enableHouseZone)
        {
            inHouseMode = false;
            return;
        }

        if (inHouseMode)
        {
            // Begitu karakter keluar melewati pintu rumah, kamera langsung bergerak ke luar
            if (target.position.x > houseExitDoorX || !IsInsideHouseBounds(target.position, -0.5f))
            {
                inHouseMode = false;
            }
        }
        else
        {
            // Jika karakter masuk kembali ke dalam rumah melewati pintu
            if (IsInsideHouseBounds(target.position, houseReenterBuffer))
            {
                inHouseMode = true;
            }
        }
    }

    private void UpdateBridgeZoneState()
    {
        if (!enableBridgeZone || inHouseMode)
        {
            inBridgeMode = false;
            return;
        }

        float px = target.position.x;

        if (!inBridgeMode)
        {
            if (px >= bridgeTriggerMinX && px <= bridgeTriggerMaxX)
            {
                inBridgeMode = true;
            }
        }
        else
        {
            if (px < bridgeTriggerMinX - bridgeWestExitBuffer)
            {
                inBridgeMode = false;
                return;
            }

            if (px > bridgeTriggerMaxX)
            {
                bool isGrounded = (targetController == null) || targetController.isGrounded;
                if (!requireGroundedToExitEast || isGrounded || px > bridgeTriggerMaxX + 2.5f)
                {
                    inBridgeMode = false;
                }
            }
        }
    }
    // Sinkronisasi jarak jauh
    private void UpdateDepthOfField(Vector3 focusPoint, float dt)
    {
        if (!autoFocusDepthOfField) return;
        if (dof == null)
        {
            CachePostProcessOverrides();
            if (dof == null) return;
        }

        float targetDist = Vector3.Distance(transform.position, focusPoint);
        if (currentFocusDist <= 0.01f) currentFocusDist = targetDist;
        currentFocusDist = Mathf.Lerp(currentFocusDist, targetDist, 1f - Mathf.Exp(-dofFocusSmoothSpeed * dt));

        dof.focusDistance.value = Mathf.Max(0.5f, currentFocusDist);

        float wideBlend = Mathf.Clamp01(Mathf.Max(currentRiverBlend, widePovBlend));
        float followFl = Mathf.Lerp(followFocalLength, riverFocalLength, wideBlend);
        float followAp = Mathf.Lerp(followAperture, riverAperture, wideBlend);
        float targetFocal = inHouseMode ? houseFocalLength : (inBridgeMode ? bridgeFocalLength : followFl);
        float targetAperture = inHouseMode ? houseAperture : (inBridgeMode ? bridgeAperture : followAp);
        dof.focalLength.value = Mathf.Lerp(dof.focalLength.value, targetFocal, 1f - Mathf.Exp(-3.5f * dt));
        dof.aperture.value = Mathf.Lerp(dof.aperture.value, targetAperture, 1f - Mathf.Exp(-3.5f * dt));
    }

    private float ComputeTargetRiverBlend(float playerX)
    {
        if (!enableRiverWideZone) return 0f;
        float westIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(riverApproachStartX, riverFullWideStartX, playerX));
        float eastOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(riverFullWideEndX, riverExitEndX, playerX));
        return Mathf.Clamp01(Mathf.Min(westIn, eastOut));
    }

    void OnDrawGizmosSelected()
    {
        if (enableHouseZone)
        {
            Gizmos.color = new Color(1f, 0.65f, 0.2f, 0.45f);
            Gizmos.DrawWireCube(houseBoundsCenter, houseBoundsSize);
            Gizmos.color = new Color(1f, 0.75f, 0.2f, 1f);
            Gizmos.DrawWireSphere(houseCameraPos, 0.3f);
            Gizmos.DrawLine(houseCameraPos, houseLookTarget);
        }

        if (enableBridgeZone)
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.35f);
            float centerX = (bridgeTriggerMinX + bridgeTriggerMaxX) * 0.5f;
            float width = Mathf.Abs(bridgeTriggerMaxX - bridgeTriggerMinX);
            Gizmos.DrawWireCube(new Vector3(centerX, bridgeLookTarget.y, bridgeLookTarget.z), new Vector3(width, 6f, 10f));

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(bridgeCameraPos, 0.45f);
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(bridgeLookTarget, 0.35f);
            Gizmos.DrawLine(bridgeCameraPos, bridgeLookTarget);
        }
    }
}
