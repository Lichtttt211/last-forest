using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Animator))]
public class PrisonerNpcController : MonoBehaviour
{
    [Header("Referensi Kurungan")]
    public HangingCageDropAndBreak hangingCage;
    public string shatterTriggerParam = "CageShattered";

    [Header("Fisika Jatuh ke Lantai (Halus & Anti Tembus)")]
    public float fallbackGroundY = 0.0f;
    public float collapseSlideSpeed = 0.85f;
    public float slideFriction = 4.2f;

    [Header("Pengaturan Lari Kabur")]
    public float runSpeed = 3.8f;
    public float runAccelerationTime = 0.45f;
    public float turnSpeed = 4.2f;
    public float maxRunDistance = 18f;
    public Vector3 escapeDirection = new Vector3(0.75f, 0f, -0.65f);

    [Header("Animasi Opacity Fade Out (Menghilang di Ujung)")]
    public bool fadeOutAtEnd = true;
    public float fadeOutDuration = 1.6f;

    [Header("Audio NPC Berlari (Real CC0 Clip)")]
    public AudioClip footstepClip;
    [Range(0f, 1f)] public float runStepVolume = 0.52f;

    private enum NpcState { SittingInCage, FallingAndGettingUp, RunningAway }
    private NpcState state = NpcState.SittingInCage;

    private Animator animator;
    private AudioSource npcAudioSource;
    private float npcStepTimer = 0f;
    private int shatterTriggerHash;

    private Transform cageBody;
    private Vector3 localOffsetPos;
    private Quaternion localOffsetRot;
    private bool offsetCaptured = false;

    private float groundY;
    private float baseY;
    private float verticalVelocity = 0f;
    private bool hasLanded = false;
    private float smoothLift = 0f;
    private Vector3 horizontalSlideVel = Vector3.zero;
    private float currentRunSpeed = 0f;
    private float distanceRun = 0f;
    private Vector3 runDirNormalized;

    private Transform[] groundCheckBones;
    private float[] groundCheckRadii;

    // Fade-out URP
    private bool isFadingOut = false;
    private bool fadeFinished = false;
    private float fadeTimer = 0f;
    private Renderer[] npcRenderers;
    private readonly List<Material> fadeMaterials = new List<Material>();
    private readonly List<Color> baseColors = new List<Color>();

    public bool IsFadingOut => isFadingOut;
    public float CurrentOpacity { get; private set; } = 1f;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        shatterTriggerHash = Animator.StringToHash(shatterTriggerParam);

        if (hangingCage == null)
        {
            hangingCage = FindFirstObjectByType<HangingCageDropAndBreak>();
        }

        groundY = DetectGroundY(transform.position);
        baseY = transform.position.y;
        runDirNormalized = escapeDirection.sqrMagnitude > 0.001f
            ? new Vector3(escapeDirection.x, 0f, escapeDirection.z).normalized
            : new Vector3(0.75f, 0f, -0.65f).normalized;

        npcRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < npcRenderers.Length; i++)
        {
            if (npcRenderers[i] is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
        }
        CacheGroundCheckBones();
        SetupNpcAudio();
    }

    private void SetupNpcAudio()
    {
        npcAudioSource = GetComponent<AudioSource>();
        if (npcAudioSource == null) npcAudioSource = gameObject.AddComponent<AudioSource>();
        npcAudioSource.playOnAwake = false;
        npcAudioSource.spatialBlend = 0.65f;
        npcAudioSource.minDistance = 3f;
        npcAudioSource.maxDistance = 28f;

        if (footstepClip == null)
            footstepClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/hunter_boot_step");
    }

    private void CacheGroundCheckBones()
    {
        var namesAndRadii = new (string name, float radius)[]
        {
            ("mixamorig:Hips", 0.095f),
            ("mixamorig:Spine", 0.095f),
            ("mixamorig:Spine2", 0.095f),
            ("mixamorig:Head", 0.095f),
            ("mixamorig:LeftLeg", 0.05f),
            ("mixamorig:RightLeg", 0.05f),
            ("mixamorig:LeftFoot", 0.045f),
            ("mixamorig:RightFoot", 0.045f),
            ("mixamorig:LeftToeBase", 0.035f),
            ("mixamorig:RightToeBase", 0.035f),
            ("mixamorig:LeftHand", 0.04f),
            ("mixamorig:RightHand", 0.04f)
        };

        var all = GetComponentsInChildren<Transform>(true);
        var listT = new List<Transform>();
        var listR = new List<float>();
        float scale = Mathf.Max(0.1f, transform.lossyScale.y);

        foreach (var item in namesAndRadii)
        {
            foreach (var t in all)
            {
                if (t.name == item.name)
                {
                    listT.Add(t);
                    listR.Add(item.radius * scale);
                    break;
                }
            }
        }
        groundCheckBones = listT.ToArray();
        groundCheckRadii = listR.ToArray();
    }

    private void OnEnable()
    {
        if (hangingCage != null)
        {
            hangingCage.OnCageShattered += HandleCageShattered;
        }
    }

    private void OnDisable()
    {
        if (hangingCage != null)
        {
            hangingCage.OnCageShattered -= HandleCageShattered;
        }
    }

    private void Start()
    {
        TryCaptureCageOffset();
    }

    private void TryCaptureCageOffset()
    {
        if (offsetCaptured || hangingCage == null) return;
        cageBody = hangingCage.FallingCageBody;
        if (cageBody == null) return;

        localOffsetPos = cageBody.InverseTransformPoint(transform.position);
        localOffsetRot = Quaternion.Inverse(cageBody.rotation) * transform.rotation;
        offsetCaptured = true;
    }

    private void HandleCageShattered(Vector3 impactCenter, Vector3 fallVelocity)
    {
        if (state != NpcState.SittingInCage) return;

        state = NpcState.FallingAndGettingUp;
        groundY = DetectGroundY(transform.position);
        baseY = transform.position.y;
        hasLanded = baseY <= groundY + 0.005f;
        smoothLift = 0f;

        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        transform.rotation = Quaternion.LookRotation(flatForward.normalized, Vector3.up);

        verticalVelocity = Mathf.Clamp(fallVelocity.y * 0.4f, -3.5f, -0.8f);
        horizontalSlideVel = -transform.forward * collapseSlideSpeed;

        animator.SetTrigger(shatterTriggerHash);
    }

    private void Update()
    {
        if (fadeFinished) return;

        if (state == NpcState.SittingInCage)
        {
            if (!offsetCaptured) TryCaptureCageOffset();
            return;
        }

        if (state == NpcState.FallingAndGettingUp)
        {
            if (!hasLanded)
            {
                verticalVelocity += Physics.gravity.y * Time.deltaTime;
                baseY += verticalVelocity * Time.deltaTime;
                if (baseY <= groundY)
                {
                    baseY = groundY;
                    verticalVelocity = 0f;
                    hasLanded = true;
                    if (npcAudioSource != null && footstepClip != null)
                    {
                        npcAudioSource.pitch = 0.84f;
                        npcAudioSource.PlayOneShot(footstepClip, runStepVolume * 0.85f);
                    }
                }
            }

            Vector3 pos = transform.position;
            if (horizontalSlideVel.sqrMagnitude > 0.0001f)
            {
                pos += horizontalSlideVel * Time.deltaTime;
                horizontalSlideVel = Vector3.MoveTowards(horizontalSlideVel, Vector3.zero, slideFriction * Time.deltaTime);
            }
            pos.y = baseY;
            transform.position = pos;

            AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            bool enteringRun = cur.IsName("Running") || (animator.IsInTransition(0) && next.IsName("Running"));

            if (enteringRun)
            {
                currentRunSpeed = 0.6f;
                state = NpcState.RunningAway;
            }
        }
        else if (state == NpcState.RunningAway)
        {
            float fadeStartDist = maxRunDistance > 0f ? Mathf.Max(3f, maxRunDistance - 3.0f) : 15f;

            if (maxRunDistance <= 0f || distanceRun < maxRunDistance || isFadingOut)
            {
                float accel = runSpeed / Mathf.Max(0.1f, runAccelerationTime);
                currentRunSpeed = Mathf.MoveTowards(currentRunSpeed, runSpeed, accel * Time.deltaTime);

                Quaternion targetRot = Quaternion.LookRotation(runDirNormalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);

                Vector3 moveDir = transform.forward;
                moveDir.y = 0f;
                if (moveDir.sqrMagnitude > 0.001f) moveDir.Normalize();

                float step = currentRunSpeed * Time.deltaTime;
                Vector3 pos = transform.position + moveDir * step;
                float sampledGround = DetectGroundY(pos);
                groundY = sampledGround;
                baseY = Mathf.Lerp(baseY, groundY, 14f * Time.deltaTime);
                pos.y = baseY;
                transform.position = pos;
                distanceRun += step;

                if (npcAudioSource != null && footstepClip != null)
                {
                    npcStepTimer -= Time.deltaTime;
                    float fadeMult = isFadingOut ? CurrentOpacity : 1f;
                    if (npcStepTimer <= 0f && fadeMult > 0.05f)
                    {
                        npcAudioSource.pitch = Random.Range(1.10f, 1.28f);
                        npcAudioSource.PlayOneShot(footstepClip, runStepVolume * fadeMult);
                        npcStepTimer = 0.27f;
                    }
                }
            }

            if (fadeOutAtEnd && !isFadingOut && maxRunDistance > 0f && distanceRun >= fadeStartDist)
            {
                BeginOpacityFadeOut();
            }

            if (isFadingOut)
            {
                UpdateOpacityFadeOut();
            }
        }
    }

    private void BeginOpacityFadeOut()
    {
        isFadingOut = true;
        fadeTimer = 0f;
        fadeMaterials.Clear();
        baseColors.Clear();

        Shader fadeShader = Shader.Find("Custom/URP_AnimalFadeLit");
        if (npcRenderers == null || npcRenderers.Length == 0)
            npcRenderers = GetComponentsInChildren<Renderer>(true);

        foreach (Renderer r in npcRenderers)
        {
            if (r == null) continue;
            Material[] mats = r.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;

                Texture baseTex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap")
                                : (m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null);
                Color origColor = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor")
                                : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);

                if (fadeShader != null)
                {
                    Material fadeMat = new Material(fadeShader);
                    if (baseTex != null) fadeMat.SetTexture("_BaseMap", baseTex);
                    fadeMat.SetColor("_BaseColor", origColor);
                    mats[i] = fadeMat;
                    fadeMaterials.Add(fadeMat);
                    baseColors.Add(origColor);
                }
                else
                {
                    fadeMaterials.Add(m);
                    baseColors.Add(origColor);
                }
            }
            r.materials = mats;
        }
    }

    private void UpdateOpacityFadeOut()
    {
        fadeTimer += Time.deltaTime;
        float t = Mathf.Clamp01(fadeTimer / Mathf.Max(0.15f, fadeOutDuration));
        float alpha = 1f - Mathf.SmoothStep(0f, 1f, t);
        CurrentOpacity = alpha;

        for (int i = 0; i < fadeMaterials.Count; i++)
        {
            Material m = fadeMaterials[i];
            if (m == null) continue;
            Color c = baseColors[i];
            c.a *= alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        if (alpha < 0.45f && npcRenderers != null)
        {
            for (int i = 0; i < npcRenderers.Length; i++)
            {
                if (npcRenderers[i] != null) npcRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        if (t >= 1f)
        {
            fadeFinished = true;
            isFadingOut = false;
            CurrentOpacity = 0f;
            gameObject.SetActive(false);
        }
    }

    private void LateUpdate()
    {
        if (state == NpcState.SittingInCage && cageBody != null)
        {
            transform.position = cageBody.TransformPoint(localOffsetPos);
            transform.rotation = cageBody.rotation * localOffsetRot;
            return;
        }

        if ((state == NpcState.FallingAndGettingUp || state == NpcState.RunningAway) && groundCheckBones != null && groundCheckBones.Length > 0)
        {
            float lowestY = float.MaxValue;
            for (int i = 0; i < groundCheckBones.Length; i++)
            {
                if (groundCheckBones[i] == null) continue;
                float y = groundCheckBones[i].position.y - groundCheckRadii[i];
                if (y < lowestY) lowestY = y;
            }

            float targetLift = lowestY < groundY ? (groundY - lowestY) : 0f;
            smoothLift = targetLift > smoothLift
                ? targetLift
                : Mathf.Lerp(smoothLift, targetLift, 10f * Time.deltaTime);

            Vector3 p = transform.position;
            p.y = baseY + smoothLift;
            transform.position = p;
        }
    }

    private float DetectGroundY(Vector3 nearPos)
    {
        // Raycast ke bawah terlebih dahulu agar akurat mengikuti kontur tanah/terrain Map 2
        Vector3 rayOrigin = new Vector3(nearPos.x, nearPos.y + 4.5f, nearPos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        bool found = false;
        Transform cageRoot = hangingCage != null ? hangingCage.transform : null;
        Transform cageFall = hangingCage != null ? hangingCage.FallingCageBody : null;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (hits[i].normal.y < 0.45f) continue;

            Transform ht = col.transform;
            if (ht.IsChildOf(transform)) continue;
            if (cageRoot != null && ht.IsChildOf(cageRoot)) continue;
            if (cageFall != null && ht.IsChildOf(cageFall)) continue;
            if (col.GetComponentInParent<PlayerMovement>() != null) continue;
            if (col.GetComponentInParent<HunterController>() != null) continue;
            if (col.GetComponentInParent<WoodenCrateShatter>() != null) continue;

            // Ambil permukaan tanah tertinggi yang masih di bawah/sekitar karakter (hindari dahan/atap di atas)
            if (hits[i].point.y <= nearPos.y + 1.4f && hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }
        if (found) return bestY;

        GameObject groundPlate = GameObject.Find("Ground_Plate");
        if (groundPlate != null) return groundPlate.transform.position.y;

        GameObject plane = GameObject.Find("Plane");
        if (plane != null) return plane.transform.position.y;

        return fallbackGroundY;
    }
}
