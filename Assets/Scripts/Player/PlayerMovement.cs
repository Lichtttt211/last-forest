using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Pengaturan Gerak & Loncat Normal")]
    public float moveSpeed = 3.8f;
    public float animSpeedNormal = 1.0f; // Kembali 100% normal untuk WASD biasa!
    public float jumpHeight = 1.4f;
    public float gravity = -24f;

    [Header("Pengaturan Sprint Realistis (Left Shift)")]
    public float sprintSpeed = 6.2f;
    public float waktuCapaiSprintPenuh = 1.1f;
    public float animSpeedShift = 1.10f;            // Lebih kalem & natural saat Shift (tidak ngebut 1.42 lagi)
    public float durasiAncangLoncatShift = 0.22f;   // Durasi persiapan loncat yang jelas & tetap luwes
    public float sprintJumpHeight = 1.75f;
    public float sprintJumpForwardBoost = 1.28f;

    [Header("Pengaturan Panjat Box / Ledge Climb (Little Nightmares)")]
    public float durasiPanjat = 2.25f;
    public float jarakDeteksiDinding = 0.65f;
    public float tinggiMinJangkauan = 0.65f;
    public float tinggiMaxJangkauan = 1.55f;
    public float jarakGantungBawahUjung = 1.15f;

    [Header("Pengaturan Loncat Ancang-Ancang Khusus Zona Jembatan")]
    [Tooltip("Zona X khusus tepi lompatan jembatan: di luar area ini loncatan 100% normal (ancang-ancang lari tetap dihitung dari belakang)")]
    public float bridgeZoneMinX = 14.5f;
    public float bridgeZoneMaxX = 19.5f;
    [Tooltip("Jarak lari sprint terus-menerus (meter) untuk mencapai tenaga loncat maksimal di jembatan")]
    public float jarakAncangMaksimal = 7.0f;
    [Tooltip("Kecepatan horizontal loncat saat ancang-ancang penuh (pas untuk menyentuh bibir jembatan seberang tanpa kebablasan)")]
    public float maxRunupJumpSpeed = 9.50f;
    [Tooltip("Tinggi loncat saat ancang-ancang penuh")]
    public float maxRunupJumpHeight = 2.28f;
    [Tooltip("Gravitasi saat loncat dengan ancang-ancang penuh")]
    public float maxRunupGravity = -21.8f;
    [Tooltip("Durasi persiapan loncat saat ancang-ancang penuh agar responsif di tepi papan")]
    public float runupWindupDuration = 0.11f;

    [Header("Deteksi Sentuhan Fisik Ujung Jembatan (Tanpa Magnet Jauh)")]
    public bool aktifkanGantungJembatan = true;
    public float bridgeEastLipX = 27.90f;
    public float bridgeZMin = -3.35f;
    public float bridgeZMax = -0.20f;
    [Tooltip("Jarak sentuh horizontal pusat karakter ke bibir kayu (sudah memperhitungkan radius CharacterController 0.30m + balok tepi di x=27.72)")]
    public float jarakSentuhTanganHorizontal = 0.56f;
    [Tooltip("Jangkauan vertikal maksimal tangan Aru di bawah bibir kayu (tinggi raih tangan Aru = 1.32m + toleransi balok bawah)")]
    public float jangkauanTanganVertikalMaks = 1.45f;
    [Tooltip("Batas ketinggian Y di bawah papan jembatan: animasi Falling baru aktif setelah Aru benar-benar jatuh melewati bawah jembatan")]
    public float bridgeFallAnimY = 5.75f;
    public float durasiGantungDanNaikJembatan = 2.25f;

    [Header("Pengaturan Kesandung Tali Jebakan (Stumble)")]
    [Tooltip("Total durasi animasi kesandung ke depan (selama ini kontrol pemain terkunci penuh)")]
    public float durasiKesandung = 1.05f;
    [Tooltip("Jarak terhuyung maju ke depan saat kesandung (2 langkah cepat menahan keseimbangan tanpa jatuh)")]
    public float jarakDorongKesandung = 1.15f;

    [Header("Pengaturan Rasa Berat & Pivot (Little Nightmares 2 Feel)")]
    public float akselerasiAwal = 6.5f;
    public float deselerasi = 16f;
    public float kecepatanBelokNormal = 520f;
    public float sudutMulaiPivot = 135f;
    public float waktuPivotSaatLari = 0.50f;
    public float waktuPivotSaatDiam = 0.65f;
    public float pengeremanDriftPivot = 10f;

    [Header("Pengaturan Crouch (Tombol Left Ctrl)")]
    public float crouchMoveSpeed = 1.8f;
    public bool crouchPakaiToggle = true;
    public float skalaTinggiCrouch = 0.6f;

    [Header("Pengaturan Dorong & Tarik (Klik Kiri Tahan)")]
    public float kecepatanDorongTarik = 0.85f;
    public float kecepatanAnimasiKaki = 1.6f;
    public float detectDistance = 1.0f;
    public float jarakBerdiriDariKotak = 0.42f;

    [Header("Referensi Kamera (Otomatis terisi Main Camera)")]
    public Transform cameraTransform;

    // ===== DATA STATUS YANG DIBACA OLEH PlayerAnimation.cs =====
    public bool IsMoving { get; private set; }
    public bool IsSprinting { get; private set; }
    public float SprintIntensity { get; private set; }
    public float RunAnimSpeed { get; private set; } = 1.0f;

    public bool IsSprintJumpWindup { get; private set; }
    public float SprintJumpWindupProgress { get; private set; }
    public float SprintLaunchTimer { get; private set; }

    public bool IsFalling { get; private set; }
    public Vector3 CurrentWorldVelocity { get; private set; }
    public bool IsCrouching { get; private set; }
    public bool IsPushing { get; private set; }
    public float PushAnimSpeed { get; private set; } = 1f;
    public PushableObject CurrentPushObject { get; private set; }
    public Vector3 PushDirection { get; private set; }

    public bool IsPivoting { get; private set; }
    public float PivotProgress { get; private set; }
    public float PivotTurnSign { get; private set; }
    public Vector3 PivotStartForward { get; private set; }
    public Vector3 PivotTargetDir { get; private set; }
    public bool PivotFromRun { get; private set; }

    public bool IsClimbing { get; private set; }
    public bool IsBridgeLedgeClimb { get; private set; }
    public float ClimbProgress { get; private set; }
    public Vector3 ClimbLedgeEdge { get; private set; }
    public Vector3 ClimbInwardDir { get; private set; }
    public Vector3 ClimbEndStandPos { get; private set; }

    public bool IsStumbling { get; private set; }
    public float StumbleProgress { get; private set; }
    public Vector3 StumbleDirection { get; private set; }

    public bool IsTrappedSitting { get; private set; }
    public float WaterDragIntensity { get; private set; }
    public float WaterSubmergedFraction { get; private set; }

    public event Action OnJumpTriggered;
    public event Action OnClimbStarted;
    public event Action OnStumbleStarted;

    // Komponen Internal
    private CharacterController controller;
    private PlayerAnimation playerAnim;

    private float tinggiAsliController;
    private Vector3 pusatAsliController;

    private float currentSpeed;
    private float sprintBuildUp;
    private float sprintJumpWindupTimer;
    private float verticalVelocity;
    private float groundedTimer;
    private float airTime;
    private float jumpCooldownTimer;
    private float climbCooldownTimer;
    private float jumpBufferTimer;
    private bool isInMap1Scene = true;
    private bool isStandingJump;
    private bool isSprintJumping;
    private bool isDoomedChasmFall;
    private Vector3 chasmFallHorizontalVel;
    private float sprintRunupDistance;
    private float activeJumpGravity;
    private float lockedRunupFactor;
    private Vector3 lastRunupPos;
    private bool hasLastRunupPos;

    // Data Internal Pivot
    private Quaternion pivotStartRot;
    private Quaternion pivotTargetRot;
    private Vector3 arahDriftPivot;
    private float kecepatanDriftPivot;
    private float pivotTimer;
    private float pivotDuration;

    // Data Internal Ledge Climb
    private float climbTimer;
    private float activeClimbDuration;
    private Vector3 climbStartPos;
    private Vector3 climbHangPos;
    private Vector3 climbMidPos;
    private Quaternion climbStartRot;
    private Quaternion climbTargetRot;

    // Data Internal Kesandung (Stumble)
    private float stumbleTimer;
    private Quaternion stumbleStartRot;
    private Quaternion stumbleTargetRot;

    // Pengunci kontrol sampai animasi selesai masuk ke Idle_3
    private bool sedangMenungguIdle;
    private float jedaMinimalLepas;

    void OnEnable()
    {
        RefreshActiveSceneCache(SceneManager.GetActiveScene());
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    void Start()
    {
        controller = GetComponent<CharacterController>();
        playerAnim = GetComponent<PlayerAnimation>();
        RefreshActiveSceneCache(SceneManager.GetActiveScene());

        tinggiAsliController = controller.height;
        pusatAsliController = controller.center;
        RunAnimSpeed = animSpeedNormal;

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        verticalVelocity = -2f;
        activeJumpGravity = gravity;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (controller != null && !controller.enabled)
        {
            controller.enabled = true;
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshActiveSceneCache(scene);
        if (!isInMap1Scene)
        {
            isDoomedChasmFall = false;
            chasmFallHorizontalVel = Vector3.zero;
        }
    }

    private void RefreshActiveSceneCache(Scene scene)
    {
        isInMap1Scene = scene.IsValid() && scene.name == "Map1_Showcase";
    }

    void Update()
    {
        float deltaTime = Time.deltaTime;

        if (jumpCooldownTimer > 0f) jumpCooldownTimer -= deltaTime;
        if (climbCooldownTimer > 0f) climbCooldownTimer -= deltaTime;
        if (jumpBufferTimer > 0f) jumpBufferTimer -= deltaTime;
        if (SprintLaunchTimer > 0f) SprintLaunchTimer -= deltaTime;

        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            jumpBufferTimer = 0.15f;
        }

        // 0. PRIORITAS TERTINGGI: Sedang Memanjat Kotak / Gantung Jembatan
        if (IsClimbing)
        {
            isDoomedChasmFall = false;
            ResetStatusSprint();
            JalankanLogikaPanjat(deltaTime);
            return;
        }

        // 0B. Jatuh Bebas di Jurang Jembatan (Anti Nyangkut di Balok Bawah / Tebing Batu)
        if (isDoomedChasmFall)
        {
            JalankanJatuhJurangAntiNyangkut(deltaTime);
            return;
        }

        // 0C. Sedang Kesandung Tali Jebakan (Kontrol pemain dikunci total sampai kembali seimbang)
        if (IsStumbling)
        {
            JalankanLogikaKesandung(deltaTime);
            return;
        }

        // 1. Cek apakah karakter menapak pijakan
        bool sedangDiPijakan = controller.isGrounded && verticalVelocity <= 0.25f;

        if (sedangDiPijakan)
        {
            if (airTime > 0.14f)
            {
                // Begitu baru mendarat di kayu/tanah berikutnya, pastikan cooldown loncat tidak menghalangi lompatan berikutnya
                jumpCooldownTimer = Mathf.Min(jumpCooldownTimer, 0.05f);
            }
            groundedTimer = 0.16f;
            airTime = 0f;
            verticalVelocity = -2f;
            isStandingJump = false;
            isSprintJumping = false;
            activeJumpGravity = gravity;
        }
        else
        {
            groundedTimer -= deltaTime;
            airTime += deltaTime;
        }

        // 2. Deteksi ZonaPanjat & ScriptPanjat (HANYA aktif saat Aru di udara & tepat menyentuh tepi panjat)
        if (!IsPushing && !IsCrouching && !sedangMenungguIdle && !IsSprintJumpWindup && climbCooldownTimer <= 0f)
        {
            if (!sedangDiPijakan && airTime > 0.04f && (CobaDeteksiZonaPanjat() || CobaDeteksiScriptPanjat()))
            {
                return;
            }
        }

        // 2B. KHUSUS Map1_Showcase: jika Aru jatuh melewati bawah jangkauan pegangan jembatan (x=15.5..29.0, y<5.55)
        if (isInMap1Scene && aktifkanGantungJembatan && transform.position.x >= 15.5f && transform.position.x <= 29.0f && transform.position.y < 5.55f)
        {
            MulaiJatuhJurangAntiNyangkut();
            JalankanJatuhJurangAntiNyangkut(deltaTime);
            return;
        }

        // 3. Blokir semua kontrol sampai animasi Push_End selesai masuk ke Idle_3
        if (sedangMenungguIdle)
        {
            currentSpeed = 0f;
            ResetStatusSprint();
            IsPivoting = false;
            IsMoving = false;
            IsPushing = false;
            IsFalling = false;
            PushAnimSpeed = 1f;

            if (jedaMinimalLepas > 0f) jedaMinimalLepas -= deltaTime;

            bool sudahDiIdle = (playerAnim == null) || (jedaMinimalLepas <= 0f && playerAnim.SudahMasukIdle);

            if (!sudahDiIdle)
            {
                verticalVelocity += gravity * deltaTime;
                controller.Move(new Vector3(0f, verticalVelocity * deltaTime, 0f));
                return;
            }
            else
            {
                sedangMenungguIdle = false;
            }
        }

        // 4. Cek Input Klik Kiri Tahan untuk Mendorong / Menarik
        bool tahanKlikKiri = Mouse.current != null && Mouse.current.leftButton.isPressed;

        if (tahanKlikKiri && !IsCrouching && !IsPivoting && !IsSprintJumpWindup && controller.isGrounded && groundedTimer > 0f && !isStandingJump)
        {
            if (!IsPushing)
            {
                CobaPegangBenda();
            }
        }
        else
        {
            if (IsPushing)
            {
                LepasBenda();
                return;
            }
        }

        if (IsPushing && CurrentPushObject != null)
        {
            currentSpeed = 0f;
            ResetStatusSprint();
            IsPivoting = false;
            JalankanLogikaDorongTarik(deltaTime);
            return;
        }

        // FASE PERSIAPAN LONCAT SPRINT BERDASARKAN JARAK
        if (IsSprintJumpWindup)
        {
            float durasiWindupAktif = Mathf.Lerp(
                Mathf.Max(0.05f, durasiAncangLoncatShift),
                Mathf.Max(0.05f, runupWindupDuration),
                lockedRunupFactor);

            sprintJumpWindupTimer += deltaTime;
            SprintJumpWindupProgress = Mathf.Clamp01(sprintJumpWindupTimer / durasiWindupAktif);

            // Biarkan langkah akhir lari tetap jalan lembut (0.65x), TIDAK dibekukan agar kaki tetap alami!
            RunAnimSpeed = 0.65f;

            // Karakter tetap melangkah maju mengambil momentum tolakan terakhir
            Vector3 gerakAncang = transform.forward * (currentSpeed * 0.85f);
            verticalVelocity += gravity * deltaTime;
            if (lockedRunupFactor > 0.35f)
            {
                // Jangan langsung terpeleset jatuh selama 0.11 detik tolakan kaki di tepi papan
                verticalVelocity = Mathf.Max(verticalVelocity, -0.5f);
            }
            gerakAncang.y = verticalVelocity;
            controller.Move(gerakAncang * deltaTime);

            // Begitu persiapan selesai -> LANGSUNG MENGHENTAK LONCAT BERDASARKAN JARAK ANCANG-ANCANG!
            if (SprintJumpWindupProgress >= 1f)
            {
                IsSprintJumpWindup = false;
                SprintJumpWindupProgress = 0f;
                isSprintJumping = true;
                SprintLaunchTimer = 0.25f;
                RunAnimSpeed = animSpeedNormal;

                // Kurva tenaga murni dari jarak ancang-ancang sprint (0m -> jarakAncangMaksimal)
                float runupCurve = Mathf.SmoothStep(0f, 1f, lockedRunupFactor);
                float baseSprintLaunchSpeed = Mathf.Lerp(moveSpeed * 1.15f, sprintSpeed * sprintJumpForwardBoost, Mathf.Max(0.35f, SprintIntensity));
                currentSpeed = Mathf.Lerp(baseSprintLaunchSpeed, maxRunupJumpSpeed, runupCurve);

                float tinggiLoncat = Mathf.Lerp(sprintJumpHeight, maxRunupJumpHeight, runupCurve);
                activeJumpGravity = Mathf.Lerp(gravity, maxRunupGravity, runupCurve);
                verticalVelocity = Mathf.Sqrt(tinggiLoncat * -2f * activeJumpGravity);

                groundedTimer = 0f;
                jumpCooldownTimer = 0.7f;
                sprintRunupDistance = 0f;
                hasLastRunupPos = false;

                OnJumpTriggered?.Invoke();
            }
            return;
        }

        // ================= LOGIKA CROUCH (LEFT CTRL) =================

        if (Keyboard.current != null && controller.isGrounded && !isStandingJump && !IsPivoting)
        {
            if (crouchPakaiToggle)
            {
                if (Keyboard.current.leftCtrlKey.wasPressedThisFrame)
                {
                    if (!IsCrouching) AturStatusCrouch(true);
                    else if (!AdaAtapDiAtas()) AturStatusCrouch(false);
                }
            }
            else
            {
                if (Keyboard.current.leftCtrlKey.isPressed)
                {
                    if (!IsCrouching) AturStatusCrouch(true);
                }
                else
                {
                    if (IsCrouching && !AdaAtapDiAtas()) AturStatusCrouch(false);
                }
            }
        }

        // INPUT WASD, LOGIKA GERAK, SPRINT

        Vector2 input = Vector2.zero;
        bool tahanShift = false;

        if (!isStandingJump && Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) input.y += 1f;
            if (Keyboard.current.sKey.isPressed) input.y -= 1f;
            if (Keyboard.current.dKey.isPressed) input.x += 1f;
            if (Keyboard.current.aKey.isPressed) input.x -= 1f;
            tahanShift = Keyboard.current.leftShiftKey.isPressed;
        }

        // konversi ke arah kamera

        Vector3 moveDir = HitungArahKamera(input);
        bool adaInputGerak = moveDir.sqrMagnitude > 0.01f;

        // sprint dan penambahan tenaga sprint

        IsSprinting = tahanShift && adaInputGerak && !IsCrouching && !IsPivoting && WaterDragIntensity < 0.22f;

        // Bangun tenaga Sprint secara BERTAHAP + ukur jarak ancang-ancang lari nyata di tanah
        if (IsSprinting)
        {
            float lajuBangun = (currentSpeed >= moveSpeed * 0.65f) ? (1f / Mathf.Max(0.1f, waktuCapaiSprintPenuh)) : (0.35f / Mathf.Max(0.1f, waktuCapaiSprintPenuh));
            sprintBuildUp = Mathf.MoveTowards(sprintBuildUp, 1f, deltaTime * lajuBangun);

            if (controller.isGrounded)
            {
                if (hasLastRunupPos)
                {
                    Vector3 deltaXZ = transform.position - lastRunupPos;
                    deltaXZ.y = 0f;
                    float stepDist = deltaXZ.magnitude;
                    // Hanya hitung jika lari lurus ke depan (bukan berputar di tempat)
                    if (stepDist > 0.0001f && Vector3.Dot(deltaXZ / stepDist, transform.forward) > 0.6f)
                    {
                        sprintRunupDistance = Mathf.Min(jarakAncangMaksimal, sprintRunupDistance + stepDist);
                    }
                    else
                    {
                        sprintRunupDistance = Mathf.MoveTowards(sprintRunupDistance, 0f, deltaTime * 8f);
                    }
                }
                lastRunupPos = transform.position;
                hasLastRunupPos = true;
            }
        }
        else if (!isSprintJumping)
        {
            sprintBuildUp = Mathf.MoveTowards(sprintBuildUp, 0f, deltaTime * 2.8f);
            sprintRunupDistance = Mathf.MoveTowards(sprintRunupDistance, 0f, deltaTime * 10f);
            hasLastRunupPos = false;
        }

        SprintIntensity = Mathf.Pow(sprintBuildUp, 1.5f);

        float maxSpeedSekarang;
        if (IsCrouching)
        {
            maxSpeedSekarang = crouchMoveSpeed;
        }
        else if (isSprintJumping)
        {
            maxSpeedSekarang = currentSpeed;
        }
        else
        {
            maxSpeedSekarang = Mathf.Lerp(moveSpeed, sprintSpeed, SprintIntensity);
        }

        if (WaterDragIntensity > 0.001f)
        {
            maxSpeedSekarang *= Mathf.Lerp(1.0f, 0.34f, WaterDragIntensity);
        }

        Vector3 horizontalVelocity = Vector3.zero;
        IsMoving = false;

        // Picu Pivot 180° HANYA jika berbalik arah > 135° (A<->D / W<->S)
        if (!IsPivoting && adaInputGerak && controller.isGrounded && !IsCrouching)
        {
            float sudutKeTarget = Vector3.Angle(transform.forward, moveDir);
            if (sudutKeTarget > sudutMulaiPivot)
            {
                MulaiPivot180(moveDir);
            }
        }

        if (IsPivoting)
        {
            ResetStatusSprint();
            pivotTimer += deltaTime;
            PivotProgress = Mathf.Clamp01(pivotTimer / pivotDuration);

            float kurvaRotasi = PivotFromRun
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.92f, PivotProgress))
                : Mathf.SmoothStep(0f, 1f, PivotProgress);

            transform.rotation = Quaternion.Slerp(pivotStartRot, pivotTargetRot, kurvaRotasi);

            kecepatanDriftPivot = Mathf.MoveTowards(kecepatanDriftPivot, 0f, pengeremanDriftPivot * deltaTime);
            horizontalVelocity = arahDriftPivot * kecepatanDriftPivot;
            currentSpeed = 0f;
            IsMoving = false;

            if (PivotProgress >= 1f)
            {
                IsPivoting = false;
                PivotProgress = 0f;
                transform.rotation = pivotTargetRot;
            }
        }

        // rotasi dan akselerasi halus 
        else if (adaInputGerak)
        {
            float speedBelok = IsCrouching ? (kecepatanBelokNormal * 0.75f) : Mathf.Lerp(kecepatanBelokNormal, kecepatanBelokNormal * 0.78f, SprintIntensity);
            Quaternion targetRotation = Quaternion.LookRotation(moveDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                speedBelok * deltaTime
            );

            float lajuAksel = Mathf.Lerp(akselerasiAwal, akselerasiAwal * 1.5f, SprintIntensity);
            float faktorAksel = controller.isGrounded ? lajuAksel : (lajuAksel * 0.25f);

            float lajuPerubahan = (currentSpeed > maxSpeedSekarang && controller.isGrounded) ? (deselerasi * 0.65f) : faktorAksel;
            currentSpeed = Mathf.MoveTowards(currentSpeed, maxSpeedSekarang, lajuPerubahan * deltaTime);

            horizontalVelocity = transform.forward * currentSpeed;
            IsMoving = true;
        }
        else
        {
            // Rem saat berhenti
            float faktorRem = controller.isGrounded ? deselerasi : (isSprintJumping ? 1.4f : (deselerasi * 0.25f));
            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, faktorRem * deltaTime);

            horizontalVelocity = transform.forward * currentSpeed;
            IsMoving = false;
        }

        // Lari normal tetap 1.0 utuh! Hanya saat Shift naik tipis ke animSpeedShift (1.10)
        float targetRunAnimSpeed = IsSprinting
            ? Mathf.Lerp(animSpeedNormal, animSpeedShift, SprintIntensity)
            : animSpeedNormal;
        if (WaterDragIntensity > 0.001f)
        {
            targetRunAnimSpeed *= Mathf.Lerp(1.0f, 0.58f, WaterDragIntensity);
        }
        RunAnimSpeed = Mathf.MoveTowards(RunAnimSpeed, targetRunAnimSpeed, deltaTime * 5f);

        // Logika Loncat (dengan Jump Input Buffer 0.15s agar tidak pernah gagal loncat di kayu mengambang!)
        if (!IsCrouching && !IsPivoting && jumpBufferTimer > 0f)
        {
            if (groundedTimer > 0f && jumpCooldownTimer <= 0f)
            {
                jumpBufferTimer = 0f;
                float activeJumpHeight = jumpHeight * Mathf.Lerp(1.0f, 0.40f, WaterDragIntensity);
                if (!IsMoving && currentSpeed < 0.5f)
                {
                    isStandingJump = true;
                    isSprintJumping = false;
                    currentSpeed = 0f;
                    horizontalVelocity = Vector3.zero;
                    verticalVelocity = Mathf.Sqrt(activeJumpHeight * -2f * gravity);
                    groundedTimer = 0f;
                    jumpCooldownTimer = 0.22f;
                    OnJumpTriggered?.Invoke();
                }
                else if (IsSprinting || SprintIntensity > 0.20f)
                {
                    if (isInMap1Scene)
                    {
                        // Map 1: pertahankan sistem ancang-ancang jembatan 100% seperti semula
                        bool diZonaJembatan = transform.position.x >= bridgeZoneMinX
                            && transform.position.x <= bridgeZoneMaxX
                            && transform.forward.x > 0.25f;
                        lockedRunupFactor = diZonaJembatan
                            ? Mathf.Clamp01(sprintRunupDistance / Mathf.Max(0.5f, jarakAncangMaksimal))
                            : 0f;
                        IsSprintJumpWindup = true;
                        sprintJumpWindupTimer = 0f;
                        SprintJumpWindupProgress = 0f;
                        return;
                    }
                    else
                    {
                        // Map 2 (rakit/kayu mengambang): langsung melompat responsif tanpa delay 0.22s yang bikin kebablasan ke air!
                        isSprintJumping = true;
                        SprintLaunchTimer = 0.22f;
                        RunAnimSpeed = animSpeedNormal;
                        currentSpeed = Mathf.Lerp(moveSpeed * 1.15f, sprintSpeed * sprintJumpForwardBoost, Mathf.Max(0.35f, SprintIntensity));
                        horizontalVelocity = transform.forward * currentSpeed;
                        float tinggiSprint = sprintJumpHeight * Mathf.Lerp(1.0f, 0.45f, WaterDragIntensity);
                        activeJumpGravity = gravity;
                        verticalVelocity = Mathf.Sqrt(tinggiSprint * -2f * activeJumpGravity);
                        groundedTimer = 0f;
                        jumpCooldownTimer = 0.25f;
                        OnJumpTriggered?.Invoke();
                    }
                }
                else
                {
                    isSprintJumping = false;
                    verticalVelocity = Mathf.Sqrt(activeJumpHeight * -2f * gravity);
                    groundedTimer = 0f;
                    jumpCooldownTimer = 0.22f;
                    OnJumpTriggered?.Invoke();
                }
            }
        }

        // Sensor Deteksi Jatuh Bebas (Falling)
        float tinggiCekMaks = Mathf.Max(jumpHeight, Mathf.Max(sprintJumpHeight, maxRunupJumpHeight)) + 0.6f;
        bool adaLantaiDiBawah = CekTanahDiBawah(transform.position, tinggiCekMaks);
        bool diAtasJurangJembatan = isInMap1Scene && transform.position.x >= 16.5f && transform.position.x <= 29.0f;

        if (WaterSubmergedFraction > 0.30f)
        {
            // Di dalam air: biarkan fisika fluida (buoyancy + drag) bekerja tanpa pose jatuh bebas di udara
            IsFalling = false;
        }
        else if (diAtasJurangJembatan)
        {
            // Di area jurang jembatan Map 1: tetap di animasi loncat sepanjang lengkungan loncatan
            IsFalling = !sedangDiPijakan && transform.position.y < bridgeFallAnimY && verticalVelocity < -1.0f;
        }
        else
        {
            IsFalling = !sedangDiPijakan && !adaLantaiDiBawah && verticalVelocity <= 0.5f;
        }

        if (IsFalling)
        {
            IsMoving = false;
        }

        if (IsFalling && IsCrouching)
        {
            AturStatusCrouch(false);
        }

        PushAnimSpeed = 1f;

        if (WaterSubmergedFraction > 0.01f)
        {
            // Fisika Fluida Newton Murni: Gravitasi vs Gaya Apung Archimedes + Hambatan Fluida Kuadratik (Plunge Drag)
            float f = WaterSubmergedFraction;
            float baseG = Mathf.Lerp((isSprintJumping && activeJumpGravity < -0.1f) ? activeJumpGravity : gravity, -9.81f, f);
            float buoyancyAcc = 9.81f * 0.68f * f;
            float vertDragAcc = (-verticalVelocity * Mathf.Abs(verticalVelocity) * 0.55f - verticalVelocity * 3.2f) * f;
            verticalVelocity += (baseG + buoyancyAcc + vertDragAcc) * deltaTime;
        }
        else
        {
            float gravitasiAktif = (isSprintJumping && activeJumpGravity < -0.1f) ? activeJumpGravity : gravity;
            verticalVelocity += gravitasiAktif * deltaTime;
        }
        Vector3 velocity = horizontalVelocity;
        velocity.y = verticalVelocity;
        CurrentWorldVelocity = velocity;

        CollisionFlags collision = controller.Move(velocity * deltaTime);

        if ((collision & CollisionFlags.Below) != 0 && verticalVelocity < 0f)
        {
            verticalVelocity = (WaterSubmergedFraction > 0.25f) ? -0.5f : -2f;
            isStandingJump = false;
            isSprintJumping = false;
            activeJumpGravity = gravity;
        }
    }

    private void ResetStatusSprint()
    {
        IsSprinting = false;
        IsSprintJumpWindup = false;
        SprintJumpWindupProgress = 0f;
        sprintBuildUp = 0f;
        SprintIntensity = 0f;
        sprintRunupDistance = 0f;
        hasLastRunupPos = false;
        RunAnimSpeed = animSpeedNormal;
    }

    // ================= SISTEM DETEKSI SENTUHAN FISIK UJUNG JEMBATAN + PANJAT BOX =================

    private bool CobaDeteksiLedgeJembatan()
    {
        if (!aktifkanGantungJembatan) return false;
        if (verticalVelocity > 2.8f) return false;
        if (transform.forward.x < 0.25f) return false;

        Vector3 pos = transform.position;

        // HARUS benar-benar menyentuh ujung papan kayu (pusat CC berhenti di x=27.43..27.53 karena radius 0.30m)
        if (pos.x < (bridgeEastLipX - jarakSentuhTanganHorizontal) || pos.x > (bridgeEastLipX + 0.18f))
            return false;
        if (pos.z < bridgeZMin || pos.z > bridgeZMax)
            return false;

        // Cari ketinggian tepat papan kayu di ujung jembatan seberang sesuai posisi Z Aru
        float clampedZ = Mathf.Clamp(pos.z, bridgeZMin + 0.15f, bridgeZMax - 0.15f);
        Vector3 rayOrigin = new Vector3(bridgeEastLipX + 0.18f, 10.5f, clampedZ);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 6.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        float ledgeY = float.MinValue;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger || hit.collider == controller || hit.transform == transform)
                continue;
            if (hit.point.y > 6.2f && hit.point.y > ledgeY)
            {
                ledgeY = hit.point.y;
            }
        }

        if (ledgeY <= 6.2f) return false;

        // Tangan Aru harus berada tepat di bawah bibir papan kayu:
        // - Jika di udara: 0.08m .. 1.45m di bawah papan
        // - Jika kaki sempat menyentuh balok penopang bawah / tebing di bawah papan (isGrounded): harus minimal 0.35m di bawah papan
        float dropBelowLedge = ledgeY - pos.y;
        float minDrop = controller.isGrounded ? 0.35f : 0.08f;
        if (dropBelowLedge < minDrop || dropBelowLedge > jangkauanTanganVertikalMaks)
            return false;

        // Jika di udara tapi baru saja lepas landas (<0.15s), abaikan
        if (!controller.isGrounded && airTime < 0.15f)
            return false;

        Vector3 bibirJembatan = new Vector3(bridgeEastLipX, ledgeY, clampedZ);
        Vector3 arahNaik = Vector3.right;
        Vector3 titikBerdiri = new Vector3(bridgeEastLipX + 0.62f, ledgeY + 0.02f, clampedZ);

        MulaiGantungDanNaikJembatan(bibirJembatan, arahNaik, titikBerdiri);
        return true;
    }

    private bool CobaDeteksiZonaPanjat()
    {
        if (ZonaPanjat.DaftarAktif.Count == 0 || controller == null) return false;

        ZonaPanjat zonaTerbaik = null;
        Vector3 bestBibir = Vector3.zero;
        Vector3 bestArah = Vector3.forward;
        Vector3 bestBerdiri = Vector3.zero;
        float bestDistSqr = float.MaxValue;

        for (int i = 0; i < ZonaPanjat.DaftarAktif.Count; i++)
        {
            ZonaPanjat zona = ZonaPanjat.DaftarAktif[i];
            if (zona == null || !zona.isActiveAndEnabled) continue;

            // Syarat mutlak: tubuh Aru harus tepat menyentuh area box trigger ZonaPanjat
            if (!zona.MenyentuhKarakter(controller)) continue;

            Vector3 arahMasuk = zona.ArahMasuk;
            if (zona.wajibMenghadap && Vector3.Dot(transform.forward, arahMasuk) < zona.minDotMenghadap)
                continue;

            zona.HitungTitikPanjat(transform.position, controller, out Vector3 bibir, out Vector3 arah, out Vector3 berdiri);

            // Jangan picu panjat jika kaki Aru sudah lebih tinggi dari bibir tepi
            if (transform.position.y >= bibir.y - 0.12f) continue;

            if (!zona.RuangAtasBebas(berdiri, controller)) continue;

            float dSqr = (bibir - transform.position).sqrMagnitude;
            if (dSqr < bestDistSqr)
            {
                bestDistSqr = dSqr;
                zonaTerbaik = zona;
                bestBibir = bibir;
                bestArah = arah;
                bestBerdiri = berdiri;
            }
        }

        if (zonaTerbaik == null) return false;

        MulaiPanjatLedge(bestBibir, bestArah, bestBerdiri, zonaTerbaik.durasiOverride);
        return true;
    }

    private bool CobaDeteksiScriptPanjat()
    {
        if (ScriptPanjat.DaftarAktif.Count == 0 || controller == null) return false;

        ScriptPanjat targetTerbaik = null;
        Vector3 bestBibir = Vector3.zero;
        Vector3 bestArah = Vector3.forward;
        Vector3 bestBerdiri = Vector3.zero;
        float bestDistSqr = float.MaxValue;

        for (int i = 0; i < ScriptPanjat.DaftarAktif.Count; i++)
        {
            ScriptPanjat sp = ScriptPanjat.DaftarAktif[i];
            if (sp == null || !sp.isActiveAndEnabled) continue;

            if (sp.CobaHitungTitikPanjat(
                transform.position,
                transform.forward,
                controller,
                out Vector3 bibir,
                out Vector3 arah,
                out Vector3 berdiri,
                out float distSqr))
            {
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    targetTerbaik = sp;
                    bestBibir = bibir;
                    bestArah = arah;
                    bestBerdiri = berdiri;
                }
            }
        }

        if (targetTerbaik == null) return false;

        MulaiPanjatLedge(bestBibir, bestArah, bestBerdiri, targetTerbaik.durasiOverride);
        return true;
    }

    private void MulaiGantungDanNaikJembatan(Vector3 bibirUjung, Vector3 arahMasuk, Vector3 titikBerdiriAtas, float durasiKustom = 0f)
    {
        IsClimbing = true;
        IsBridgeLedgeClimb = true;
        IsMoving = false;
        ResetStatusSprint();
        IsFalling = false;
        IsPivoting = false;
        isStandingJump = false;
        isSprintJumping = false;
        activeJumpGravity = gravity;
        currentSpeed = 0f;
        verticalVelocity = 0f;

        climbTimer = 0f;
        activeClimbDuration = durasiKustom > 0.1f ? durasiKustom : Mathf.Max(1.4f, durasiGantungDanNaikJembatan);
        ClimbProgress = 0f;
        ClimbLedgeEdge = bibirUjung;
        ClimbInwardDir = arahMasuk;
        ClimbEndStandPos = titikBerdiriAtas;

        climbStartPos = transform.position;
        climbStartRot = transform.rotation;
        climbTargetRot = Quaternion.LookRotation(arahMasuk, Vector3.up);

        // Jarak ideal sesuai panjang lengan Aru (0.31m, bahu 1.01m): bahu ~0.24m di bawah papan, tangan terangkat penuh menggenggam bibir kayu
        climbHangPos = new Vector3(bibirUjung.x, bibirUjung.y - 1.25f, bibirUjung.z) - arahMasuk * 0.14f;
        climbMidPos = new Vector3(bibirUjung.x, bibirUjung.y - 0.30f, bibirUjung.z) - arahMasuk * 0.10f;

        controller.enabled = false;
        OnClimbStarted?.Invoke();
    }

    private bool CobaDeteksiDanPanjatLedge()
    {
        Vector3 titikCekDinding = transform.position + Vector3.up * 0.65f;
        RaycastHit[] hitsDinding = Physics.RaycastAll(titikCekDinding, transform.forward, jarakDeteksiDinding);

        RaycastHit? dindingTerdekat = null;
        float jarakMin = float.MaxValue;

        foreach (RaycastHit hit in hitsDinding)
        {
            if (hit.collider == controller || hit.transform == transform) continue;
            if (hit.collider.GetComponentInParent<Map2Environment.Map2FloatingDebris>() != null) continue;
            if (Mathf.Abs(hit.normal.y) < 0.3f && hit.distance < jarakMin)
            {
                jarakMin = hit.distance;
                dindingTerdekat = hit;
            }
        }

        if (!dindingTerdekat.HasValue) return false;

        RaycastHit hitDinding = dindingTerdekat.Value;
        Vector3 arahMasuk = -hitDinding.normal;
        arahMasuk.y = 0f;
        if (arahMasuk.sqrMagnitude < 0.01f) return false;
        arahMasuk.Normalize();

        if (Vector3.Dot(transform.forward, arahMasuk) < 0.45f) return false;

        Vector3 titikCekAtas = hitDinding.point + arahMasuk * 0.25f + Vector3.up * 1.2f;
        RaycastHit[] hitsAtas = Physics.RaycastAll(titikCekAtas, Vector3.down, 1.5f);

        RaycastHit? permukaanAtas = null;
        float jarakAtasMin = float.MaxValue;

        foreach (RaycastHit hit in hitsAtas)
        {
            if (hit.collider == controller || hit.transform == transform) continue;
            if (hit.normal.y > 0.7f && hit.distance < jarakAtasMin)
            {
                jarakAtasMin = hit.distance;
                permukaanAtas = hit;
            }
        }

        if (!permukaanAtas.HasValue) return false;

        float tinggiUjung = permukaanAtas.Value.point.y;
        float selisihTinggiDariKaki = tinggiUjung - transform.position.y;

        if (selisihTinggiDariKaki < tinggiMinJangkauan || selisihTinggiDariKaki > tinggiMaxJangkauan)
        {
            return false;
        }

        Vector3 titikBibirUjung = new Vector3(hitDinding.point.x, tinggiUjung, hitDinding.point.z);
        Vector3 titikBerdiriAtas = titikBibirUjung + arahMasuk * 0.36f;

        Collider[] penghalangAtas = Physics.OverlapSphere(titikBerdiriAtas + Vector3.up * 0.55f, 0.22f);
        foreach (Collider c in penghalangAtas)
        {
            if (c != controller && c.transform != transform && c != permukaanAtas.Value.collider && c != hitDinding.collider)
            {
                return false;
            }
        }

        MulaiPanjatLedge(titikBibirUjung, arahMasuk, titikBerdiriAtas);
        return true;
    }

    private void MulaiPanjatLedge(Vector3 bibirUjung, Vector3 arahMasuk, Vector3 titikBerdiriAtas, float durasiKustom = 0f)
    {
        IsClimbing = true;
        IsBridgeLedgeClimb = false;
        IsMoving = false;
        ResetStatusSprint();
        IsFalling = false;
        IsPivoting = false;
        isStandingJump = false;
        isSprintJumping = false;
        activeJumpGravity = gravity;
        currentSpeed = 0f;
        verticalVelocity = 0f;

        climbTimer = 0f;
        activeClimbDuration = durasiKustom > 0.1f ? durasiKustom : Mathf.Max(0.8f, durasiPanjat);
        ClimbProgress = 0f;
        ClimbLedgeEdge = bibirUjung;
        ClimbInwardDir = arahMasuk;
        ClimbEndStandPos = titikBerdiriAtas;

        climbStartPos = transform.position;
        climbStartRot = transform.rotation;
        climbTargetRot = Quaternion.LookRotation(arahMasuk, Vector3.up);

        float lantaiBawah = transform.position.y - 1.5f;
        if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hitLantai, 3f))
        {
            if (hitLantai.collider != controller) lantaiBawah = hitLantai.point.y;
        }

        float yGantung = Mathf.Max(bibirUjung.y - jarakGantungBawahUjung, lantaiBawah + 0.08f);
        climbHangPos = new Vector3(bibirUjung.x, yGantung, bibirUjung.z) - arahMasuk * 0.22f;
        climbMidPos = bibirUjung - arahMasuk * 0.14f - Vector3.up * 0.18f;

        controller.enabled = false;
        OnClimbStarted?.Invoke();
    }

    private void JalankanLogikaPanjat(float deltaTime)
    {
        climbTimer += deltaTime;
        float durasi = activeClimbDuration > 0.1f ? activeClimbDuration : durasiPanjat;
        ClimbProgress = Mathf.Clamp01(climbTimer / durasi);
        float p = ClimbProgress;

        if (IsBridgeLedgeClimb)
        {
            // 4 Tahap Dramatis Jembatan:
            // 0.00 - 0.14 : Tangan menyambar & badan mengayun tertahan di bibir jembatan
            // 0.14 - 0.42 : Bergelantungan di atas jurang dengan ayunan halus
            // 0.42 - 0.64 : Menarik badan ke atas tepi papan kayu
            // 0.64 - 0.84 : Memanjat naik ke atas jembatan
            // 0.84 - 1.00 : Berdiri tegak stabil di jembatan seberang
            float tRot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.16f, p));
            transform.rotation = Quaternion.Slerp(climbStartRot, climbTargetRot, tRot);

            if (p < 0.14f)
            {
                float t = Mathf.SmoothStep(0f, 1f, p / 0.14f);
                float catchDip = Mathf.Sin(t * Mathf.PI) * 0.06f;
                transform.position = Vector3.Lerp(climbStartPos, climbHangPos, t) + Vector3.down * catchDip;
            }
            else if (p < 0.42f)
            {
                float hangT = (p - 0.14f) / 0.28f;
                float swayX = Mathf.Sin(hangT * Mathf.PI * 1.5f) * 0.045f * (1f - hangT * 0.4f);
                float swayY = Mathf.Sin(hangT * Mathf.PI * 2.0f) * 0.02f;
                transform.position = climbHangPos + ClimbInwardDir * swayX + Vector3.up * swayY;
            }
            else if (p < 0.64f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.42f) / 0.22f);
                transform.position = Vector3.Lerp(climbHangPos, climbMidPos, t);
            }
            else if (p < 0.84f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.64f) / 0.20f);
                float climbArc = Mathf.Sin(t * Mathf.PI) * 0.10f;
                transform.position = Vector3.Lerp(climbMidPos, ClimbEndStandPos, t) + Vector3.up * climbArc;
            }
            else
            {
                transform.position = ClimbEndStandPos;
            }
        }
        else
        {
            float tRot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.20f, p));
            transform.rotation = Quaternion.Slerp(climbStartRot, climbTargetRot, tRot);

            if (p < 0.20f)
            {
                float t = Mathf.SmoothStep(0f, 1f, p / 0.20f);
                transform.position = Vector3.Lerp(climbStartPos, climbHangPos, t);
            }
            else if (p < 0.50f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.20f) / 0.30f);
                transform.position = Vector3.Lerp(climbHangPos, climbMidPos, t);
            }
            else if (p < 0.74f)
            {
                float t = Mathf.SmoothStep(0f, 1f, (p - 0.50f) / 0.24f);
                transform.position = Vector3.Lerp(climbMidPos, ClimbEndStandPos, t);
            }
            else
            {
                transform.position = ClimbEndStandPos;
            }
        }

        if (ClimbProgress >= 1f)
        {
            transform.position = ClimbEndStandPos;
            transform.rotation = climbTargetRot;
            controller.enabled = true;

            IsClimbing = false;
            IsBridgeLedgeClimb = false;
            ClimbProgress = 0f;
            verticalVelocity = -2f;
            groundedTimer = 0.15f;
            airTime = 0f;
            jumpCooldownTimer = 0.3f;
            climbCooldownTimer = 0.25f;
        }
    }

    // putar badan

    private void MulaiPivot180(Vector3 targetArah)
    {
        IsPivoting = true;
        pivotTimer = 0f;
        PivotProgress = 0f;
        PivotStartForward = transform.forward;
        pivotStartRot = transform.rotation;
        PivotTargetDir = targetArah.normalized;
        pivotTargetRot = Quaternion.LookRotation(PivotTargetDir, Vector3.up);

        PivotFromRun = currentSpeed > 1.0f;
        arahDriftPivot = transform.forward;
        kecepatanDriftPivot = PivotFromRun ? (currentSpeed * 0.72f) : 0f;
        pivotDuration = PivotFromRun ? waktuPivotSaatLari : waktuPivotSaatDiam;

        float signedAngle = Vector3.SignedAngle(transform.forward, PivotTargetDir, Vector3.up);
        PivotTurnSign = (signedAngle >= 0f) ? 1f : -1f;

        ResetStatusSprint();
    }

    // fungsi crouch

    private void AturStatusCrouch(bool aktif)
    {
        IsCrouching = aktif;
        if (aktif) ResetStatusSprint();

        if (IsCrouching)
        {
            controller.height = tinggiAsliController * skalaTinggiCrouch;
            controller.center = new Vector3(
                pusatAsliController.x,
                pusatAsliController.y * skalaTinggiCrouch,
                pusatAsliController.z
            );
        }
        else
        {
            controller.height = tinggiAsliController;
            controller.center = pusatAsliController;
        }
    }

    /// <summary>
    /// Meneruskan fraksi kedalaman tubuh terendam (0..1) ke fisika fluida murni (buoyancy + drag) tanpa manipulasi posisi palsu.
    /// </summary>
    public void SetFluidPhysicsState(float submergedFraction)
    {
        float f = Mathf.Clamp01(submergedFraction);
        WaterSubmergedFraction = f;
        // Hambatan gerak horizontal (kuadratik halus): mata kaki hampir 0, pinggang–dada terasa berat alami
        WaterDragIntensity = Mathf.Clamp01(f * f * 0.85f + f * 0.15f);

        if (f > 0.25f && IsCrouching)
        {
            AturStatusCrouch(false);
        }
    }

    public void ResetFluidPhysicsState()
    {
        WaterSubmergedFraction = 0f;
        WaterDragIntensity = 0f;
    }

    private bool AdaAtapDiAtas()
    {
        float jarakCekAtap = tinggiAsliController - controller.height;
        Vector3 titikKepala = transform.position + Vector3.up * controller.height;

        // Abaikan semua collider Trigger (ZonaCheckpoint, ZonaSpawnHunter, ZonaPanjat, dll) & collider child Aru sendiri!
        RaycastHit[] hits = Physics.SphereCastAll(
            titikKepala,
            controller.radius * 0.85f,
            Vector3.up,
            jarakCekAtap + 0.05f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (hit.collider == controller || hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    // fungsi dorong dan tarik

    private void CobaPegangBenda()
    {
        Vector3 titikDada = transform.position + Vector3.up * 0.5f;
        RaycastHit[] hits = Physics.SphereCastAll(titikDada, 0.35f, transform.forward, detectDistance);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == controller) continue;

            PushableObject benda = hit.collider.GetComponent<PushableObject>();
            if (benda != null)
            {
                Collider boxCol = benda.AmbilCollider();
                Vector3 titikTerdekat = boxCol.ClosestPoint(titikDada);
                Vector3 arahKeKotak = titikTerdekat - titikDada;
                arahKeKotak.y = 0f;

                if (arahKeKotak.sqrMagnitude < 0.0001f)
                {
                    arahKeKotak = benda.transform.position - transform.position;
                    arahKeKotak.y = 0f;
                }

                if (Mathf.Abs(arahKeKotak.x) > Mathf.Abs(arahKeKotak.z))
                {
                    PushDirection = new Vector3(Mathf.Sign(arahKeKotak.x), 0f, 0f);
                }
                else
                {
                    PushDirection = new Vector3(0f, 0f, Mathf.Sign(arahKeKotak.z));
                }

                if (Vector3.Dot(transform.forward, PushDirection) < 0.25f)
                {
                    continue;
                }

                CurrentPushObject = benda;
                IsPushing = true;
                IsMoving = false;
                ResetStatusSprint();
                IsFalling = false;
                PushAnimSpeed = 1f;

                Physics.IgnoreCollision(controller, boxCol, true);

                transform.rotation = Quaternion.LookRotation(PushDirection, Vector3.up);
                AturJarakBerdiriKeKotak(1f);
                break;
            }
        }
    }

    private void AturJarakBerdiriKeKotak(float kecepatanLerp)
    {
        if (CurrentPushObject == null) return;

        Collider boxCol = CurrentPushObject.AmbilCollider();
        Vector3 asalRay = transform.position + Vector3.up * 0.5f - PushDirection * 0.4f;
        Ray ray = new Ray(asalRay, PushDirection);

        if (boxCol.Raycast(ray, out RaycastHit hit, 2.5f))
        {
            Vector3 posisiTarget = hit.point - PushDirection * jarakBerdiriDariKotak;
            posisiTarget.y = transform.position.y;

            Vector3 selisih = (posisiTarget - transform.position) * kecepatanLerp;
            selisih.y = 0f;

            if (selisih.sqrMagnitude > 0.00001f && CekTanahDiBawah(transform.position + selisih, 0.6f))
            {
                controller.Move(selisih);
            }
        }
    }

    private void JalankanLogikaDorongTarik(float deltaTime)
    {
        transform.rotation = Quaternion.LookRotation(PushDirection, Vector3.up);

        if (playerAnim != null && !playerAnim.SudahDiPushLoop)
        {
            AturJarakBerdiriKeKotak(deltaTime * 10f);
            controller.Move(Vector3.up * (-2f * deltaTime));
            PushAnimSpeed = 1f;
            return;
        }

        Collider boxCol = CurrentPushObject.AmbilCollider();

        Vector2 input = Vector2.zero;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) input.y += 1f;
            if (Keyboard.current.sKey.isPressed) input.y -= 1f;
            if (Keyboard.current.dKey.isPressed) input.x += 1f;
            if (Keyboard.current.aKey.isPressed) input.x -= 1f;
        }

        Vector3 inputKamera = HitungArahKamera(input);

        Vector3 arahGerak = Vector3.zero;
        float arahAnimasi = 1f;

        if (inputKamera.sqrMagnitude > 0.01f)
        {
            arahGerak = inputKamera.normalized;
            float dotMaju = Vector3.Dot(arahGerak, PushDirection);
            arahAnimasi = (dotMaju < -0.15f) ? -1f : 1f;
        }

        Vector3 pergeseran = arahGerak * (kecepatanDorongTarik * deltaTime);
        bool berhasilBergerak = false;

        if (arahGerak.sqrMagnitude > 0.01f)
        {
            Vector3 titikCekPlayer = transform.position + pergeseran + arahGerak * 0.3f;
            bool playerAmanDiLantai = CekTanahDiBawah(titikCekPlayer, 1.1f);
            bool jalurPlayerKosong = true;

            Vector3 titikDada = transform.position + Vector3.up * 0.55f;
            RaycastHit[] hitsPlayer = Physics.SphereCastAll(
                titikDada,
                controller.radius * 0.85f,
                arahGerak,
                pergeseran.magnitude + 0.1f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hitsPlayer)
            {
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (hit.collider == controller || hit.collider == boxCol || hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                if (hit.normal.y > 0.52f) continue; // Abaikan permukaan tanah/lereng landai yang bisa dipijak
                jalurPlayerKosong = false;
                break;
            }

            bool kotakAman = CurrentPushObject.BisaBergerak(pergeseran, controller);

            if (playerAmanDiLantai && jalurPlayerKosong && kotakAman)
            {
                CurrentPushObject.Gerakkan(pergeseran);
                Physics.SyncTransforms();

                controller.Move(pergeseran + Vector3.up * (-2f * deltaTime));
                berhasilBergerak = true;
            }
            else
            {
                controller.Move(Vector3.up * (-2f * deltaTime));
            }
        }
        else
        {
            controller.Move(Vector3.up * (-2f * deltaTime));
        }

        IsMoving = berhasilBergerak;
        PushAnimSpeed = berhasilBergerak ? (arahAnimasi * kecepatanAnimasiKaki) : 0f;
    }

    private void LepasBenda()
    {
        if (CurrentPushObject != null)
        {
            Physics.IgnoreCollision(controller, CurrentPushObject.AmbilCollider(), false);
        }

        IsPushing = false;
        IsMoving = false;
        CurrentPushObject = null;
        PushAnimSpeed = 1f;

        sedangMenungguIdle = true;
        jedaMinimalLepas = 0.15f;
    }

    // Hitung arah kamera

    private Vector3 HitungArahKamera(Vector2 input)
    {
        if (cameraTransform != null)
        {
            Vector3 camForward = cameraTransform.forward;
            Vector3 camRight = cameraTransform.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            return (camForward * input.y + camRight * input.x).normalized;
        }
        return new Vector3(input.x, 0f, input.y).normalized;
    }

    private void MulaiJatuhJurangAntiNyangkut()
    {
        isDoomedChasmFall = true;
        IsFalling = true;
        IsMoving = false;
        IsPivoting = false;
        IsPushing = false;
        if (IsCrouching) AturStatusCrouch(false);
        ResetStatusSprint();

        // Pertahankan momentum horizontal saat meluncur, tapi pantulkan/geser halus menjauhi tebing jika menabrak tepi jurang
        chasmFallHorizontalVel = new Vector3(CurrentWorldVelocity.x, 0f, CurrentWorldVelocity.z);
        if (transform.position.x > 25.0f && chasmFallHorizontalVel.x > -1.2f)
        {
            chasmFallHorizontalVel.x = -1.6f; // meluncur menjauh dari tebing timur ke tengah jurang
        }
        else if (transform.position.x < 19.5f && chasmFallHorizontalVel.x < 1.2f)
        {
            chasmFallHorizontalVel.x = 1.6f; // meluncur menjauh dari tebing barat ke tengah jurang
        }
        verticalVelocity = Mathf.Min(verticalVelocity, -2.5f);

        // Nonaktifkan collider sementara agar tidak mungkin nyangkut di balok bawah jembatan / tonjolan tebing batu
        if (controller != null && controller.enabled)
        {
            controller.enabled = false;
        }
    }

    private void JalankanJatuhJurangAntiNyangkut(float deltaTime)
    {
        IsFalling = true;
        IsMoving = false;

        // Jika terlalu dekat dinding tebing kiri/kanan, jaga dorongan halus menuju ruang kosong tengah jurang
        if (transform.position.x > 26.2f)
        {
            chasmFallHorizontalVel.x = Mathf.Min(chasmFallHorizontalVel.x, -1.8f);
        }
        else if (transform.position.x < 18.8f)
        {
            chasmFallHorizontalVel.x = Mathf.Max(chasmFallHorizontalVel.x, 1.8f);
        }
        else
        {
            chasmFallHorizontalVel = Vector3.MoveTowards(chasmFallHorizontalVel, Vector3.zero, 2.2f * deltaTime);
        }

        verticalVelocity += gravity * deltaTime;
        Vector3 vel = chasmFallHorizontalVel;
        vel.y = verticalVelocity;
        CurrentWorldVelocity = vel;
        transform.position += vel * deltaTime;
    }

    /// <summary>
    /// Memicu animasi kesandung ke depan saat kaki Aru tersangkut tali jebakan.
    /// Selama kesandung, semua input gerak pemain terkunci sampai Aru kembali seimbang (tanpa jatuh ke tanah).
    /// </summary>
    public void TriggerStumble(Vector3 forwardDir)
    {
        if (IsStumbling || IsClimbing || isDoomedChasmFall) return;

        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude < 0.001f)
            forwardDir = transform.forward;
        forwardDir.y = 0f;
        if (forwardDir.sqrMagnitude < 0.001f)
            forwardDir = Vector3.right;
        forwardDir.Normalize();

        IsStumbling = true;
        StumbleProgress = 0f;
        stumbleTimer = 0f;
        StumbleDirection = forwardDir;
        stumbleStartRot = transform.rotation;
        stumbleTargetRot = Quaternion.LookRotation(forwardDir, Vector3.up);

        IsMoving = false;
        ResetStatusSprint();
        IsPivoting = false;
        IsFalling = false;
        isStandingJump = false;
        isSprintJumping = false;
        if (IsPushing) LepasBenda();
        if (IsCrouching) AturStatusCrouch(false);
        sedangMenungguIdle = false;
        currentSpeed = 0f;

        OnStumbleStarted?.Invoke();
    }

    private void JalankanLogikaKesandung(float deltaTime)
    {
        float durasi = Mathf.Max(0.45f, durasiKesandung);
        float prevP = StumbleProgress;
        stumbleTimer += deltaTime;
        StumbleProgress = Mathf.Clamp01(stumbleTimer / durasi);
        float p = StumbleProgress;

        // Arahkan badan ke arah terhuyung dengan cepat
        float tRot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.22f, p));
        transform.rotation = Quaternion.Slerp(stumbleStartRot, stumbleTargetRot, tRot);

        // Terhuyung maju cepat di awal lalu mengerem alami selama 2 langkah kesandung (p = 0.00 -> 0.68)
        float prevT = Mathf.Clamp01(prevP / 0.68f);
        float currT = Mathf.Clamp01(p / 0.68f);
        float prevMoveCurve = 1f - Mathf.Pow(1f - prevT, 2.3f);
        float currMoveCurve = 1f - Mathf.Pow(1f - currT, 2.3f);
        float stepForward = (currMoveCurve - prevMoveCurve) * jarakDorongKesandung;

        if (controller != null && controller.enabled)
        {
            if (controller.isGrounded && verticalVelocity < 0f)
                verticalVelocity = -2f;
            verticalVelocity += gravity * deltaTime;

            Vector3 moveDelta = StumbleDirection * stepForward + Vector3.up * (verticalVelocity * deltaTime);
            controller.Move(moveDelta);
            CurrentWorldVelocity = deltaTime > 0.0001f ? (moveDelta / deltaTime) : Vector3.zero;
        }

        IsMoving = false;
        IsFalling = false;

        if (StumbleProgress >= 1f)
        {
            IsStumbling = false;
            StumbleProgress = 0f;
            transform.rotation = stumbleTargetRot;
            currentSpeed = 0f;
            groundedTimer = 0.15f;
        }
    }

    public void SetTrappedSitting(bool trapped)
    {
        IsTrappedSitting = trapped;
        if (trapped)
        {
            IsStumbling = false;
            StumbleProgress = 0f;
            IsMoving = false;
            IsFalling = false;
            IsPivoting = false;
            IsPushing = false;
            IsClimbing = false;
            if (IsCrouching) AturStatusCrouch(false);
            ResetStatusSprint();
            currentSpeed = 0f;
            verticalVelocity = 0f;
        }
    }

    public void ForceFallingState(bool falling)
    {
        IsFalling = falling;
        if (falling)
        {
            IsTrappedSitting = false;
            IsStumbling = false;
            IsMoving = false;
            ResetStatusSprint();
            IsPivoting = false;
            IsPushing = false;
            IsCrouching = false;
            currentSpeed = 0f;
        }
        else
        {
            IsClimbing = false;
            IsBridgeLedgeClimb = false;
            ClimbProgress = 0f;
            climbTimer = 0f;
            IsTrappedSitting = false;
            IsStumbling = false;
            StumbleProgress = 0f;
            isDoomedChasmFall = false;
            chasmFallHorizontalVel = Vector3.zero;
            if (controller != null && !controller.enabled)
            {
                controller.enabled = true;
            }
            IsMoving = false;
            ResetStatusSprint();
            IsPivoting = false;
            currentSpeed = 0f;
            verticalVelocity = -2f;
            airTime = 0f;
            groundedTimer = 0.15f;
        }
    }

    private bool CekTanahDiBawah(Vector3 posisiObjek, float jarakCek)
    {
        // Di atas sungai Map 2 (dasar sungai 5m di bawah permukaan air):
        // Permukaan air (baseWaterY) menjadi batas referensi agar lompatan antar rakit kayu
        // TIDAK salah memicu animasi Falling (jurang) di tengah-tengah lompatan!
        Map2Environment.Map2WaterHeightfieldSim waterSim = Map2Environment.Map2WaterHeightfieldSim.Instance;
        if (waterSim != null
            && posisiObjek.x >= waterSim.minX && posisiObjek.x <= waterSim.maxX
            && posisiObjek.z >= waterSim.minZ && posisiObjek.z <= waterSim.maxZ)
        {
            if ((posisiObjek.y - waterSim.baseWaterY) <= jarakCek)
            {
                return true;
            }
        }

        Vector3 titikAwal = posisiObjek + Vector3.up * 0.2f;
        RaycastHit[] hits = Physics.RaycastAll(titikAwal, Vector3.down, jarakCek + 0.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (hit.collider != controller && hit.transform != transform &&
                (CurrentPushObject == null || hit.collider != CurrentPushObject.AmbilCollider()))
            {
                return true;
            }
        }
        return false;
    }
}