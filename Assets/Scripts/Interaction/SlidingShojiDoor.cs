using System.Collections;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class SlidingShojiDoor : MonoBehaviour
{
    public static SlidingShojiDoor ActiveInteractingDoor { get; private set; }

    [Header("Panel Pintu Geser")]
    public Transform leftDoorPanel;
    public Transform rightDoorPanel;

    [Header("Gagang Pintu (Otomatis dicari jika kosong)")]
    public Transform leftHandle;
    public Transform rightHandle;

    [Header("Arah & Jarak Geser (Local Space)")]
    public Vector3 leftSlideDirection = Vector3.left;
    public Vector3 rightSlideDirection = Vector3.right;
    public float slideDistance = 0.80f;

    [Header("Interaksi Tepat Di Depan Pintu (Tanpa Teleport Jauh)")]
    public Transform player;
    [Tooltip("Jarak maksimum tegak lurus dari pintu (harus tepat di depan / menempel pintu)")]
    public float maxForwardInteractDist = 0.92f;
    [Tooltip("Jarak maksimum geser samping dari tengah pintu")]
    public float maxLateralInteractDist = 0.72f;
    [Tooltip("Minimal dot-product arah hadap karakter ke pintu (0 = sejajar, 0.25 = menghadap pintu)")]
    public float minFacingDot = 0.15f;
    public KeyCode interactKey = KeyCode.E;
    public bool allowMouseClick = true;

    [Header("Koreografi Realistis 2 Tahap (Raih Gagang -> Tarik -> Maju Dorong Penuh)")]
    [Tooltip("Jarak berdiri saat meraih gagang (disesuaikan panjang lengan Aru ~31cm)")]
    public float grabStandDistance = 0.25f;
    [Tooltip("Jarak berdiri saat maju ke ambang pintu untuk mendorong panel sampai penuh")]
    public float pushStepForwardDistance = -0.02f;
    [Tooltip("Seberapa jauh pintu terbuka saat tarikan tangan tahap 1 sebelum karakter maju (0..1)")]
    [Range(0.15f, 0.5f)]
    public float armReachOpenProgress = 0.28f;
    [Tooltip("Seberapa jauh pintu saat tangan mulai melepas dorongan akhir (sisanya meluncur mulus)")]
    [Range(0.45f, 0.85f)]
    public float pushReleaseProgress = 0.65f;

    public float alignWalkSpeed = 1.6f;
    public float reachDuration = 0.30f;
    public float initialPullDuration = 0.55f;
    public float stepAndPushDuration = 0.92f;
    public float releaseDuration = 0.28f;
    public float handBackOffsetFromPanel = 0.025f;
    public float handHeightOffset = 0.0f;

    [Header("UI Prompt Interaksi (Pure Fade In Lambat ala Little Nightmares)")]
    public CanvasGroup promptCanvasGroup;
    public RectTransform promptRect;
    public float promptFadeInDuration = 1.35f;
    public float promptFadeOutDuration = 0.45f;

    [Header("Audio Pintu Geser Kayu")]
    public AudioSource doorAudioSource;
    public AudioClip doorSlideClip;
    [Range(0f, 1f)] public float doorSlideVolume = 0.78f;
    public float doorSlidePitch = 0.96f;

    // ===== DATA IK YANG DIBACA OLEH PlayerAnimation.cs =====
    public bool IsAnimatingHandInteraction { get; private set; }
    public bool IsCompletelyClosed => !isOpen && !IsAnimatingHandInteraction && currentProgress <= 0.001f;
    public float OpenProgress => currentProgress;
    public float HandIKWeight { get; private set; }
    public float FootIKWeight { get; private set; }
    public Vector3 LeftHandIKTarget { get; private set; }
    public Vector3 RightHandIKTarget { get; private set; }
    public Vector3 LeftFootIKTarget { get; private set; }
    public Vector3 RightFootIKTarget { get; private set; }
    public Quaternion LeftFootIKRot { get; private set; }
    public Quaternion RightFootIKRot { get; private set; }
    public Vector3 LookAtIKTarget { get; private set; }
    public float TorsoLeanAngle { get; private set; }
    public float BodyDipOffset { get; private set; }
    public Vector3 DoorFacingDirection { get; private set; }

    private Vector3 leftClosedPos;
    private Vector3 rightClosedPos;
    private bool isOpen = false;
    private float currentProgress = 0f;

    private PlayerMovement playerMovement;
    private CharacterController playerController;
    private Animator playerAnimator;
    private Vector3 leftFootWorldPlanted;
    private Vector3 rightFootWorldPlanted;
    private float footFloorY;
    private float cachedFootHeightOffset = 0.08f;
    private float promptBlend = 0f;
    private bool hudPromptShown = false;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        if (leftDoorPanel != null) leftClosedPos = leftDoorPanel.localPosition;
        if (rightDoorPanel != null) rightClosedPos = rightDoorPanel.localPosition;

        AutoFindHandles();

        if (promptCanvasGroup != null)
        {
            promptCanvasGroup.alpha = 0f;
            if (promptRect == null) promptRect = promptCanvasGroup.GetComponent<RectTransform>();
        }
    }

    private void Start()
    {
        if (player == null)
        {
            GameObject pObj = GameObject.FindWithTag("Player");
            if (pObj != null) player = pObj.transform;
        }

        if (player != null)
        {
            playerMovement = player.GetComponent<PlayerMovement>();
            playerController = player.GetComponent<CharacterController>();
            playerAnimator = player.GetComponent<Animator>();
        }
    }

    private void OnDestroy()
    {
        if (ActiveInteractingDoor == this) ActiveInteractingDoor = null;
        if (hudPromptShown)
        {
            hudPromptShown = false;
            LastForest.HUDPromptsUI.Instance?.HidePrompt();
        }
    }

    private void AutoFindHandles()
    {
        if (leftHandle == null && leftDoorPanel != null)
            leftHandle = FindChildContaining(leftDoorPanel, "handle");
        if (rightHandle == null && rightDoorPanel != null)
            rightHandle = FindChildContaining(rightDoorPanel, "handle");
    }

    private static Transform FindChildContaining(Transform root, string keyword)
    {
        string lower = keyword.ToLowerInvariant();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.ToLowerInvariant().Contains(lower)) return t;
        }
        return null;
    }

    private void Update()
    {
        // Sekali pintu terbuka, tidak bisa ditutup lagi & prompt tidak muncul lagi
        bool canOpen = !isOpen && !IsAnimatingHandInteraction && IsPlayerRightInFrontOfDoor();

        if (canOpen)
        {
            if (IsInteractKeyPressed())
            {
                OpenDoorOnce();
                return;
            }
            else if (allowMouseClick && IsMouseClickedOnDoor())
            {
                OpenDoorOnce();
                return;
            }
        }

        // Pakai UI baru LastForest HUDPromptsUI ("Press (E) to Open") dengan fade-in halus saat Aru tepat di depan pintu!
        var hud = LastForest.HUDPromptsUI.Instance;
        if (hud != null)
        {
            // Sembunyikan UI lama (InteractionUI_Canvas) agar tidak tampil dobel
            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = 0f;
                if (promptCanvasGroup.gameObject.activeSelf)
                    promptCanvasGroup.gameObject.SetActive(false);
            }

            if (canOpen && !hudPromptShown)
            {
                hudPromptShown = true;
                hud.ShowPrompt("E", "to Open");
            }
            else if (!canOpen && hudPromptShown)
            {
                hudPromptShown = false;
                hud.HidePrompt();
            }
        }
        else if (promptCanvasGroup != null)
        {
            // Fallback jika scene tidak memiliki HUDPromptsUI
            float speed = canOpen
                ? (1f / Mathf.Max(0.1f, promptFadeInDuration))
                : (1f / Mathf.Max(0.1f, promptFadeOutDuration));
            promptBlend = Mathf.MoveTowards(promptBlend, canOpen ? 1f : 0f, Time.deltaTime * speed);

            float smoothAlpha = promptBlend * promptBlend * (3f - 2f * promptBlend);
            promptCanvasGroup.alpha = smoothAlpha;
        }
    }

    private bool IsPlayerRightInFrontOfDoor()
    {
        if (player == null) return false;

        Vector3 doorNormal = transform.forward;
        doorNormal.y = 0f;
        if (doorNormal.sqrMagnitude < 0.001f) return false;
        doorNormal.Normalize();

        Vector3 doorRight = transform.right;
        doorRight.y = 0f;
        doorRight.Normalize();

        Vector3 delta = player.position - transform.position;
        if (Mathf.Abs(delta.y) > 1.5f) return false;

        float forwardDist = Mathf.Abs(Vector3.Dot(delta, doorNormal));
        float lateralDist = Mathf.Abs(Vector3.Dot(delta, doorRight));

        if (forwardDist > maxForwardInteractDist || lateralDist > maxLateralInteractDist)
        {
            return false;
        }

        // Pastikan menghadap ke arah pintu (atau sangat menempel di depan pintu)
        float sideSign = (Vector3.Dot(delta, doorNormal) >= 0f) ? 1f : -1f;
        Vector3 toDoorDir = -doorNormal * sideSign;
        float facingDot = Vector3.Dot(player.forward, toDoorDir);
        return facingDot >= minFacingDot || forwardDist < 0.55f;
    }

    public void OpenDoorOnce()
    {
        if (isOpen || IsAnimatingHandInteraction) return;

        if (hudPromptShown)
        {
            hudPromptShown = false;
            LastForest.HUDPromptsUI.Instance?.TriggerPressFeedback(true);
        }

        if (player != null && playerMovement == null)
        {
            playerMovement = player.GetComponent<PlayerMovement>();
            playerController = player.GetComponent<CharacterController>();
            playerAnimator = player.GetComponent<Animator>();
        }

        if (player == null)
        {
            isOpen = true;
            currentProgress = 1f;
            ApplyDoorProgress(1f);
            return;
        }

        StartCoroutine(RealisticDoorOpenRoutine());
    }

    public void TriggerRealisticDoorToggle() => OpenDoorOnce();
    public void ToggleDoor() => OpenDoorOnce();

    private IEnumerator RealisticDoorOpenRoutine()
    {
        IsAnimatingHandInteraction = true;
        ActiveInteractingDoor = this;
        HandIKWeight = 0f;
        FootIKWeight = 0f;
        TorsoLeanAngle = 0f;
        BodyDipOffset = 0f;

        if (playerMovement != null)
        {
            playerMovement.ForceFallingState(false);
            playerMovement.enabled = false;
        }
        SetDoorCollisionIgnored(true);
        if (playerAnimator != null)
        {
            playerAnimator.SetBool("isMoving", false);
            playerAnimator.SetBool("isFalling", false);
            playerAnimator.SetBool("isCrouching", false);
            playerAnimator.SetBool("isPushing", false);
            playerAnimator.CrossFade("Idle_3", 0.08f);
        }

        Vector3 doorNormal = transform.forward;
        doorNormal.y = 0f;
        doorNormal.Normalize();

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        float sideSign = (Vector3.Dot(toPlayer, doorNormal) >= 0f) ? 1f : -1f;

        Vector3 facingDoorDir = -doorNormal * sideSign;
        DoorFacingDirection = facingDoorDir;
        Vector3 playerRightDir = Vector3.Cross(Vector3.up, facingDoorDir).normalized;

        // Pilih panel & gagang sesuai tangan kiri dan kanan karakter
        Transform pLeft = leftDoorPanel;
        Transform pRight = rightDoorPanel;
        Transform hLeft = leftHandle != null ? leftHandle : leftDoorPanel;
        Transform hRight = rightHandle != null ? rightHandle : rightDoorPanel;

        if (hLeft != null && hRight != null)
        {
            float dotL = Vector3.Dot(hLeft.position - transform.position, playerRightDir);
            float dotR = Vector3.Dot(hRight.position - transform.position, playerRightDir);
            if (dotL > dotR)
            {
                Transform tmpH = hLeft; hLeft = hRight; hRight = tmpH;
                Transform tmpP = pLeft; pLeft = pRight; pRight = tmpP;
            }
        }

        // Deteksi lantai di bawah karakter agar kaki selalu menapak rata di lantai kayu (tinggi engkel Idle Aru = 0.092m)
        footFloorY = SampleFloorY(player.position);
        cachedFootHeightOffset = 0.092f;

        Quaternion standRot = Quaternion.LookRotation(facingDoorDir, Vector3.up);
        Vector3 grabStandPos = new Vector3(
            transform.position.x + doorNormal.x * sideSign * grabStandDistance,
            player.position.y,
            transform.position.z + doorNormal.z * sideSign * grabStandDistance
        );

        // ================= TAHAP 0: LANGKAH SINGKAT MENDEKAT KE POSISI GAGANG =================
        float alignDist = Vector3.Distance(new Vector3(player.position.x, 0f, player.position.z), new Vector3(grabStandPos.x, 0f, grabStandPos.z));
        float alignDur = Mathf.Clamp(alignDist / Mathf.Max(0.5f, alignWalkSpeed), 0.10f, 0.38f);
        Vector3 startPos = player.position;
        Quaternion startRot = player.rotation;

        if (alignDist > 0.08f && playerAnimator != null)
        {
            playerAnimator.SetBool("isMoving", true);
        }

        float alignElapsed = 0f;
        while (alignElapsed < alignDur)
        {
            alignElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(alignElapsed / alignDur);
            float smooth = t * t * (3f - 2f * t);

            MovePlayerGrounded(Vector3.Lerp(startPos, grabStandPos, smooth));
            player.rotation = Quaternion.Slerp(startRot, standRot, smooth);
            yield return null;
        }

        MovePlayerGrounded(grabStandPos);
        player.rotation = standRot;
        if (playerAnimator != null)
        {
            playerAnimator.SetBool("isMoving", false);
            playerAnimator.CrossFade("Idle_3", 0.08f);
        }

        // Rekam posisi kedua kaki menapak di lantai kayu
        footFloorY = SampleFloorY(player.position);
        SetPlantedFeetAt(player.position, playerRightDir, standRot);

        // ================= TAHAP 1: RAIH KEDUA GAGANG BESI (KAKI MENAPAK KUAT) =================
        float reachElapsed = 0f;
        while (reachElapsed < reachDuration)
        {
            reachElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(reachElapsed / Mathf.Max(0.05f, reachDuration));
            float smooth = t * t * (3f - 2f * t);

            UpdateHandleTargets(hLeft, hRight, facingDoorDir);
            HandIKWeight = smooth;
            FootIKWeight = smooth;
            TorsoLeanAngle = Mathf.Lerp(0f, 5f, smooth);
            BodyDipOffset = Mathf.Lerp(0f, 0.015f, smooth);
            yield return null;
        }
        HandIKWeight = 1f;
        FootIKWeight = 1f;

        // ================= TAHAP 2: TARIK PINTU KE SAMPING SEMAMPU JANGKAUAN TANGAN =================
        PlayDoorSlideSound();

        float startProg = currentProgress;
        float midProg = Mathf.Max(startProg, armReachOpenProgress);
        float pullElapsed = 0f;
        while (pullElapsed < initialPullDuration)
        {
            pullElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(pullElapsed / Mathf.Max(0.05f, initialPullDuration));
            float smooth = t * t * (3f - 2f * t);

            currentProgress = Mathf.Lerp(startProg, midProg, smooth);
            ApplyDoorProgress(currentProgress);

            UpdateHandleTargets(hLeft, hRight, facingDoorDir);
            TorsoLeanAngle = Mathf.Lerp(5f, 8f, smooth);
            BodyDipOffset = Mathf.Lerp(0.015f, 0.03f, Mathf.Sin(t * Mathf.PI));
            yield return null;
        }

        currentProgress = midProg;
        ApplyDoorProgress(currentProgress);

        // ================= TAHAP 3: MAJU MELANGKAH KE PINTU & DORONG KEDUA PANEL SAMPAI FULL =================
        Vector3 pushEndPos = new Vector3(
            transform.position.x + doorNormal.x * sideSign * pushStepForwardDistance,
            player.position.y,
            transform.position.z + doorNormal.z * sideSign * pushStepForwardDistance
        );

        Vector3 leftFootStart = leftFootWorldPlanted;
        Vector3 rightFootStart = rightFootWorldPlanted;
        Vector3 leftFootEnd = new Vector3(pushEndPos.x, footFloorY + cachedFootHeightOffset, pushEndPos.z) - playerRightDir * 0.095f + facingDoorDir * 0.04f;
        Vector3 rightFootEnd = new Vector3(pushEndPos.x, footFloorY + cachedFootHeightOffset, pushEndPos.z) + playerRightDir * 0.095f - facingDoorDir * 0.03f;

        float stepPushElapsed = 0f;
        while (stepPushElapsed < stepAndPushDuration)
        {
            stepPushElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(stepPushElapsed / Mathf.Max(0.05f, stepAndPushDuration));

            float bodyMoveT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.72f, t));
            MovePlayerGrounded(Vector3.Lerp(grabStandPos, pushEndPos, bodyMoveT));
            player.rotation = standRot;

            float lStepT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.40f, t));
            float lArc = Mathf.Sin(lStepT * Mathf.PI) * 0.085f;
            LeftFootIKTarget = Vector3.Lerp(leftFootStart, leftFootEnd, lStepT) + Vector3.up * lArc;

            float rStepT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.72f, t));
            float rArc = Mathf.Sin(rStepT * Mathf.PI) * 0.085f;
            RightFootIKTarget = Vector3.Lerp(rightFootStart, rightFootEnd, rStepT) + Vector3.up * rArc;

            LeftFootIKRot = standRot;
            RightFootIKRot = standRot;

            float doorT = 1f - Mathf.Pow(1f - t, 1.85f);
            currentProgress = Mathf.Lerp(midProg, 1f, doorT);
            ApplyDoorProgress(currentProgress);

            float edgeBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.30f, t));
            UpdatePushPanelTargets(hLeft, hRight, pLeft, pRight, facingDoorDir, playerRightDir, edgeBlend);

            if (currentProgress > pushReleaseProgress)
            {
                float relT = Mathf.InverseLerp(pushReleaseProgress, 1.0f, currentProgress);
                HandIKWeight = Mathf.Lerp(1f, 0.25f, relT * relT);
            }
            else
            {
                HandIKWeight = 1f;
            }

            float effort = Mathf.Sin(Mathf.Clamp01(t / 0.75f) * Mathf.PI);
            TorsoLeanAngle = 6f + effort * 6f;
            BodyDipOffset = 0.015f + effort * 0.025f;

            yield return null;
        }

        leftFootWorldPlanted = leftFootEnd;
        rightFootWorldPlanted = rightFootEnd;
        currentProgress = 1f;
        isOpen = true;
        ApplyDoorProgress(1f);

        // ================= TAHAP 4: TURUNKAN TANGAN & KEMBALIKAN KONTROL =================
        float wStart = HandIKWeight;
        float fStart = FootIKWeight;
        float lStart = TorsoLeanAngle;
        float dStart = BodyDipOffset;
        float relElapsed = 0f;

        while (relElapsed < releaseDuration)
        {
            relElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(relElapsed / Mathf.Max(0.05f, releaseDuration));
            float smooth = t * t * (3f - 2f * t);

            HandIKWeight = Mathf.Lerp(wStart, 0f, smooth);
            FootIKWeight = Mathf.Lerp(fStart, 0f, smooth);
            TorsoLeanAngle = Mathf.Lerp(lStart, 0f, smooth);
            BodyDipOffset = Mathf.Lerp(dStart, 0f, smooth);
            yield return null;
        }

        SetDoorCollisionIgnored(false);
        HandIKWeight = 0f;
        FootIKWeight = 0f;
        TorsoLeanAngle = 0f;
        BodyDipOffset = 0f;
        IsAnimatingHandInteraction = false;
        if (ActiveInteractingDoor == this) ActiveInteractingDoor = null;

        if (playerMovement != null)
        {
            playerMovement.enabled = true;
        }
    }

    private void SetDoorCollisionIgnored(bool ignore)
    {
        if (playerController == null) return;
        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (c != null && c != playerController)
            {
                Physics.IgnoreCollision(playerController, c, ignore);
            }
        }
    }

    private void SetPlantedFeetAt(Vector3 rootPos, Vector3 playerRightDir, Quaternion rot)
    {
        leftFootWorldPlanted = new Vector3(rootPos.x, footFloorY + cachedFootHeightOffset, rootPos.z) - playerRightDir * 0.09f;
        rightFootWorldPlanted = new Vector3(rootPos.x, footFloorY + cachedFootHeightOffset, rootPos.z) + playerRightDir * 0.09f;
        LeftFootIKTarget = leftFootWorldPlanted;
        RightFootIKTarget = rightFootWorldPlanted;
        LeftFootIKRot = rot;
        RightFootIKRot = rot;
    }

    private float SampleFloorY(Vector3 pos)
    {
        RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 0.6f, Vector3.down, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = pos.y;
        float minDist = float.MaxValue;
        foreach (var h in hits)
        {
            if (h.collider == null || h.collider.isTrigger) continue;
            if (h.collider == playerController || h.transform == player) continue;
            if (h.distance < minDist)
            {
                minDist = h.distance;
                bestY = h.point.y;
            }
        }
        return bestY;
    }

    private void MovePlayerGrounded(Vector3 targetWorldPos)
    {
        if (player == null) return;
        Vector3 delta = targetWorldPos - player.position;
        delta.y = -0.05f; // jaga agar CharacterController tetap menapak lantai kayu
        if (playerController != null && playerController.enabled)
        {
            playerController.Move(delta);
        }
        else
        {
            delta.y = 0f;
            player.position += delta;
        }
    }

    private void ApplyDoorProgress(float prog)
    {
        if (leftDoorPanel != null)
        {
            Vector3 dir = leftSlideDirection.sqrMagnitude > 0.0001f ? leftSlideDirection.normalized : Vector3.left;
            leftDoorPanel.localPosition = leftClosedPos + dir * (slideDistance * prog);
        }
        if (rightDoorPanel != null)
        {
            Vector3 dir = rightSlideDirection.sqrMagnitude > 0.0001f ? rightSlideDirection.normalized : Vector3.right;
            rightDoorPanel.localPosition = rightClosedPos + dir * (slideDistance * prog);
        }
    }

    private void UpdateHandleTargets(Transform hLeft, Transform hRight, Vector3 facingDoorDir)
    {
        Vector3 awayFromDoor = -facingDoorDir;
        Vector3 fallbackCenter = new Vector3(transform.position.x, player.position.y + 1.02f, transform.position.z);

        LeftHandIKTarget = (hLeft != null)
            ? (hLeft.position + awayFromDoor * handBackOffsetFromPanel + Vector3.up * handHeightOffset)
            : fallbackCenter;

        RightHandIKTarget = (hRight != null)
            ? (hRight.position + awayFromDoor * handBackOffsetFromPanel + Vector3.up * handHeightOffset)
            : fallbackCenter;

        LookAtIKTarget = (LeftHandIKTarget + RightHandIKTarget) * 0.5f + Vector3.up * 0.06f;
    }

    private void UpdatePushPanelTargets(
        Transform hLeft, Transform hRight,
        Transform pLeft, Transform pRight,
        Vector3 facingDoorDir, Vector3 playerRightDir,
        float edgeBlend)
    {
        Vector3 awayFromDoor = -facingDoorDir;
        float handY = (hLeft != null ? hLeft.position.y : (player.position.y + 1.02f)) + handHeightOffset;

        // Tepi dalam panel pintu kayu berada ~0.12m lebih ke tengah dari Handle_Iron
        Vector3 leftHandlePos = (hLeft != null ? hLeft.position : transform.position) + awayFromDoor * handBackOffsetFromPanel;
        Vector3 rightHandlePos = (hRight != null ? hRight.position : transform.position) + awayFromDoor * handBackOffsetFromPanel;

        Vector3 leftInnerEdge = leftHandlePos + playerRightDir * 0.11f;
        Vector3 rightInnerEdge = rightHandlePos - playerRightDir * 0.11f;

        Vector3 leftGoal = Vector3.Lerp(leftHandlePos, leftInnerEdge, edgeBlend);
        Vector3 rightGoal = Vector3.Lerp(rightHandlePos, rightInnerEdge, edgeBlend);
        leftGoal.y = handY;
        rightGoal.y = handY;

        // Clamp lembut hanya terhadap jangkauan anatomis penuh bahu (0.44m per sisi dari tengah badan)
        Vector3 shoulderCenter = new Vector3(player.position.x, handY, player.position.z);
        LeftHandIKTarget = ClampArmReach(leftGoal, shoulderCenter, playerRightDir, -0.44f, -0.06f);
        RightHandIKTarget = ClampArmReach(rightGoal, shoulderCenter, playerRightDir, 0.06f, 0.44f);

        LookAtIKTarget = new Vector3(transform.position.x, handY + 0.10f, transform.position.z) + facingDoorDir * 0.6f;
    }

    private void PlayDoorSlideSound()
    {
        if (doorSlideClip == null) return;
        if (doorAudioSource == null)
        {
            doorAudioSource = GetComponent<AudioSource>();
            if (doorAudioSource == null)
            {
                doorAudioSource = gameObject.AddComponent<AudioSource>();
                doorAudioSource.playOnAwake = false;
                doorAudioSource.spatialBlend = 0.40f;
                doorAudioSource.minDistance = 3f;
                doorAudioSource.maxDistance = 18f;
            }
        }
        StartCoroutine(PlayDoorSlideSegmentRoutine(1.52f, 0.22f));
    }

    private IEnumerator PlayDoorSlideSegmentRoutine(float playDuration, float fadeOutDuration)
    {
        doorAudioSource.Stop();
        doorAudioSource.clip = doorSlideClip;
        doorAudioSource.pitch = doorSlidePitch;
        doorAudioSource.volume = doorSlideVolume;
        doorAudioSource.time = 0f;
        doorAudioSource.Play();

        float holdTime = Mathf.Max(0.05f, playDuration - fadeOutDuration);
        yield return new WaitForSeconds(holdTime);

        float elapsed = 0f;
        while (elapsed < fadeOutDuration && doorAudioSource != null && doorAudioSource.isPlaying)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.02f, fadeOutDuration));
            doorAudioSource.volume = Mathf.Lerp(doorSlideVolume, 0f, t);
            yield return null;
        }

        if (doorAudioSource != null)
        {
            doorAudioSource.Stop();
            doorAudioSource.volume = doorSlideVolume;
        }
    }

    private static Vector3 ClampArmReach(Vector3 worldPos, Vector3 shoulderCenter, Vector3 rightAxis, float minLat, float maxLat)
    {
        Vector3 diff = worldPos - shoulderCenter;
        float lat = Vector3.Dot(diff, rightAxis);
        float clampedLat = Mathf.Clamp(lat, minLat, maxLat);
        return worldPos + rightAxis * (clampedLat - lat);
    }

    private bool IsInteractKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (interactKey == KeyCode.E && Keyboard.current.eKey.wasPressedThisFrame) return true;
            if (System.Enum.TryParse(interactKey.ToString(), true, out Key inputKey))
            {
                var ctrl = Keyboard.current[inputKey];
                if (ctrl != null && ctrl.wasPressedThisFrame) return true;
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(interactKey)) return true;
#endif
        return false;
    }

    private bool IsMouseClickedOnDoor()
    {
        bool clicked = false;
        Vector2 screenPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            clicked = true;
            screenPos = Mouse.current.position.ReadValue();
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!clicked && Input.GetMouseButtonDown(0))
        {
            clicked = true;
            screenPos = Input.mousePosition;
        }
#endif
        if (!clicked || Camera.main == null) return false;

        Ray ray = Camera.main.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            return hit.transform == transform || hit.transform.IsChildOf(transform);
        }
        return false;
    }
}
