using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(PlayerMovement))]
public class AruCageInteractor : MonoBehaviour
{
    [Header("Interaksi Buka Kurungan")]
    public float interactRange = 2.45f;
    public float openAnimDuration = 1.40f;

    public bool IsOpeningCage { get; private set; } = false;
    public bool IsWalkingToCage { get; private set; } = false;
    public float CurrentAnimProgress { get; private set; } = 0f;

    private Animator animator;
    private PlayerMovement playerMovement;
    private AruRagdollDeath ragdollDeath;
    private ShootableTarget shootableTarget;
    private Collider activeIgnoredDoorCol;
    private CharacterController cachedCC;

    private Transform rightUpperArmBone;

    private CageDoorUnity nearestClosedCage;
    private CageDoorUnity activeCage;

    // Patokan telapak kaki alami Aru saat berdiri Idle_3 (sama persis dengan PlayerAnimation.cs)
    private bool idleFootDataCaptured = false;
    private Vector3 idleLeftFootLocal = new Vector3(-0.085f, 0.068f, 0f);
    private Vector3 idleRightFootLocal = new Vector3(0.085f, 0.068f, 0f);
    private Quaternion idleLeftFootLocalRot = Quaternion.identity;
    private Quaternion idleRightFootLocalRot = Quaternion.identity;

    // IK & Procedural Realistic Body Dynamics
    private float rightHandIKWeight = 0f;
    private float leftHandIKWeight = 0f;
    private float footIKWeight = 0f;
    private float torsoPitchAngle = 0f;
    private float torsoTwistAngle = 0f;
    private float hipDropAmount = 0f;

    private Vector3 leftHandTargetWorld;
    private Vector3 rightHandTargetWorld;
    private Vector3 lookTargetWorld;

    // Articulated 2-step Foot-IK (melangkah menyamping secara sadar untuk memberi jalan, BUKAN terdorong mundur!)
    private Vector3 leftFootWorldTarget;
    private Vector3 rightFootWorldTarget;
    private Quaternion leftFootWorldRot;
    private Quaternion rightFootWorldRot;
    private Vector3 leftKneeHintWorld;
    private Vector3 rightKneeHintWorld;
    private bool footTargetsReady = false;

    [Header("Audio Pintu Besi (Real CC0 Clips)")]
    public AudioClip latchClickClip;
    public AudioClip ironCreakClip;

    private AudioSource audioSource;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        playerMovement = GetComponent<PlayerMovement>();
        ragdollDeath = GetComponent<AruRagdollDeath>();
        shootableTarget = GetComponent<ShootableTarget>();
        cachedCC = GetComponent<CharacterController>();
        if (animator != null)
        {
            rightUpperArmBone = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        }
        SetupCageSounds();
    }

    private bool IsPlayerDeadOrRagdoll()
    {
        if (ragdollDeath == null) ragdollDeath = GetComponent<AruRagdollDeath>();
        if (shootableTarget == null) shootableTarget = GetComponent<ShootableTarget>();
        return (ragdollDeath != null && ragdollDeath.IsRagdollActive)
            || (shootableTarget != null && !shootableTarget.IsAlive);
    }

    public void CancelOpeningImmediately()
    {
        StopAllCoroutines();
        if (cachedCC == null) cachedCC = GetComponent<CharacterController>();
        RestoreDoorCollision(cachedCC, activeIgnoredDoorCol);
        activeIgnoredDoorCol = null;
        ResetInteractorState();
    }

    private void Update()
    {
        if (IsPlayerDeadOrRagdoll())
        {
            if (IsOpeningCage) CancelOpeningImmediately();
            else ResetInteractorState();
            return;
        }

        if (IsOpeningCage) return;

        nearestClosedCage = FindNearestClosedCage();

        if (nearestClosedCage != null && WasInteractKeyPressed())
        {
            StartCoroutine(OpenCageAnimationRoutine(nearestClosedCage));
        }
    }

    public void TriggerOpenCage(CageDoorUnity cage)
    {
        if (cage == null || cage.IsOpen || IsOpeningCage) return;
        StartCoroutine(OpenCageAnimationRoutine(cage));
    }

    private CageDoorUnity FindNearestClosedCage()
    {
        CageDoorUnity best = null;
        float bestDist = interactRange;

        foreach (var cage in FindObjectsByType<CageDoorUnity>(FindObjectsSortMode.None))
        {
            if (cage == null || cage.IsOpen) continue;
            Vector3 doorPos = cage.GetDoorInteractionPoint();
            float d = Vector3.Distance(transform.position, doorPos);
            if (d <= bestDist)
            {
                bestDist = d;
                best = cage;
            }
        }
        return best;
    }

    private IEnumerator OpenCageAnimationRoutine(CageDoorUnity cage)
    {
        IsOpeningCage = true;
        CurrentAnimProgress = 0f;
        activeCage = cage;

        // 1. Ambil alih kontrol gerak pemain secara bersih
        bool prevMoveEnabled = playerMovement != null && playerMovement.enabled;
        if (playerMovement != null)
        {
            playerMovement.enabled = false;
        }
        if (animator != null)
        {
            animator.SetFloat("Speed", 0f);
        }

        CharacterController cc = GetComponent<CharacterController>();
        Collider doorCol = cage.DoorCollider;

        // Abaikan tabrakan daun pintu berputar SEMENTARA selama animasi agar pintu tidak mendorong Aru
        if (cc != null && doorCol != null)
        {
            Physics.IgnoreCollision(cc, doorCol, true);
            activeIgnoredDoorCol = doorCol;
        }

        // 2. Hitung posisi berdiri & langkah MENYAMPING KE SISI GRENDEL (bukan mundur lurus seperti terdorong pintu!)
        Vector3 outward = cage.GetCageOutwardForward();
        Vector3 cageRight = Vector3.Cross(Vector3.up, outward).normalized;

        Vector3 lockWorldStart = cage.GetDoorInteractionPoint();
        Vector3 hingeWorld = cage.DoorPivot != null ? cage.DoorPivot.position : cage.transform.position;
        Vector3 lockFromHinge = lockWorldStart - hingeWorld;
        lockFromHinge.y = 0f;
        Vector3 lockSideDir = lockFromHinge.sqrMagnitude > 0.001f ? lockFromHinge.normalized : -cageRight;

        Vector3 lockFlat = new Vector3(lockWorldStart.x, transform.position.y, lockWorldStart.z);

        // Berdiri tepat di luar sisi grendel (0.44m dari pintu, sedikit ke sisi grendel agar bahu sejajar & pintu berayun melewati sisi kiri)
        Vector3 standPos = lockFlat + outward * 0.44f - lockSideDir * 0.02f;

        // Langkah 1 (midPullPos): Melangkah MENYAMPING ke kanan-belakang (+0.26m samping, hanya +0.14m belakang) sambil tetap menempel menarik pintu!
        Vector3 midPullPos = lockFlat + outward * 0.58f + lockSideDir * 0.28f;

        // Langkah 2 (stepEndPos): Selesai menepi rapi di sisi grendel (+0.54m samping, hanya +0.24m belakang) -> 100% tidak tampak terdorong!
        Vector3 stepEndPos = lockFlat + outward * 0.68f + lockSideDir * 0.54f;

        Quaternion faceDoorRot = Quaternion.LookRotation(-outward, Vector3.up);
        Quaternion midPullRot = Quaternion.LookRotation((-outward - lockSideDir * 0.25f).normalized, Vector3.up);

        Vector3 watchCageDir = cage.transform.position - stepEndPos;
        watchCageDir.y = 0f;
        Quaternion openedTurnRot = watchCageDir.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(watchCageDir.normalized, Vector3.up)
            : faceDoorRot;

        // =====================================================================
        // BEAT 0 (APPROACH WALK): Jika Aru belum tepat di standPos, BERJALANLAH dengan animasi kaki asli (NOL meluncur!)
        // =====================================================================
        Vector3 toStand = standPos - transform.position;
        toStand.y = 0f;
        if (toStand.magnitude > 0.10f)
        {
            IsWalkingToCage = true;
            float walkTimeout = 1.2f;
            float walkElapsed = 0f;
            while (walkElapsed < walkTimeout)
            {
                if (IsPlayerDeadOrRagdoll())
                {
                    RestoreDoorCollision(cc, doorCol);
                    activeIgnoredDoorCol = null;
                    ResetInteractorState();
                    yield break;
                }

                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                walkElapsed += dt;

                Vector3 diff = standPos - transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= 0.05f) break;

                if (animator != null)
                {
                    animator.ResetTrigger("Jump");
                    animator.SetBool("isMoving", true);
                    animator.SetBool("isCrouching", false);
                    animator.SetBool("isFalling", false);
                    animator.SetBool("isPushing", false);
                    animator.SetFloat("runSpeed", 0.72f);
                }

                Vector3 walkDir = diff / dist;
                Quaternion walkRot = Quaternion.LookRotation(walkDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, walkRot, dt * 12f);

                float step = Mathf.Min(dist, 2.35f * dt);
                MoveCharacterGrounded(cc, transform.position + walkDir * step);
                yield return null;
            }
            IsWalkingToCage = false;
        }

        // Masuk pose berdiri Idle_3 dengan bersih tepat di depan pintu
        if (animator != null)
        {
            animator.ResetTrigger("Jump");
            animator.SetBool("isMoving", false);
            animator.SetBool("isCrouching", false);
            animator.SetBool("isFalling", false);
            animator.SetBool("isPushing", false);
            animator.SetFloat("runSpeed", 1f);
            animator.Play("Idle_3", 0, 0f);
            animator.Update(0f);
        }

        // Gunakan posisi aktual saat berhenti agar tidak ada loncatan/geseran mendadak
        standPos = new Vector3(transform.position.x, transform.position.y, transform.position.z);
        Quaternion startRot = transform.rotation;

        bool doorOpened = false;
        bool latchPlayed = false;

        float duration = Mathf.Max(openAnimDuration, 1.35f);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (IsPlayerDeadOrRagdoll())
            {
                RestoreDoorCollision(cc, doorCol);
                activeIgnoredDoorCol = null;
                ResetInteractorState();
                yield break;
            }

            elapsed += Mathf.Min(Time.deltaTime, 0.05f);
            float p = Mathf.Clamp01(elapsed / duration);
            CurrentAnimProgress = p;

            if (animator != null)
            {
                animator.ResetTrigger("Jump");
                animator.SetBool("isMoving", false);
                animator.SetBool("isCrouching", false);
                animator.SetBool("isFalling", false);
                animator.SetBool("isPushing", false);
            }

            // Jejak telapak kaki awal, tengah, dan akhir menggunakan patokan kaki Idle_3 ASLI Aru
            float baseY = transform.position.y;
            Vector3 leftFootStart = new Vector3(standPos.x, baseY, standPos.z) + (faceDoorRot * idleLeftFootLocal);
            Vector3 rightFootStart = new Vector3(standPos.x, baseY, standPos.z) + (faceDoorRot * idleRightFootLocal);

            Vector3 rightFootMid = new Vector3(midPullPos.x, baseY, midPullPos.z) + (midPullRot * idleRightFootLocal);
            Vector3 leftFootEnd = new Vector3(stepEndPos.x, baseY, stepEndPos.z) + (openedTurnRot * idleLeftFootLocal);
            Vector3 rightFootEnd = new Vector3(stepEndPos.x, baseY, stepEndPos.z) + (openedTurnRot * idleRightFootLocal);

            Quaternion leftRotStart = faceDoorRot * idleLeftFootLocalRot;
            Quaternion rightRotStart = faceDoorRot * idleRightFootLocalRot;
            Quaternion rightRotMid = midPullRot * idleRightFootLocalRot;
            Quaternion leftRotEnd = openedTurnRot * idleLeftFootLocalRot;
            Quaternion rightRotEnd = openedTurnRot * idleRightFootLocalRot;

            // =====================================================================
            // BEAT 1 (0.00 - 0.18): Badan diam mantap, putar hadap grendel & tangan kanan MENEMPEL langsung di grendel!
            // BEAT 2 (0.18 - 0.34): Buka grendel (*KLAK!*) dengan kepala 100% stabil
            // BEAT 3 (0.34 - 0.78): Tarik pintu terbuka sambil 2 LANGKAH MENYAMPING sadar ke sisi kanan (tangan ikut memandu pintu!)
            // BEAT 4 (0.78 - 1.00): Badan 100% DIAM MANTAP di sisi kanan, lepas tangan lembut & tonton Fox/Elk kabur!
            // =====================================================================
            if (p < 0.18f)
            {
                float tAlign = Mathf.SmoothStep(0f, 1f, p / 0.18f);
                transform.rotation = Quaternion.Slerp(startRot, faceDoorRot, tAlign);
                MoveCharacterGrounded(cc, standPos);

                footIKWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.18f, p));
                leftFootWorldTarget = leftFootStart;
                rightFootWorldTarget = rightFootStart;
                leftFootWorldRot = leftRotStart;
                rightFootWorldRot = rightRotStart;

                torsoPitchAngle = Mathf.Lerp(0f, 6f, tAlign);
                torsoTwistAngle = Mathf.Lerp(0f, -4f, tAlign);
                hipDropAmount = Mathf.Lerp(0f, 0.012f, tAlign);
            }
            else if (p < 0.34f)
            {
                MoveCharacterGrounded(cc, standPos);
                transform.rotation = faceDoorRot;

                footIKWeight = 1f;
                leftFootWorldTarget = leftFootStart;
                rightFootWorldTarget = rightFootStart;
                leftFootWorldRot = leftRotStart;
                rightFootWorldRot = rightRotStart;

                torsoPitchAngle = 6f;
                torsoTwistAngle = -4f;
                hipDropAmount = 0.012f;

                if (!latchPlayed && p >= 0.24f)
                {
                    latchPlayed = true;
                    if (audioSource != null && latchClickClip != null)
                        audioSource.PlayOneShot(latchClickClip, 0.72f);
                }
            }
            else if (p < 0.78f)
            {
                // Fase menarik pintu terbuka sambil melangkah MENYAMPING (bukan mundur kaku seperti terdorong!)
                if (!doorOpened)
                {
                    doorOpened = true;
                    if (audioSource != null && ironCreakClip != null)
                        audioSource.PlayOneShot(ironCreakClip, 0.65f);
                    cage.SetDoorOpen(true);
                }

                float tPull = Mathf.InverseLerp(0.34f, 0.78f, p);

                // Langkah 1 (kaki kanan melangkah menyamping ke kanan) -> Langkah 2 (kaki kiri menyusul rapi)
                float step1 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.00f, 0.48f, tPull));
                float step2 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.46f, 0.96f, tPull));

                Vector3 desiredPos;
                Quaternion desiredRot;
                if (tPull < 0.48f)
                {
                    desiredPos = Vector3.Lerp(standPos, midPullPos, step1);
                    desiredRot = Quaternion.Slerp(faceDoorRot, midPullRot, step1);
                }
                else
                {
                    desiredPos = Vector3.Lerp(midPullPos, stepEndPos, step2);
                    desiredRot = Quaternion.Slerp(midPullRot, openedTurnRot, step2);
                }
                MoveCharacterGrounded(cc, desiredPos);
                transform.rotation = desiredRot;

                // KAKI KANAN: Langkah 1 menyamping kanan (+12cm angkat jelas), lalu mantap di stepEndPos
                float arcR1 = Mathf.Sin(step1 * Mathf.PI);
                float settleR = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.96f, tPull));
                float arcR2 = Mathf.Sin(settleR * Mathf.PI) * 0.055f;
                Vector3 rBase = Vector3.Lerp(rightFootStart, rightFootMid, step1);
                rightFootWorldTarget = Vector3.Lerp(rBase, rightFootEnd, settleR) + Vector3.up * (arcR1 * 0.12f + arcR2);
                Quaternion rRotBase = Quaternion.Slerp(rightRotStart, rightRotMid, step1);
                rightFootWorldRot = Quaternion.AngleAxis(arcR1 * 16f, transform.right) * Quaternion.Slerp(rRotBase, rightRotEnd, settleR);

                // KAKI KIRI: Menapak kokoh di Langkah 1, lalu terangkat jelas (+11.5cm) melangkah menyusul rapi di Langkah 2
                float arcL = Mathf.Sin(step2 * Mathf.PI);
                leftFootWorldTarget = Vector3.Lerp(leftFootStart, leftFootEnd, step2) + Vector3.up * (arcL * 0.115f);
                leftFootWorldRot = Quaternion.AngleAxis(arcL * 16f, transform.right) * Quaternion.Slerp(leftRotStart, leftRotEnd, step2);

                footIKWeight = 1f;

                // Dinamika torso HALUS & STABIL (kepala tenang tanpa goyang atas-bawah!)
                float pullEase = Mathf.SmoothStep(0f, 1f, tPull);
                float pullArc = Mathf.Sin(tPull * Mathf.PI);
                torsoPitchAngle = Mathf.Lerp(6f, 0f, pullEase);
                torsoTwistAngle = Mathf.Lerp(-4f, 14f, pullArc);
                hipDropAmount = Mathf.Lerp(0.012f, 0f, pullEase);
            }
            else
            {
                // BEAT 4 (0.78 - 1.00): Badan 100% DIAM MANTAP (NOL geser saat tangan turun!), IK melepas halus
                float tEnd = Mathf.InverseLerp(0.78f, 1.00f, p);
                float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, tEnd);

                MoveCharacterGrounded(cc, stepEndPos);
                transform.rotation = openedTurnRot;

                footIKWeight = fadeOut;
                leftFootWorldTarget = leftFootEnd;
                rightFootWorldTarget = rightFootEnd;
                leftFootWorldRot = leftRotEnd;
                rightFootWorldRot = rightRotEnd;

                torsoPitchAngle = 0f;
                torsoTwistAngle = Mathf.Lerp(0f, torsoTwistAngle, fadeOut);
                hipDropAmount = 0f;
            }

            leftKneeHintWorld = transform.position + Vector3.up * 0.42f + transform.forward * 0.45f - transform.right * 0.16f;
            rightKneeHintWorld = transform.position + Vector3.up * 0.42f + transform.forward * 0.45f + transform.right * 0.16f;
            footTargetsReady = true;

            // Tangan kanan tetap memandu pintu hingga hampir selesai melangkah (0.62 -> 0.78) agar tidak pernah meluncur dengan tangan turun!
            float reachIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.17f, p));
            float releaseOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.78f, p));
            rightHandIKWeight = reachIn * releaseOut;
            leftHandIKWeight = Mathf.Sin(Mathf.InverseLerp(0.28f, 0.76f, p) * Mathf.PI) * 0.22f;

            UpdateHandTargetsOnDoor(p);

            yield return null;
        }

        // Kembalikan tabrakan daun pintu secara aman setelah Aru berdiri mantap di sisi kanan kurungan
        RestoreDoorCollision(cc, doorCol);
        activeIgnoredDoorCol = null;
        ResetInteractorState();

        if (playerMovement != null && prevMoveEnabled && !IsPlayerDeadOrRagdoll())
        {
            playerMovement.enabled = true;
        }
    }

    private void MoveCharacterGrounded(CharacterController cc, Vector3 desiredPos)
    {
        if (cc != null && cc.enabled)
        {
            Vector3 delta = desiredPos - transform.position;
            delta.y = -3.5f * Time.deltaTime;
            cc.Move(delta);
        }
        else
        {
            transform.position = desiredPos;
        }
    }

    private static void RestoreDoorCollision(CharacterController cc, Collider doorCol)
    {
        if (cc != null && doorCol != null)
        {
            Physics.IgnoreCollision(cc, doorCol, false);
        }
    }

    private void ResetInteractorState()
    {
        rightHandIKWeight = 0f;
        leftHandIKWeight = 0f;
        footIKWeight = 0f;
        torsoPitchAngle = 0f;
        torsoTwistAngle = 0f;
        hipDropAmount = 0f;
        footTargetsReady = false;
        activeCage = null;
        IsWalkingToCage = false;
        IsOpeningCage = false;
        CurrentAnimProgress = 0f;
    }

    private void UpdateHandTargetsOnDoor(float progress)
    {
        if (activeCage == null) return;

        Vector3 lockPos = activeCage.GetDoorInteractionPoint();
        float latchLift = Mathf.Sin(Mathf.InverseLerp(0.18f, 0.34f, progress) * Mathf.PI) * 0.060f;

        Vector3 shoulderPos = rightUpperArmBone != null
            ? rightUpperArmBone.position
            : (transform.position + Vector3.up * 0.985f + transform.right * 0.135f + transform.forward * 0.06f);

        float gripY = Mathf.Clamp(lockPos.y + latchLift, transform.position.y + 0.80f, transform.position.y + 1.05f);
        Vector3 exactContactPoint = new Vector3(lockPos.x, gripY, lockPos.z);

        // AvatarIKGoal.RightHand = pergelangan tangan -> geser 0.060m ke arah bahu supaya telapak & jari pas menempel di permukaan besi!
        Vector3 shoulderToContact = exactContactPoint - shoulderPos;
        Vector3 dirToLock = shoulderToContact.sqrMagnitude > 0.0001f ? shoulderToContact.normalized : transform.forward;
        rightHandTargetWorld = exactContactPoint - dirToLock * 0.060f;

        leftHandTargetWorld = transform.position + Vector3.up * 0.72f - transform.right * 0.22f - transform.forward * 0.08f;

        // Pandangan mata stabil jauh ke dalam kurungan setinggi mata Aru (kepala 100% tenang, tidak goyang atas-bawah!)
        lookTargetWorld = new Vector3(activeCage.transform.position.x, transform.position.y + 1.02f, activeCage.transform.position.z);
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (animator == null) return;

        if (!idleFootDataCaptured && !IsOpeningCage)
        {
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            if (st.IsName("Idle_3") && !animator.IsInTransition(0))
            {
                Quaternion invRot = Quaternion.Inverse(transform.rotation);
                idleLeftFootLocal = invRot * (animator.GetIKPosition(AvatarIKGoal.LeftFoot) - transform.position);
                idleRightFootLocal = invRot * (animator.GetIKPosition(AvatarIKGoal.RightFoot) - transform.position);
                idleLeftFootLocalRot = invRot * animator.GetIKRotation(AvatarIKGoal.LeftFoot);
                idleRightFootLocalRot = invRot * animator.GetIKRotation(AvatarIKGoal.RightFoot);
                idleFootDataCaptured = true;
            }
        }

        if (!IsOpeningCage) return;

        if (hipDropAmount > 0.0005f)
        {
            animator.bodyPosition += Vector3.down * hipDropAmount;
        }
        if (Mathf.Abs(torsoPitchAngle) > 0.05f || Mathf.Abs(torsoTwistAngle) > 0.05f)
        {
            Quaternion pitchRot = Quaternion.AngleAxis(torsoPitchAngle, transform.right);
            Quaternion twistRot = Quaternion.AngleAxis(torsoTwistAngle, Vector3.up);
            animator.bodyRotation = twistRot * pitchRot * animator.bodyRotation;
        }

        if (footTargetsReady && footIKWeight > 0.001f)
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, footIKWeight);
            animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, footIKWeight * 0.90f);
            animator.SetIKPosition(AvatarIKGoal.LeftFoot, leftFootWorldTarget);
            animator.SetIKRotation(AvatarIKGoal.LeftFoot, leftFootWorldRot);

            animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, footIKWeight);
            animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, footIKWeight * 0.90f);
            animator.SetIKPosition(AvatarIKGoal.RightFoot, rightFootWorldTarget);
            animator.SetIKRotation(AvatarIKGoal.RightFoot, rightFootWorldRot);

            animator.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, footIKWeight * 0.70f);
            animator.SetIKHintPosition(AvatarIKHint.LeftKnee, leftKneeHintWorld);
            animator.SetIKHintPositionWeight(AvatarIKHint.RightKnee, footIKWeight * 0.70f);
            animator.SetIKHintPosition(AvatarIKHint.RightKnee, rightKneeHintWorld);
        }

        if (rightHandIKWeight > 0.001f)
        {
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, rightHandIKWeight);
            animator.SetIKPosition(AvatarIKGoal.RightHand, rightHandTargetWorld);
            Vector3 rightElbowHint = transform.position + Vector3.up * 0.86f + transform.right * 0.42f - transform.forward * 0.10f;
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, rightHandIKWeight * 0.75f);
            animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightElbowHint);
        }

        if (leftHandIKWeight > 0.001f)
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, leftHandIKWeight);
            animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandTargetWorld);
        }

        float lookWeight = Mathf.Max(rightHandIKWeight, footIKWeight) * 0.55f;
        if (lookWeight > 0.001f)
        {
            animator.SetLookAtWeight(lookWeight, 0.0f, 0.45f, 0.45f, 0.65f);
            animator.SetLookAtPosition(lookTargetWorld);
        }
    }

    private static bool WasInteractKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    private void SetupCageSounds()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0.4f;
        audioSource.playOnAwake = false;

        if (latchClickClip == null)
            latchClickClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_latch_open");
        if (ironCreakClip == null)
            ironCreakClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_iron_door_creak");
        if (ironCreakClip == null)
            ironCreakClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_metal_open");
    }
}
