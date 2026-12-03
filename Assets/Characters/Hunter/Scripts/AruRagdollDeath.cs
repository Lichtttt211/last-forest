using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Animator))]
public class AruRagdollDeath : MonoBehaviour
{
    [Header("Pengaturan Ragdoll Jatuh Bebas")]
    public float deathKnockbackImpulse = 3.2f;
    public float lieDeadDuration = 2.6f;
    public float fadeOutDuration = 1.15f;
    public float fadeInDuration = 1.05f;

    [Header("Status")]
    public bool IsRagdollActive { get; private set; } = false;
    public float CurrentFadeAlpha => fadeAlpha;
    public Transform RagdollFollowBone => hipsTransform != null ? hipsTransform : transform;

    private bool hasCustomRespawn;
    private Vector3 customRespawnPos;
    private Quaternion customRespawnRot = Quaternion.Euler(0f, 90f, 0f);

    public void SetCustomRespawnPoint(Vector3 pos, Quaternion rot)
    {
        hasCustomRespawn = true;
        customRespawnPos = pos;
        customRespawnRot = rot;
    }

    private Animator animator;
    private CharacterController charController;
    private PlayerMovement playerMovement;
    private PlayerAnimation playerAnimation;

    private Transform hipsTransform;
    private Rigidbody hipsRb;
    private Rigidbody chestRb;

    private readonly List<Rigidbody> ragdollBodies = new List<Rigidbody>();
    private readonly List<Collider> ragdollColliders = new List<Collider>();
    private bool ragdollBuilt = false;

    // Transisi hitam murni tanpa teks/UI (fade out saat mati -> fade in saat restart!)
    private static bool shouldFadeInOnRestart = false;
    private float fadeAlpha = 0f;
    private Texture2D blackTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticRestartFlag()
    {
        shouldFadeInOnRestart = false;
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        charController = GetComponent<CharacterController>();
        playerMovement = GetComponent<PlayerMovement>();
        playerAnimation = GetComponent<PlayerAnimation>();

        BuildHumanoidRagdoll();
        SetRagdollEnabled(false);

        blackTex = new Texture2D(1, 1);
        blackTex.SetPixel(0, 0, Color.black);
        blackTex.Apply();

        if (shouldFadeInOnRestart)
        {
            fadeAlpha = 1f;
        }
    }

    private void Start()
    {
        if (shouldFadeInOnRestart)
        {
            shouldFadeInOnRestart = false;
            string curScene = SceneManager.GetActiveScene().name;
            if (ZonaCheckpoint.TryGetActiveRespawn(curScene, out Vector3 cpPos, out Quaternion cpRot))
            {
                if (ZonaCheckpoint.CariTinggiTanahAman(cpPos, out float safeY))
                {
                    cpPos.y = safeY + 0.04f;
                }
                if (charController != null) charController.enabled = false;
                transform.position = cpPos;
                transform.rotation = cpRot;
                if (charController != null) charController.enabled = true;

                ZonaSpawnHunter zona = FindFirstObjectByType<ZonaSpawnHunter>();
                if (zona != null && playerMovement != null && cpPos.x >= zona.transform.position.x - 1.0f)
                {
                    zona.AktifkanHunterSekarang(playerMovement);
                }

                Camera cam = Camera.main;
                if (cam != null)
                {
                    CameraMove cm = cam.GetComponent<CameraMove>();
                    if (cm != null) cm.SnapToTargetImmediate();
                }
            }
            StartCoroutine(FadeInAfterRestartRoutine());
        }
    }

    private IEnumerator FadeInAfterRestartRoutine()
    {
        fadeAlpha = 1f;
        yield return new WaitForSeconds(0.12f);

        float ft = 0f;
        float dur = Mathf.Max(0.15f, fadeInDuration);
        while (ft < dur)
        {
            ft += Time.deltaTime;
            fadeAlpha = 1f - Mathf.SmoothStep(0f, 1f, ft / dur);
            yield return null;
        }
        fadeAlpha = 0f;
    }

    private void BuildHumanoidRagdoll()
    {
        if (ragdollBuilt || animator == null || !animator.isHuman) return;
        ragdollBuilt = true;

        hipsTransform = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);

        Transform lUpArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lLoArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);

        Transform rUpArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rLoArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        Transform lUpLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lLoLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform lFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);

        Transform rUpLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rLoLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform rFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        if (hipsTransform == null) return;

#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial ragdollMat = new PhysicsMaterial("AruRagdollMat")
        {
            dynamicFriction = 0.72f,
            staticFriction = 0.78f,
            bounciness = 0.04f,
            frictionCombine = PhysicsMaterialCombine.Average,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
#else
        PhysicMaterial ragdollMat = new PhysicMaterial("AruRagdollMat")
        {
            dynamicFriction = 0.72f,
            staticFriction = 0.78f,
            bounciness = 0.04f,
            frictionCombine = PhysicMaterialCombine.Average,
            bounceCombine = PhysicMaterialCombine.Minimum
        };
#endif

        // 1. Hips (Root Ragdoll)
        hipsRb = AddBoneBox(hipsTransform, null, new Vector3(0.24f, 0.16f, 0.18f), Vector3.zero, 12f, ragdollMat, 0f, 0f);

        // 2. Chest / Spine
        if (chest != null)
            chestRb = AddBoneBox(chest, hipsRb, new Vector3(0.26f, 0.24f, 0.18f), new Vector3(0f, 0.08f, 0f), 10f, ragdollMat, 28f, 22f);

        // 3. Head (Fox mask / hood)
        if (head != null)
            AddBoneSphere(head, chestRb != null ? chestRb : hipsRb, 0.17f, new Vector3(0f, 0.11f, 0.01f), 4.5f, ragdollMat, 35f, 30f);

        // 4. Arms
        Rigidbody upperParent = chestRb != null ? chestRb : hipsRb;
        Rigidbody lArmRb = AddLimbCapsule(lUpArm, lLoArm, upperParent, 0.065f, 2.2f, ragdollMat, 65f, 45f);
        AddLimbCapsule(lLoArm, lHand, lArmRb != null ? lArmRb : upperParent, 0.055f, 1.5f, ragdollMat, 55f, 25f);

        Rigidbody rArmRb = AddLimbCapsule(rUpArm, rLoArm, upperParent, 0.065f, 2.2f, ragdollMat, 65f, 45f);
        AddLimbCapsule(rLoArm, rHand, rArmRb != null ? rArmRb : upperParent, 0.055f, 1.5f, ragdollMat, 55f, 25f);

        // 5. Legs
        Rigidbody lLegRb = AddLimbCapsule(lUpLeg, lLoLeg, hipsRb, 0.078f, 4.2f, ragdollMat, 60f, 35f);
        AddLimbCapsule(lLoLeg, lFoot, lLegRb != null ? lLegRb : hipsRb, 0.065f, 3.0f, ragdollMat, 55f, 20f);

        Rigidbody rLegRb = AddLimbCapsule(rUpLeg, rLoLeg, hipsRb, 0.078f, 4.2f, ragdollMat, 60f, 35f);
        AddLimbCapsule(rLoLeg, rFoot, rLegRb != null ? rLegRb : hipsRb, 0.065f, 3.0f, ragdollMat, 55f, 20f);

        // Matikan tabrakan internal antar tulang ragdoll sendiri agar tidak jitter/bergetar saat jatuh bebas
        for (int i = 0; i < ragdollColliders.Count; i++)
        {
            for (int j = i + 1; j < ragdollColliders.Count; j++)
            {
                if (ragdollColliders[i] != null && ragdollColliders[j] != null)
                {
                    Physics.IgnoreCollision(ragdollColliders[i], ragdollColliders[j], true);
                }
            }
            if (charController != null && ragdollColliders[i] != null)
            {
                Physics.IgnoreCollision(charController, ragdollColliders[i], true);
            }
        }
    }

    private Rigidbody AddBoneBox(Transform bone, Rigidbody parentRb, Vector3 size, Vector3 localCenter, float mass,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial physMat,
#else
        PhysicMaterial physMat,
#endif
        float swingLimit, float twistLimit)
    {
        if (bone == null) return null;
        BoxCollider col = bone.gameObject.AddComponent<BoxCollider>();
        col.size = size;
        col.center = localCenter;
        col.sharedMaterial = physMat;
        ragdollColliders.Add(col);

        return SetupBoneBodyAndJoint(bone, parentRb, mass, swingLimit, twistLimit);
    }

    private Rigidbody AddBoneSphere(Transform bone, Rigidbody parentRb, float radius, Vector3 localCenter, float mass,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial physMat,
#else
        PhysicMaterial physMat,
#endif
        float swingLimit, float twistLimit)
    {
        if (bone == null) return null;
        SphereCollider col = bone.gameObject.AddComponent<SphereCollider>();
        col.radius = radius;
        col.center = localCenter;
        col.sharedMaterial = physMat;
        ragdollColliders.Add(col);

        return SetupBoneBodyAndJoint(bone, parentRb, mass, swingLimit, twistLimit);
    }

    private Rigidbody AddLimbCapsule(Transform bone, Transform childBone, Rigidbody parentRb, float radius, float mass,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial physMat,
#else
        PhysicMaterial physMat,
#endif
        float swingLimit, float twistLimit)
    {
        if (bone == null) return null;

        CapsuleCollider col = bone.gameObject.AddComponent<CapsuleCollider>();
        col.radius = radius;
        col.sharedMaterial = physMat;

        if (childBone != null)
        {
            Vector3 localToChild = bone.InverseTransformPoint(childBone.position);
            float dist = localToChild.magnitude;
            col.height = Mathf.Max(dist, radius * 2.1f);
            col.center = localToChild * 0.5f;

            // Pilih sumbu utama (X/Y/Z) yang paling sejajar dengan tulang
            float ax = Mathf.Abs(localToChild.x);
            float ay = Mathf.Abs(localToChild.y);
            float az = Mathf.Abs(localToChild.z);
            if (ax >= ay && ax >= az) col.direction = 0;
            else if (ay >= ax && ay >= az) col.direction = 1;
            else col.direction = 2;
        }
        else
        {
            col.height = 0.24f;
            col.center = new Vector3(0f, 0.12f, 0f);
            col.direction = 1;
        }

        ragdollColliders.Add(col);
        return SetupBoneBodyAndJoint(bone, parentRb, mass, swingLimit, twistLimit);
    }

    private Rigidbody SetupBoneBodyAndJoint(Transform bone, Rigidbody parentRb, float mass, float swingLimit, float twistLimit)
    {
        Rigidbody rb = bone.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 0.12f;
        rb.angularDamping = 0.65f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        ragdollBodies.Add(rb);

        if (parentRb != null)
        {
            CharacterJoint joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentRb;
            joint.anchor = Vector3.zero;
            joint.autoConfigureConnectedAnchor = true;
            joint.enableProjection = true;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 15f;
            joint.enablePreprocessing = false;

            SoftJointLimit lowTwist = new SoftJointLimit { limit = -twistLimit };
            SoftJointLimit highTwist = new SoftJointLimit { limit = twistLimit };
            SoftJointLimit swing1 = new SoftJointLimit { limit = swingLimit };
            SoftJointLimit swing2 = new SoftJointLimit { limit = swingLimit * 0.75f };
            joint.lowTwistLimit = lowTwist;
            joint.highTwistLimit = highTwist;
            joint.swing1Limit = swing1;
            joint.swing2Limit = swing2;
        }

        return rb;
    }

    private void SetRagdollEnabled(bool active)
    {
        foreach (var col in ragdollColliders)
        {
            if (col != null) col.enabled = active;
        }
        foreach (var rb in ragdollBodies)
        {
            if (rb == null) continue;
            if (!active && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = !active;
            rb.useGravity = active;
            rb.detectCollisions = active;
        }
    }

    public void TriggerRagdollDeath(Vector3 hitPoint, Vector3 hitDirection)
    {
        if (IsRagdollActive) return;
        IsRagdollActive = true;

        // 1. Batalkan animasi buka pintu kurungan (jika sedang berlangsung) & matikan kontrol gerak/animasi/CC!
        AruCageInteractor cageInteractor = GetComponent<AruCageInteractor>();
        if (cageInteractor != null) cageInteractor.CancelOpeningImmediately();
        if (playerMovement != null) playerMovement.enabled = false;
        if (playerAnimation != null) playerAnimation.enabled = false;
        if (animator != null) animator.enabled = false;
        if (charController != null) charController.enabled = false;

        // 2. Aktifkan fisika ragdoll jatuh bebas (free-fall!)
        SetRagdollEnabled(true);

        // 3. Beri hentakan tembakan shotgun natural ke dada & pinggul agar ambruk terbaring di lantai
        Vector3 flatDir = new Vector3(hitDirection.x, 0f, hitDirection.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = -transform.forward;
        flatDir.Normalize();

        Vector3 velocityKick = flatDir * deathKnockbackImpulse + Vector3.up * 0.65f;
        if (chestRb != null)
        {
            chestRb.AddForce(velocityKick * 1.15f, ForceMode.VelocityChange);
        }
        if (hipsRb != null)
        {
            hipsRb.AddForce(velocityKick * 0.75f, ForceMode.VelocityChange);
        }

        // 4. Mulai urutan terbaring mati -> layar gelap -> restart scene bersih!
        StartCoroutine(DeathAndRestartRoutine());
    }

    private IEnumerator DeathAndRestartRoutine()
    {
        // Urutan kematian asli: Aru ambruk ragdoll terbaring -> fade ke layar hitam murni -> respawn otomatis di checkpoint
        yield return new WaitForSeconds(lieDeadDuration);
        yield return ExecuteFadeAndRespawnRoutine(fadeOutDuration);
    }

    public void RestartFromCheckpointNow()
    {
        StopAllCoroutines();
        StartCoroutine(ExecuteFadeAndRespawnRoutine(fadeOutDuration * 0.65f));
    }

    private IEnumerator ExecuteFadeAndRespawnRoutine(float fadeOutSeconds)
    {
        // Fade out ke hitam murni sebelum restart/respawn
        float ft = 0f;
        float dur = Mathf.Max(0.15f, fadeOutSeconds);
        while (ft < dur)
        {
            ft += Time.unscaledDeltaTime;
            fadeAlpha = Mathf.SmoothStep(0f, 1f, ft / dur);
            yield return null;
        }
        fadeAlpha = 1f;
        yield return new WaitForSecondsRealtime(0.20f);

        bool isPersistentPlayer = gameObject.scene.name == "DontDestroyOnLoad";
        Camera activeCam = Camera.main;
        PathMoonlightFollow activeMoonlight = FindFirstObjectByType<PathMoonlightFollow>();

        if (!isPersistentPlayer)
        {
            shouldFadeInOnRestart = true;
        }

        // Reload scene agar Hunter & seluruh peti kayu yang hancur kembali utuh dari awal
        Scene active = SceneManager.GetActiveScene();
        AsyncOperation op = active.buildIndex >= 0
            ? SceneManager.LoadSceneAsync(active.buildIndex, LoadSceneMode.Single)
            : SceneManager.LoadSceneAsync(active.name, LoadSceneMode.Single);

        if (op != null)
        {
            while (!op.isDone)
            {
                yield return null;
            }
        }

        // Jika objek ini bukan DontDestroyOnLoad, coroutine akan berhenti otomatis karena objek hancur.
        // Jika objek ini DontDestroyOnLoad (transisi Map 1 -> Map 2), hidupkan kembali Aru dengan bersih & fade-in!
        yield return null;

        // Bersihkan kamera & lampu pengikut placeholder bawaan scene agar tidak dobel dengan DontDestroyOnLoad
        if (activeCam != null)
        {
            Camera[] sceneCams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sceneCams.Length; i++)
            {
                if (sceneCams[i] != null && sceneCams[i] != activeCam)
                {
                    Destroy(sceneCams[i].gameObject);
                }
            }
            activeCam.tag = "MainCamera";
        }
        if (activeMoonlight != null)
        {
            PathMoonlightFollow[] sceneLights = FindObjectsByType<PathMoonlightFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null && sceneLights[i] != activeMoonlight)
                {
                    Destroy(sceneLights[i].gameObject);
                }
            }
        }

        // 1. Matikan fisika ragdoll & kembalikan skeleton Aru ke pose berdiri bersih
        SetRagdollEnabled(false);

        // 2. Tentukan titik respawn (Prioritas 1: kotak ZonaCheckpoint -> 2: Map2_SpawnPoint)
        Vector3 respawnPos = transform.position;
        Quaternion respawnRot = Quaternion.Euler(0f, 90f, 0f);
        string activeSceneName = SceneManager.GetActiveScene().name;
        if (ZonaCheckpoint.TryResolveRespawn(activeSceneName, out Vector3 cpPos, out Quaternion cpRot))
        {
            respawnPos = cpPos;
            respawnRot = cpRot;
        }
        else
        {
            GameObject sp = GameObject.Find("Map2_SpawnPoint");
            if (sp != null)
            {
                respawnPos = sp.transform.position;
                respawnRot = sp.transform.rotation;
            }
        }

        // Pastikan titik respawn menapak tepat di tanah nyata (mengabaikan atap kurungan/peti!)
        if (ZonaCheckpoint.CariTinggiTanahAman(respawnPos, out float safeGroundY))
        {
            respawnPos.y = safeGroundY + 0.04f;
        }

        // 3. Pindahkan Aru & aktifkan kembali kontrol + animator + target hidup
        if (charController != null) charController.enabled = false;
        transform.position = respawnPos;
        transform.rotation = respawnRot;
        if (charController != null) charController.enabled = true;

        if (animator != null)
        {
            animator.enabled = true;
            animator.Rebind();
            animator.Update(0f);
            animator.SetBool("isMoving", false);
            animator.SetBool("isFalling", false);
            animator.SetBool("isCrouching", false);
            animator.CrossFade("Idle_3", 0.05f);
        }
        if (playerAnimation != null) playerAnimation.enabled = true;
        if (playerMovement != null)
        {
            playerMovement.enabled = true;
            playerMovement.ForceFallingState(false);
            playerMovement.ResetFluidPhysicsState();
        }

        ShootableTarget st = GetComponent<ShootableTarget>();
        if (st != null)
        {
            st.ResetTargetState();
        }

        // 4. Jika titik respawn berada sesudah ZonaSpawnHunter, aktifkan kembali Hunter di arena yang sudah reset
        ZonaSpawnHunter zona = FindFirstObjectByType<ZonaSpawnHunter>();
        if (zona != null && playerMovement != null && respawnPos.x >= zona.transform.position.x - 1.0f)
        {
            zona.AktifkanHunterSekarang(playerMovement);
        }

        // 5. Re-sinkron kamera & lampu pengikut
        if (activeCam != null)
        {
            CameraMove cm = activeCam.GetComponent<CameraMove>();
            if (cm != null)
            {
                cm.target = transform;
                cm.SnapToTargetImmediate();
            }
        }
        if (activeMoonlight != null)
        {
            activeMoonlight.target = transform;
            activeMoonlight.transform.position = transform.position + activeMoonlight.lightOffset;
            activeMoonlight.transform.LookAt(transform.position + activeMoonlight.lookOffset);
        }

        IsRagdollActive = false;
        shouldFadeInOnRestart = false;

        yield return new WaitForSecondsRealtime(0.15f);

        // 6. Fade in halus kembali ke terang!
        float inElapsed = 0f;
        float inDur = Mathf.Max(0.15f, fadeInDuration);
        while (inElapsed < inDur)
        {
            inElapsed += Time.unscaledDeltaTime;
            fadeAlpha = 1f - Mathf.SmoothStep(0f, 1f, inElapsed / inDur);
            yield return null;
        }
        fadeAlpha = 0f;
    }

    private void OnGUI()
    {
        if (fadeAlpha <= 0.005f || blackTex == null) return;

        GUI.depth = -1000;
        GUI.color = new Color(0f, 0f, 0f, fadeAlpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), blackTex);
        GUI.color = Color.white;
    }
}
