using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(Animator))]
public class HunterController : MonoBehaviour
{
    public enum StealthAlertState
    {
        Patrolling,
        PlayerHiddenBehindBox,
        ShootingCoverBox,
        SpottedPlayer,
        AboutToFire
    }

    [Header("Senjata Shotgun")]
    public ShotgunWeapon shotgun;
    public Transform shotgunAnchor;

    [Header("Target Pemain (Karakter Aru)")]
    public PlayerMovement playerAru;

    [Header("Gerakan & Patroli Hunter")]
    public bool enableAutoHunterAI = true;
    public float stalkWalkSpeed = 1.65f;
    public float chaseSpeed = 2.35f;
    public float turnSpeed = 4.2f;
    public float aimTurnSpeed = 2.6f; // Lebih lambat saat membidik agar Aru bisa mengelilingi / dodge!
    public float patrolRadius = 5.5f;

    [Header("Deteksi Stealth, Box & Tembakan Jarak Menengah-Jauh (Gaya Little Nightmares 2)")]
    public float detectionRange = 28f;
    public float shootRange = 22f;
    public float coverBoxShootRange = 20f;
    public float minComfortDistance = 5.5f;
    public float aimTrackDuration = 0.42f;       // Waktu mengangkat senjata & membidik dari jauh
    public float lockBeforeFireDuration = 0.32f; // Jeda kunci bidikan + bunyi kokang sebelum meletus (jendela kabur ke cover!)
    public float naturalAimInaccuracy = 0.28f;   // Sedikit sebaran alami agar terasa organik
    public float visionHalfAngle = 82f;
    public float hearingRadiusWhenRunning = 6.5f;
    public float boxSuspicionDistance = 10.5f;
    public float boxSuspicionDelay = 1.6f;

    [Header("Kontrol Manual Hunter (Matikan saat Aru dimainkan)")]
    public bool allowManualControls = false;

    public StealthAlertState CurrentStealthState { get; private set; } = StealthAlertState.Patrolling;
    public bool IsInDepartureCutscene { get; private set; } = false;
    public bool SudahSampaiTujuanPergi { get; private set; } = false;
    public bool SedangPatroliJalur { get; private set; } = false;
    public bool SedangMunculKePathway { get; private set; } = false;
    public bool SudahSampaiUjungJalur { get; private set; } = false;

    [Header("Patroli Jalur Pathway (Opsional — diisi otomatis oleh ZonaSpawnHunterJalur)")]
    public Transform[] jalurPatroliWaypoints;
    public bool patroliJalurBolakBalik = false;
    public bool hilangSetelahUjungJalur = false;
    public float kecepatanMunculKePathway = 4.8f;
    public float kecepatanPatroliJalur = 5.4f;
    public float kecepatanKejarTertinggalJalur = 6.9f;
    public float jarakMulaiKejarCepatJalur = 13.5f;
    public float jarakTembakOverrideJalur = -1f;
    public float jedaDiUjungJalur = 1.8f;

    private int patroliJalurIndex = 0;
    private int patroliJalurArah = 1;

    private Vector3 departureTargetPos;
    private float departureWalkSpeed = 2.65f;

    public void MulaiCutscenePergi(Vector3 tujuanWorld, float walkSpeed = 2.65f)
    {
        CancelShotLock();
        isAiming = false;
        aimTimer = 0f;
        sawPlayerMemoryTimer = 0f;
        boxSuspicionTimer = 0f;
        targetedCoverCrate = null;
        postShotRepositionTimer = 0f;
        SedangPatroliJalur = false;
        IsInDepartureCutscene = true;
        SudahSampaiTujuanPergi = false;
        departureTargetPos = tujuanWorld;
        departureWalkSpeed = Mathf.Max(0.8f, walkSpeed);
        CurrentStealthState = StealthAlertState.Patrolling;
    }

    public void BatalkanCutscenePergi()
    {
        IsInDepartureCutscene = false;
        SudahSampaiTujuanPergi = false;
    }

    public void MulaiPatroliJalur(
        Transform[] waypoints,
        Vector3 posisiSpawn,
        float walkSpeed = 5.4f,
        bool bolakBalik = false,
        bool hilangDiUjung = false,
        float jedaUjung = 1.8f,
        bool tungguMasukPathwayDulu = false,
        float emergeSpeed = 4.8f,
        float shootRangeJalur = -1f,
        float catchUpSpeed = 6.9f,
        float catchUpStartDist = 13.5f)
    {
        BatalkanCutscenePergi();
        CancelShotLock();
        isAiming = false;
        aimTimer = 0f;
        sawPlayerMemoryTimer = 0f;
        boxSuspicionTimer = 0f;
        targetedCoverCrate = null;
        postShotRepositionTimer = 0f;
        currentMoveSpeed = 0f;
        speedVel = 0f;
        patrolWaitTimer = 0f;

        if (shotgun != null) shotgun.ResetReadyState();

        transform.position = posisiSpawn;
        SnapToGroundImmediate();
        startPos = transform.position;

        jalurPatroliWaypoints = waypoints;
        patroliJalurBolakBalik = bolakBalik;
        hilangSetelahUjungJalur = hilangDiUjung;
        kecepatanPatroliJalur = Mathf.Max(1.0f, walkSpeed);
        kecepatanMunculKePathway = Mathf.Max(1.0f, emergeSpeed);
        kecepatanKejarTertinggalJalur = Mathf.Max(kecepatanPatroliJalur, catchUpSpeed);
        jarakMulaiKejarCepatJalur = Mathf.Max(4.0f, catchUpStartDist);
        jarakTembakOverrideJalur = shootRangeJalur;
        jedaDiUjungJalur = Mathf.Max(0f, jedaUjung);
        patroliJalurIndex = 0;
        patroliJalurArah = 1;
        SudahSampaiUjungJalur = false;
        SedangPatroliJalur = (waypoints != null && waypoints.Length > 0);
        SedangMunculKePathway = SedangPatroliJalur && tungguMasukPathwayDulu;
        CurrentStealthState = StealthAlertState.Patrolling;

        if (SedangPatroliJalur && waypoints[0] != null)
        {
            Vector3 toFirst = waypoints[0].position - transform.position;
            toFirst.y = 0f;
            if (toFirst.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(toFirst.normalized, Vector3.up);
                patrolScanForward = toFirst.normalized;
                prevYaw = transform.eulerAngles.y;
            }
        }
    }

    public void HentikanPatroliJalur()
    {
        SedangPatroliJalur = false;
        SedangMunculKePathway = false;
        SudahSampaiUjungJalur = false;
        jarakTembakOverrideJalur = -1f;
        jalurPatroliWaypoints = null;
    }

    private float GetEffectiveShootRange(bool isCoverBox)
    {
        if (SedangPatroliJalur && jarakTembakOverrideJalur > 0f)
        {
            return isCoverBox ? Mathf.Max(4f, jarakTembakOverrideJalur - 0.5f) : jarakTembakOverrideJalur;
        }
        return isCoverBox ? Mathf.Min(shootRange, coverBoxShootRange) : shootRange;
    }

    private float HitungKecepatanJalur()
    {
        float baseSpeed = kecepatanPatroliJalur;
        if (playerAru == null || kecepatanKejarTertinggalJalur <= baseSpeed) return baseSpeed;

        Vector3 toAru = playerAru.transform.position - transform.position;
        toAru.y = 0f;
        float dist = toAru.magnitude;
        if (dist <= jarakMulaiKejarCepatJalur) return baseSpeed;

        float t = Mathf.Clamp01((dist - jarakMulaiKejarCepatJalur) / 5.5f);
        return Mathf.Lerp(baseSpeed, kecepatanKejarTertinggalJalur, t);
    }

    private Animator animator;
    private int speedHash;
    private int aimingHash;
    private int shootTriggerHash;
    private int reloadTriggerHash;
    private int reloadingBoolHash;

    private Vector3 startPos;
    private Vector3 patrolTarget;
    private Vector3 patrolScanForward = Vector3.back;
    private float patrolScanSweepPhase = 0f;
    private int patrolSideDir = -1;
    private float patrolWaitTimer = 0f;
    private float aimTimer = 0f;
    private float postShotRepositionTimer = 0f;
    private Vector3 repositionDir;
    private bool isAiming = false;

    // Locked-aim telegraph state (so player can dodge!)
    private bool isShotLocked = false;
    private float shotLockTimer = 0f;
    private Vector3 lockedAimPoint;
    private bool lockedTargetIsBox = false;

    private float currentMoveSpeed = 0f;
    private float speedVel = 0f;

    private float sawPlayerMemoryTimer = 0f;
    private float boxSuspicionTimer = 0f;
    private WoodenCrateShatter targetedCoverCrate;

    private Transform spineBone;
    private Transform headBone;
    private Vector3 anchorBaseLocalPos;
    private Quaternion anchorBaseLocalRot;
    private bool anchorCaptured = false;
    private float aimBlend = 0f;
    private float reloadBlend = 0f;
    private float targetAimPitch = 0f;
    private float currentAimPitch = 0f;

    // Fisika pegas tubuh bagian atas (recoil & kemiringan inersia saat berbelok)
    private float bodyRecoilKick = 0f;
    private float bodyRecoilVel = 0f;
    private float turnLeanAngle = 0f;
    private float turnLeanVel = 0f;
    private float prevYaw = 0f;
    private float walkBobPhase = 0f;

    [Header("Audio Langkah Hunter (Real CC0 Clip)")]
    public AudioClip footstepClip;

    private AudioSource footAudio;
    private float stepTimer = 0f;

    private Transform currentTargetTransform;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        speedHash = Animator.StringToHash("MoveSpeed");
        aimingHash = Animator.StringToHash("IsAiming");
        shootTriggerHash = Animator.StringToHash("Shoot");
        reloadTriggerHash = Animator.StringToHash("Reload");
        reloadingBoolHash = Animator.StringToHash("IsReloading");
        startPos = transform.position;
        ComputePatrolScanForward();
        PickNewPatrolPoint();
        patrolWaitTimer = 1.6f;

        if (playerAru == null)
        {
            playerAru = FindFirstObjectByType<PlayerMovement>();
        }
        if (playerAru != null)
        {
            allowManualControls = false;
        }

        if (animator != null && animator.isHuman)
        {
            spineBone = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                     ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        }
        prevYaw = transform.eulerAngles.y;

        if (shotgunAnchor == null && shotgun != null)
        {
            shotgunAnchor = shotgun.transform.parent;
        }
        if (shotgunAnchor != null)
        {
            anchorBaseLocalPos = shotgunAnchor.localPosition;
            anchorBaseLocalRot = shotgunAnchor.localRotation;
            anchorCaptured = true;
        }

        SetupFootstepAudio();
    }

    private void OnEnable()
    {
        SnapToGround();
    }

    private void Update()
    {
        if (playerAru == null)
        {
            playerAru = FindFirstObjectByType<PlayerMovement>();
            if (playerAru != null) allowManualControls = false;
        }

        if (ReadFlashlightToggleInput() && shotgun != null)
        {
            shotgun.ToggleFlashlight();
        }

        Vector2 manualInput = allowManualControls ? ReadMoveInput() : Vector2.zero;
        bool manualShoot = allowManualControls && ReadShootInput();

        if (IsInDepartureCutscene)
        {
            CancelShotLock();
            isAiming = false;
            aimTimer = 0f;
            Vector3 toDest = departureTargetPos - transform.position;
            toDest.y = 0f;
            if (toDest.magnitude <= 1.25f)
            {
                SudahSampaiTujuanPergi = true;
                SmoothStop();
            }
            else
            {
                MoveInDirection(toDest.normalized, departureWalkSpeed);
            }
        }
        else if (SedangMunculKePathway && SedangPatroliJalur && jalurPatroliWaypoints != null && jalurPatroliWaypoints.Length > 0)
        {
            // Fase kemunculan dari balik pohon menuju WP_01 (pathway): fokus berjalan keluar & jangan menembak Aru selama kontrol Aru dikunci!
            CancelShotLock();
            isAiming = false;
            aimTimer = 0f;
            CurrentStealthState = StealthAlertState.Patrolling;
            UpdatePatroliJalur();
        }
        else if (manualInput.sqrMagnitude > 0.01f)
        {
            CancelShotLock();
            isAiming = false;
            aimTimer = 0f;
            bool sprint = ReadSprintInput();
            Vector3 dir = new Vector3(manualInput.x, 0f, manualInput.y).normalized;
            MoveInDirection(dir, sprint ? chaseSpeed : stalkWalkSpeed);
        }
        else if (manualShoot)
        {
            isAiming = true;
            SmoothStop();
            Vector3? aimPt = currentTargetTransform != null && currentTargetTransform.gameObject.activeInHierarchy
                ? GetTargetAimPoint(currentTargetTransform)
                : (Vector3?)null;
            TryFireShotgun(aimPt);
        }
        else if (enableAutoHunterAI)
        {
            if (playerAru != null) UpdateStealthHunterAI();
            else UpdateFallbackTargetAI();
        }
        else
        {
            SmoothStop();
        }

        if (animator != null)
        {
            // Kompensasi skala halus (tidak terlalu mengecilkan MoveSpeed pada Hunter skala ~3.9x agar langkah tetap cepat & garang!)
            float scaleNorm = Mathf.Lerp(1f, Mathf.Max(1f, transform.localScale.y), 0.35f);
            animator.SetFloat(speedHash, currentMoveSpeed / scaleNorm, 0.12f, Time.deltaTime);
            animator.SetBool(aimingHash, isAiming);
            animator.SetBool(reloadingBoolHash, shotgun != null && shotgun.IsReloading);
        }

        bool reloadingNow = shotgun != null && shotgun.IsReloading;
        float targetAimBlend = (isAiming && !reloadingNow) ? 1f : 0f;
        aimBlend = Mathf.MoveTowards(aimBlend, targetAimBlend, 4.0f * Time.deltaTime);
        reloadBlend = Mathf.MoveTowards(reloadBlend, reloadingNow ? 1f : 0f, 3.6f * Time.deltaTime);
        currentAimPitch = Mathf.Lerp(currentAimPitch, isAiming ? targetAimPitch : 0f, 8f * Time.deltaTime);

        // Fisika pegas teredam untuk hentakan recoil dada/bahu saat menembak
        float springAccel = -140f * bodyRecoilKick - 16f * bodyRecoilVel;
        bodyRecoilVel += springAccel * Time.deltaTime;
        bodyRecoilKick += bodyRecoilVel * Time.deltaTime;
        if (Mathf.Abs(bodyRecoilKick) < 0.001f && Mathf.Abs(bodyRecoilVel) < 0.005f)
        {
            bodyRecoilKick = 0f;
            bodyRecoilVel = 0f;
        }

        // Inersia kemiringan tubuh alami saat Hunter raksasa berbelok sambil berjalan
        float curYaw = transform.eulerAngles.y;
        float yawRate = Time.deltaTime > 0.0001f ? Mathf.DeltaAngle(prevYaw, curYaw) / Time.deltaTime : 0f;
        prevYaw = curYaw;
        float desiredLean = Mathf.Clamp(-yawRate * 0.045f * Mathf.Clamp01(currentMoveSpeed / Mathf.Max(0.1f, stalkWalkSpeed)), -7.5f, 7.5f);
        turnLeanAngle = Mathf.SmoothDamp(turnLeanAngle, desiredLean, ref turnLeanVel, 0.14f);

        UpdateFootstepsAndBob();
    }

    private void LateUpdate()
    {
        float shellBump = shotgun != null ? shotgun.ReloadShellBump : 0f;

        if (spineBone != null)
        {
            float recoilPitch = -12.5f * Mathf.Clamp(bodyRecoilKick, -0.25f, 1.3f);
            float recoilYaw = 4.0f * Mathf.Clamp(bodyRecoilKick, -0.25f, 1.3f);
            float reloadSpinePitch = (7.5f + shellBump * 2.2f) * reloadBlend;
            float breathePitch = Mathf.Sin(Time.time * 1.85f) * 1.1f;

            spineBone.localRotation *= Quaternion.Euler(recoilPitch + reloadSpinePitch + breathePitch, recoilYaw, turnLeanAngle);
        }

        if (headBone != null && (reloadBlend > 0.001f || Mathf.Abs(bodyRecoilKick) > 0.005f))
        {
            // Kepala & leher menunduk memperhatikan tangan saat memasukkan peluru reload + sentakan kepala halus saat recoil
            float headPitch = (15f + shellBump * 3.5f) * reloadBlend - 6.5f * Mathf.Clamp(bodyRecoilKick, -0.2f, 1.2f);
            float headYaw = -9f * reloadBlend;
            headBone.localRotation *= Quaternion.Euler(headPitch, headYaw, 0f);
        }

        if (anchorCaptured && shotgunAnchor != null)
        {
            float moveRatio = Mathf.Clamp01(currentMoveSpeed / Mathf.Max(0.1f, stalkWalkSpeed));
            float swayX = Mathf.Sin(walkBobPhase) * 0.016f * moveRatio * (1f - aimBlend * 0.7f) * (1f - reloadBlend);
            float swayY = Mathf.Abs(Mathf.Cos(walkBobPhase)) * -0.012f * moveRatio * (1f - aimBlend * 0.7f) * (1f - reloadBlend);
            float breatheY = Mathf.Sin(Time.time * 1.85f) * 0.004f;

            float patrolSweepYaw = (isAiming || reloadBlend > 0.1f) ? 0f : Mathf.Sin(Time.time * 1.15f) * 16f;

            float lowReadyPitch = Mathf.Lerp(10f, currentAimPitch, aimBlend);
            float lowReadyYaw = Mathf.Lerp(-6f + patrolSweepYaw, 0f, aimBlend);
            float lowReadyDrop = Mathf.Lerp(-0.03f, 0f, aimBlend);

            // Saat RELOAD: miringkan shotgun ke samping-bawah agar lubang peluru bawah terbuka & goyang tiap peluru masuk!
            float reloadPitch = Mathf.Lerp(lowReadyPitch, -10f - shellBump * 6.5f, reloadBlend);
            float reloadYaw = Mathf.Lerp(lowReadyYaw, -28f, reloadBlend);
            float reloadRoll = Mathf.Lerp(0f, 34f, reloadBlend);
            Vector3 reloadOffset = new Vector3(-0.04f, -0.085f + shellBump * 0.025f, 0.03f) * reloadBlend;

            shotgunAnchor.localPosition = anchorBaseLocalPos + new Vector3(swayX, swayY + breatheY + lowReadyDrop, 0f) + reloadOffset;
            shotgunAnchor.localRotation = anchorBaseLocalRot * Quaternion.Euler(reloadPitch, reloadYaw, reloadRoll);
        }
    }

    private void CancelShotLock()
    {
        isShotLocked = false;
        shotLockTimer = 0f;
    }

    private void UpdateStealthHunterAI()
    {
        // JIKA PELURU HABIS (SETELAH 3x TEMBAKAN) -> JEDA & JALANKAN ANIMASI RELOAD SHOTGUN!
        if (shotgun != null)
        {
            if (shotgun.NeedsReload)
            {
                CancelShotLock();
                shotgun.StartReload();
                if (animator != null) animator.SetTrigger(reloadTriggerHash);
            }
            if (shotgun.IsReloading)
            {
                isAiming = false;
                aimTimer = 0f;
                CurrentStealthState = StealthAlertState.Patrolling;
                if (SedangPatroliJalur && !SudahSampaiUjungJalur)
                {
                    // Sambil reload di layer atas, tetap melangkah menyusuri jalur agar tidak ketinggalan jauh di belakang!
                    UpdatePatroliJalur(0.82f);
                }
                else
                {
                    SmoothStop();
                }
                return;
            }
        }

        // JIKA BIDIKAN SUDAH TERKUNCI -> terus mengunci tepat ke Aru sehingga jika Aru TIDAK berlindung di balik box, PASTI KENA!
        if (isShotLocked)
        {
            isAiming = true;
            CurrentStealthState = StealthAlertState.AboutToFire;

            if (!lockedTargetIsBox && playerAru != null)
            {
                Vector3 liveAim = playerAru.transform.position + Vector3.up * (playerAru.IsCrouching ? 0.58f : 1.08f);
                lockedAimPoint = liveAim;
            }

            Vector3 toLocked = lockedAimPoint - transform.position;
            toLocked.y = 0f;
            if (SedangPatroliJalur && toLocked.magnitude > 3.5f)
            {
                // Saat di jalur pathway: tetap melangkah maju sambil membidik & menembak (tidak berhenti di tempat!)
                MoveInDirection(toLocked.normalized, HitungKecepatanJalur() * 0.82f);
            }
            else
            {
                SmoothStop();
                if (toLocked.sqrMagnitude > 0.001f)
                {
                    Quaternion rot = Quaternion.LookRotation(toLocked.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, rot, aimTurnSpeed * Time.deltaTime);
                }
            }

            UpdateAimPitchToward(lockedAimPoint);

            shotLockTimer -= Time.deltaTime;
            if (shotLockTimer <= 0f)
            {
                isShotLocked = false;
                ShootableTarget guaranteedAru = (!lockedTargetIsBox && playerAru != null) ? playerAru.GetComponent<ShootableTarget>() : null;
                if (TryFireShotgun(lockedAimPoint, guaranteedAru))
                {
                    aimTimer = 0f;
                    if (lockedTargetIsBox)
                    {
                        targetedCoverCrate = null;
                        boxSuspicionTimer = 0f;
                    }
                    // JANGAN ganti arah/berbalik setelah menembak! Tetap fokus menghadap & membidik Aru sambil memompa shotgun!
                    postShotRepositionTimer = 0f;
                    sawPlayerMemoryTimer = 6.0f;
                }
            }
            return;
        }

        ShootableTarget aruHealth = playerAru.GetComponent<ShootableTarget>();
        bool aruAlive = aruHealth == null || aruHealth.IsAlive;

        if (!aruAlive)
        {
            sawPlayerMemoryTimer = 0f;
            boxSuspicionTimer = 0f;
            targetedCoverCrate = null;
            CurrentStealthState = StealthAlertState.Patrolling;
            UpdatePatrol();
            return;
        }

        if (sawPlayerMemoryTimer > 0f) sawPlayerMemoryTimer -= Time.deltaTime;

        bool canSeeAru = CheckAruVisibility(out WoodenCrateShatter blockingCrate, out float distToAru);

        if (canSeeAru)
        {
            sawPlayerMemoryTimer = 6.0f;
            boxSuspicionTimer = 0f;
            targetedCoverCrate = null;
            CurrentStealthState = StealthAlertState.SpottedPlayer;
            EngageTargetTransform(playerAru.transform, isCoverBox: false);
            return;
        }

        if (blockingCrate != null && blockingCrate.gameObject.activeInHierarchy)
        {
            bool hunterKnowsAruHidThere = sawPlayerMemoryTimer > 0f;
            bool closeAndSuspicious = distToAru <= boxSuspicionDistance;

            if (hunterKnowsAruHidThere || closeAndSuspicious)
            {
                boxSuspicionTimer += Time.deltaTime * (hunterKnowsAruHidThere ? 1.5f : 0.85f);
            }
            else
            {
                boxSuspicionTimer = Mathf.MoveTowards(boxSuspicionTimer, 0f, Time.deltaTime * 0.6f);
            }

            if (hunterKnowsAruHidThere || boxSuspicionTimer >= boxSuspicionDelay)
            {
                targetedCoverCrate = blockingCrate;
                CurrentStealthState = StealthAlertState.ShootingCoverBox;
                EngageTargetTransform(blockingCrate.transform, isCoverBox: true);
                return;
            }
            else
            {
                CurrentStealthState = StealthAlertState.PlayerHiddenBehindBox;
                UpdatePatrol();
                return;
            }
        }

        if (targetedCoverCrate != null && targetedCoverCrate.gameObject.activeInHierarchy && sawPlayerMemoryTimer > 0f)
        {
            CurrentStealthState = StealthAlertState.ShootingCoverBox;
            EngageTargetTransform(targetedCoverCrate.transform, isCoverBox: true);
            return;
        }

        targetedCoverCrate = null;
        boxSuspicionTimer = Mathf.MoveTowards(boxSuspicionTimer, 0f, Time.deltaTime);
        CurrentStealthState = StealthAlertState.Patrolling;
        UpdatePatrol();
    }

    private bool CheckAruVisibility(out WoodenCrateShatter blockingCrate, out float distToAru)
    {
        blockingCrate = null;
        Vector3 aruPos = playerAru.transform.position;
        distToAru = Vector3.Distance(transform.position, aruPos);
        float effectiveDetectionRange = (SedangPatroliJalur && jarakTembakOverrideJalur > 0f)
            ? Mathf.Max(detectionRange, jarakTembakOverrideJalur + 6f)
            : detectionRange;
        if (distToAru > effectiveDetectionRange) return false;

        float scaleY = Mathf.Max(1f, transform.localScale.y);
        Vector3 eyePos = transform.position + Vector3.up * (1.42f * scaleY);
        float aruCheckHeight = playerAru.IsCrouching ? 0.58f : 1.48f;
        Vector3 aruTargetPoint = aruPos + Vector3.up * aruCheckHeight;

        Vector3 flatDir = aruPos - transform.position;
        flatDir.y = 0f;
        float angle = flatDir.sqrMagnitude > 0.001f ? Vector3.Angle(transform.forward, flatDir.normalized) : 0f;

        bool heardNearby = (playerAru.IsMoving && !playerAru.IsCrouching && distToAru <= hearingRadiusWhenRunning)
                        || (playerAru.IsSprinting && distToAru <= hearingRadiusWhenRunning * 1.4f);
        bool inVisionCone = angle <= visionHalfAngle || sawPlayerMemoryTimer > 0f;

        Vector3 rayDir = (aruTargetPoint - eyePos);
        float rayDist = rayDir.magnitude;
        int visMask = ~(1 << 2); // Abaikan pecahan kayu (layer Ignore Raycast)
        RaycastHit[] hits = Physics.RaycastAll(eyePos, rayDir.normalized, rayDist, visMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (hit.transform.IsChildOf(transform)) continue;

            WoodenCrateShatter crate = hit.collider.GetComponentInParent<WoodenCrateShatter>();
            if (crate != null)
            {
                blockingCrate = crate;
                return false;
            }

            if (hit.transform.IsChildOf(playerAru.transform))
            {
                return inVisionCone || heardNearby;
            }

            return false;
        }

        return inVisionCone || heardNearby;
    }

    private void EngageTargetTransform(Transform target, bool isCoverBox)
    {
        currentTargetTransform = target;
        Vector3 aimPoint = GetTargetAimPoint(target);
        if (!isCoverBox && playerAru != null && target == playerAru.transform)
        {
            aimPoint = target.position + Vector3.up * (playerAru.IsCrouching ? 0.62f : 1.10f);
        }

        Vector3 toTarget = aimPoint - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;

        if (postShotRepositionTimer > 0f)
        {
            postShotRepositionTimer -= Time.deltaTime;
            isAiming = false;
            MoveInDirection(repositionDir, stalkWalkSpeed * 0.85f);
            return;
        }

        float effectiveShootRange = GetEffectiveShootRange(isCoverBox);
        // Histeresis kecil (+2.5m) saat sudah mengangkat senjata supaya aimTimer tidak batal/reset hanya karena Aru lari 1-2 langkah!
        float activeShootThreshold = isAiming ? (effectiveShootRange + 2.5f) : effectiveShootRange;

        if (dist <= activeShootThreshold)
        {
            if (SedangPatroliJalur && shotgun != null && !shotgun.CanFire)
            {
                // Masih jeda kokang setelah menembak: terus melangkah maju agar tetap menempel di layar!
                isAiming = false;
                aimTimer = 0f;
                if (dist > 3.5f)
                    MoveInDirection(toTarget.normalized, HitungKecepatanJalur() * 0.88f);
                else
                    SmoothStop();
                return;
            }

            isAiming = true;
            UpdateAimPitchToward(aimPoint);

            if (SedangPatroliJalur && dist > 3.5f)
            {
                // Di jalur pathway: membidik & menembak sambil tetap berjalan maju tanpa berhenti!
                MoveInDirection(toTarget.normalized, HitungKecepatanJalur() * 0.85f);
            }
            else
            {
                SmoothStop();
                if (toTarget.sqrMagnitude > 0.001f)
                {
                    Quaternion lookRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, aimTurnSpeed * Time.deltaTime);
                }
            }

            float angleToTarget = Vector3.Angle(transform.forward, toTarget.normalized);
            if (angleToTarget < 24f && shotgun != null && shotgun.CanFire)
            {
                aimTimer += Time.deltaTime;
                if (aimTimer >= aimTrackDuration)
                {
                    isShotLocked = true;
                    shotLockTimer = lockBeforeFireDuration;
                    lockedTargetIsBox = isCoverBox;

                    if (!isCoverBox && naturalAimInaccuracy > 0.001f)
                    {
                        Vector2 jitter = Random.insideUnitCircle * naturalAimInaccuracy;
                        lockedAimPoint = aimPoint + new Vector3(jitter.x, Random.Range(-0.05f, 0.05f), jitter.y);
                    }
                    else
                    {
                        lockedAimPoint = aimPoint;
                    }

                    shotgun.PlayTelegraphWarning();
                    aimTimer = 0f;
                }
            }
        }
        else
        {
            isAiming = false;
            aimTimer = 0f;
            float approachSpeed = SedangPatroliJalur
                ? HitungKecepatanJalur()
                : ((!isCoverBox && dist > shootRange + 2.5f) ? chaseSpeed : stalkWalkSpeed);
            MoveInDirection(toTarget.normalized, approachSpeed);
        }
    }

    private void UpdateAimPitchToward(Vector3 aimPoint)
    {
        Vector3 muzzleApprox = shotgun != null && shotgun.muzzlePoint != null
            ? shotgun.muzzlePoint.position
            : transform.position + Vector3.up * (1.25f * transform.localScale.y);
        Vector3 flat = aimPoint - muzzleApprox;
        float dy = flat.y;
        flat.y = 0f;
        float horiz = Mathf.Max(0.8f, flat.magnitude);
        targetAimPitch = Mathf.Clamp(-Mathf.Atan2(dy, horiz) * Mathf.Rad2Deg, -16f, 28f);
    }

    private void UpdateFallbackTargetAI()
    {
        if (shotgun != null)
        {
            if (shotgun.NeedsReload)
            {
                shotgun.StartReload();
                if (animator != null) animator.SetTrigger(reloadTriggerHash);
            }
            if (shotgun.IsReloading)
            {
                SmoothStop();
                isAiming = false;
                aimTimer = 0f;
                return;
            }
        }

        currentTargetTransform = FindNearestAliveTarget();
        if (currentTargetTransform != null)
        {
            EngageTargetTransform(currentTargetTransform, currentTargetTransform.GetComponent<WoodenCrateShatter>() != null);
            return;
        }
        UpdatePatrol();
    }

    private void UpdatePatrol()
    {
        isAiming = false;
        aimTimer = 0f;

        // Mode 1: Patroli menyusuri jalur pathway (waypoints bergaris di Scene View)
        if (SedangPatroliJalur && jalurPatroliWaypoints != null && jalurPatroliWaypoints.Length > 0)
        {
            UpdatePatroliJalur();
            return;
        }

        // Mode 2: Patroli area standar (bolak-balik menyamping di sekitar startPos)
        if (patrolWaitTimer > 0f)
        {
            patrolWaitTimer -= Time.deltaTime;
            SmoothStop();

            // Gaya Little Nightmares 2: saat berhenti patroli, hadap ke area jalur/cover & sapu senter kiri-kanan!
            patrolScanSweepPhase += Time.deltaTime * 1.45f;
            float sweepYaw = Mathf.Sin(patrolScanSweepPhase) * 52f;
            Vector3 scanDir = Quaternion.Euler(0f, sweepYaw, 0f) * patrolScanForward;
            scanDir.y = 0f;
            if (scanDir.sqrMagnitude > 0.001f)
            {
                Quaternion scanRot = Quaternion.LookRotation(scanDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, scanRot, turnSpeed * 0.85f * Time.deltaTime);
            }
            return;
        }

        Vector3 toPatrol = patrolTarget - transform.position;
        toPatrol.y = 0f;
        if (toPatrol.magnitude < 0.85f)
        {
            patrolWaitTimer = Random.Range(2.0f, 3.2f);
            patrolScanSweepPhase = patrolSideDir < 0 ? -0.6f : 0.6f;
            PickNewPatrolPoint();
        }
        else
        {
            MoveInDirection(toPatrol.normalized, stalkWalkSpeed);
        }
    }

    private void UpdatePatroliJalur(float speedMultiplier = 1f)
    {
        // Jika sudah sampai ujung jalur satu-arah (tidak bolak-balik), tetap di ujung & sapu senter ke depan
        if (SudahSampaiUjungJalur)
        {
            SmoothStop();
            patrolScanSweepPhase += Time.deltaTime * 1.25f;
            float sweepYaw = Mathf.Sin(patrolScanSweepPhase) * 45f;
            Vector3 scanDir = Quaternion.Euler(0f, sweepYaw, 0f) * patrolScanForward;
            scanDir.y = 0f;
            if (scanDir.sqrMagnitude > 0.001f)
            {
                Quaternion scanRot = Quaternion.LookRotation(scanDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, scanRot, turnSpeed * 0.75f * Time.deltaTime);
            }
            return;
        }

        if (patrolWaitTimer > 0f)
        {
            patrolWaitTimer -= Time.deltaTime;
            SmoothStop();

            patrolScanSweepPhase += Time.deltaTime * 1.45f;
            float sweepYaw = Mathf.Sin(patrolScanSweepPhase) * 48f;
            Vector3 scanDir = Quaternion.Euler(0f, sweepYaw, 0f) * patrolScanForward;
            scanDir.y = 0f;
            if (scanDir.sqrMagnitude > 0.001f)
            {
                Quaternion scanRot = Quaternion.LookRotation(scanDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, scanRot, turnSpeed * 0.85f * Time.deltaTime);
            }
            return;
        }

        int count = jalurPatroliWaypoints.Length;
        patroliJalurIndex = Mathf.Clamp(patroliJalurIndex, 0, count - 1);

        // Lewati slot waypoint yang null secara aman
        int guard = 0;
        while (jalurPatroliWaypoints[patroliJalurIndex] == null && guard < count)
        {
            patroliJalurIndex = (patroliJalurIndex + 1) % count;
            guard++;
        }

        // Pada jalur satu arah, lewati waypoint yang sudah terlampaui saat mengejar Aru agar tidak balik ke belakang
        if (!SedangMunculKePathway && !patroliJalurBolakBalik && patroliJalurArah > 0)
        {
            while (patroliJalurIndex < count - 1)
            {
                Transform curWp = jalurPatroliWaypoints[patroliJalurIndex];
                Transform nxtWp = jalurPatroliWaypoints[patroliJalurIndex + 1];
                if (curWp == null || nxtWp == null) break;
                Vector3 seg = nxtWp.position - curWp.position;
                Vector3 rel = transform.position - curWp.position;
                seg.y = 0f;
                rel.y = 0f;
                if (Vector3.Dot(rel, seg) > 0f)
                    patroliJalurIndex++;
                else
                    break;
            }
        }

        Transform wp = jalurPatroliWaypoints[patroliJalurIndex];
        if (wp == null)
        {
            SmoothStop();
            return;
        }

        Vector3 toWp = wp.position - transform.position;
        toWp.y = 0f;
        float arriveDist = SedangMunculKePathway ? 1.35f : 1.15f;

        if (toWp.magnitude <= arriveDist)
        {
            // Begitu mencapai titik pertama di pathway -> kemunculan selesai, kontrol pemain langsung dibuka!
            if (SedangMunculKePathway && patroliJalurIndex == 0)
            {
                SedangMunculKePathway = false;
            }

            int nextIdx = patroliJalurIndex + patroliJalurArah;
            bool sampaiUjung = (nextIdx >= count || nextIdx < 0);

            if (sampaiUjung)
            {
                if (hilangSetelahUjungJalur && patroliJalurArah > 0)
                {
                    SudahSampaiUjungJalur = true;
                    SmoothStop();
                    gameObject.SetActive(false);
                    return;
                }

                if (patroliJalurBolakBalik && count > 1)
                {
                    patroliJalurArah = -patroliJalurArah;
                    patroliJalurIndex = Mathf.Clamp(patroliJalurIndex + patroliJalurArah, 0, count - 1);

                    if (jedaDiUjungJalur > 0.05f)
                    {
                        patrolWaitTimer = jedaDiUjungJalur;
                        patrolScanSweepPhase = 0f;
                        Vector3 fwd = transform.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude > 0.01f) patrolScanForward = fwd.normalized;
                    }
                }
                else
                {
                    // Mode satu-arah: selesai menyusuri pathway, berhenti di ujung sambil menyapu senter (tidak berbalik)
                    SudahSampaiUjungJalur = true;
                    patrolScanSweepPhase = 0f;
                    Vector3 fwd = transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude > 0.01f) patrolScanForward = fwd.normalized;
                    SmoothStop();
                }
            }
            else
            {
                // Titik tengah pathway: lanjut jalan mulus tanpa berhenti canggung!
                patroliJalurIndex = nextIdx;
            }
        }
        else
        {
            float spd = SedangMunculKePathway ? kecepatanMunculKePathway : HitungKecepatanJalur() * speedMultiplier;
            MoveInDirection(toWp.normalized, spd);
        }
    }

    private bool TryFireShotgun(Vector3? aimPoint, ShootableTarget guaranteedPlayer = null)
    {
        if (shotgun == null || !shotgun.CanFire) return false;
        bool fired = shotgun.Fire(aimPoint, transform, guaranteedPlayer);
        if (fired)
        {
            bodyRecoilKick = 1f;
            bodyRecoilVel = 3.5f;
            if (animator != null) animator.SetTrigger(shootTriggerHash);
        }
        return fired;
    }

    private void MoveInDirection(Vector3 dir, float targetSpeed)
    {
        if (dir.sqrMagnitude < 0.001f) return;

        Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
        float angleDiff = Quaternion.Angle(transform.rotation, targetRot);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);

        float turnSlowdown = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(angleDiff / 110f));
        float desiredSpeed = targetSpeed * turnSlowdown;

        currentMoveSpeed = Mathf.SmoothDamp(currentMoveSpeed, desiredSpeed, ref speedVel, 0.24f);
        transform.position += transform.forward * (currentMoveSpeed * Time.deltaTime);
        SnapToGround();
    }

    private void SnapToGroundImmediate()
    {
        Vector3 origin = transform.position + Vector3.up * 6.0f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 16.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<WoodenCrateShatter>() != null) continue;
            if (hits[i].normal.y < 0.45f) continue;
            if (hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }
        if (found)
        {
            Vector3 p = transform.position;
            p.y = bestY;
            transform.position = p;
        }
    }

    private void SnapToGround()
    {
        Vector3 origin = transform.position + Vector3.up * 3.0f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 7.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<WoodenCrateShatter>() != null) continue;
            if (hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }
        if (found)
        {
            Vector3 p = transform.position;
            p.y = Mathf.Lerp(p.y, bestY, Time.deltaTime > 0f ? Mathf.Clamp01(Time.deltaTime * 14f) : 1f);
            transform.position = p;
        }
    }

    private void SmoothStop()
    {
        currentMoveSpeed = Mathf.SmoothDamp(currentMoveSpeed, 0f, ref speedVel, 0.16f);
        if (currentMoveSpeed < 0.02f) currentMoveSpeed = 0f;
    }

    private void UpdateFootstepsAndBob()
    {
        if (currentMoveSpeed > 0.25f)
        {
            float stepFreq = Mathf.Lerp(3.4f, 6.4f, Mathf.Clamp01(currentMoveSpeed / chaseSpeed));
            walkBobPhase += Time.deltaTime * stepFreq;

            float stepInterval = Mathf.Lerp(0.60f, 0.40f, Mathf.Clamp01((currentMoveSpeed - stalkWalkSpeed) / Mathf.Max(0.1f, chaseSpeed - stalkWalkSpeed)));
            stepTimer += Time.deltaTime;
            if (stepTimer >= stepInterval)
            {
                stepTimer = 0f;
                if (footAudio != null && footstepClip != null)
                {
                    // Langkah kaki lebih berat untuk Hunter raksasa
                    footAudio.pitch = Random.Range(0.72f, 0.90f);
                    footAudio.PlayOneShot(footstepClip, Mathf.Lerp(0.24f, 0.42f, currentMoveSpeed / chaseSpeed));
                }
            }
        }
        else
        {
            stepTimer = 0.35f;
        }
    }

    private void ComputePatrolScanForward()
    {
        WoodenCrateShatter[] crates = FindObjectsByType<WoodenCrateShatter>(FindObjectsSortMode.None);
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (var c in crates)
        {
            if (c == null || !c.gameObject.activeInHierarchy) continue;
            float d = Vector3.Distance(startPos, c.transform.position);
            if (d <= 40f)
            {
                sum += c.transform.position;
                count++;
            }
        }

        if (count > 0)
        {
            Vector3 avgCrate = sum / count;
            Vector3 toClearing = avgCrate - startPos;
            toClearing.y = 0f;
            if (toClearing.sqrMagnitude > 0.25f)
            {
                patrolScanForward = toClearing.normalized;
                return;
            }
        }

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        patrolScanForward = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.back;
    }

    private void PickNewPatrolPoint()
    {
        // Patroli bolak-balik menyamping sejajar area cover (tidak pernah berjalan membelakangi jalur pemain ke hutan belakang)
        patrolSideDir = -patrolSideDir;
        Vector3 lateral = Vector3.Cross(Vector3.up, patrolScanForward).normalized;
        if (lateral.sqrMagnitude < 0.001f) lateral = Vector3.right;

        float lateralDist = Random.Range(patrolRadius * 0.55f, patrolRadius);
        float depthJitter = Random.Range(-1.0f, 1.0f);
        Vector3 candidate = startPos + lateral * (patrolSideDir * lateralDist) + patrolScanForward * depthJitter;
        candidate.y = startPos.y;
        patrolTarget = candidate;
    }

    private Vector3 GetTargetAimPoint(Transform target)
    {
        if (target == null) return transform.position + transform.forward * 4f + Vector3.up * 1f;
        Collider col = target.GetComponentInChildren<Collider>();
        if (col != null) return col.bounds.center;
        Renderer r = target.GetComponentInChildren<Renderer>();
        if (r != null) return r.bounds.center;
        return target.position + Vector3.up * 0.65f;
    }

    private Transform FindNearestAliveTarget()
    {
        Transform best = null;
        float bestDist = float.MaxValue;

        ShootableTarget[] allTargets = FindObjectsByType<ShootableTarget>(FindObjectsSortMode.None);
        foreach (var t in allTargets)
        {
            if (t == null || !t.IsAlive || !t.gameObject.activeInHierarchy) continue;
            if (t.transform.IsChildOf(transform)) continue;
            float d = Vector3.Distance(transform.position, t.transform.position);
            if (d < bestDist && d <= detectionRange)
            {
                bestDist = d;
                best = t.transform;
            }
        }

        WoodenCrateShatter[] crates = FindObjectsByType<WoodenCrateShatter>(FindObjectsSortMode.None);
        foreach (var c in crates)
        {
            if (c == null || !c.gameObject.activeInHierarchy) continue;
            float d = Vector3.Distance(transform.position, c.transform.position);
            if (d < bestDist && d <= detectionRange)
            {
                bestDist = d;
                best = c.transform;
            }
        }
        return best;
    }

    private void SetupFootstepAudio()
    {
        footAudio = GetComponent<AudioSource>();
        if (footAudio == null) footAudio = gameObject.AddComponent<AudioSource>();
        footAudio.spatialBlend = 0.65f;
        footAudio.minDistance = 4f;
        footAudio.maxDistance = 35f;
        footAudio.playOnAwake = false;

        if (footstepClip == null)
            footstepClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/hunter_boot_step");
    }

    private Vector2 ReadMoveInput()
    {
        Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) v.y += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) v.y -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) v.x += 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) v.x -= 1f;
        }
#endif
        return v;
    }

    private bool ReadSprintInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed) return true;
#endif
        return false;
    }

    private bool ReadShootInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) return true;
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
#endif
        return false;
    }

    private bool ReadFlashlightToggleInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame) return true;
#endif
        return false;
    }
}
