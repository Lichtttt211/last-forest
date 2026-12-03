using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Animator))]
public class ElkDoorAnimation : MonoBehaviour
{
    [Header("Referensi Pintu")]
    public CageDoorUnity cageDoor;
    public string doorOpenParameter = "DoorOpen";
    public string runOutParameter = "RunOut";

    [Header("Pengaturan Lari Keluar Kandang")]
    [Tooltip("Jeda animasi Lying_Breathing_01 saat pintu mulai terbuka sebelum hewan berdiri & lari")]
    public float alertDuration = 0.65f;

    [Tooltip("Kecepatan lari hewan saat keluar kandang (meter/detik)")]
    public float runSpeed = 4.2f;

    [Tooltip("Kecepatan putar arah hewan menghadap pintu keluar")]
    public float turnSpeed = 5.0f;

    [Tooltip("Jarak lari sebelum mulai memudar menghilang di kejauhan")]
    public float maxRunDistance = 12f;

    [Header("Animasi Opacity Fade Out (Menghilang di Ujung)")]
    public bool fadeOutAtEnd = true;
    [Tooltip("Durasi animasi memudar transparan hingga hilang total (detik)")]
    public float fadeOutDuration = 1.6f;

    [Header("Audio Hewan Berlari (Real CC0 Clip)")]
    public AudioClip runningLoopClip;
    [Range(0f, 1f)] public float runAudioVolume = 0.80f;

    private Animator animator;
    private AudioSource runAudioSource;
    private bool isFoxAnimal = false;
    private float foxStepTimer = 0f;
    private int doorOpenHash;
    private int runOutHash;

    private float alertTimer = 0f;
    private float runAccelTimer = 0f;
    private bool waitingToRun = false;
    private bool hasStartedEscape = false;
    private bool hasExitedDoor = false;
    private float distanceRun = 0f;

    // Fade-out state (URP Transparent opacity dissolve)
    private bool isFadingOut = false;
    private float fadeTimer = 0f;
    private bool fadeFinished = false;
    private Renderer[] animalRenderers;
    private readonly List<Material> fadeMaterials = new List<Material>();
    private readonly List<Color> baseColors = new List<Color>();
    private readonly List<bool> usesBaseColorProp = new List<bool>();

    private Vector3 doorExitPoint;
    private Vector3 runDirection;

    public bool IsFadingOut => isFadingOut;
    public float CurrentOpacity { get; private set; } = 1f;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        doorOpenHash = Animator.StringToHash(doorOpenParameter);
        runOutHash = Animator.StringToHash(runOutParameter);

        if (cageDoor == null)
        {
            cageDoor = FindNearestCageDoor();
        }

        animalRenderers = GetComponentsInChildren<Renderer>(true);
        CalculateDoorExit();
        SetupRunAudio();
    }

    private void SetupRunAudio()
    {
        string lowerName = gameObject.name.ToLowerInvariant();
        isFoxAnimal = lowerName.Contains("fox") || lowerName.Contains("rubah");

        runAudioSource = GetComponent<AudioSource>();
        if (runAudioSource == null) runAudioSource = gameObject.AddComponent<AudioSource>();
        runAudioSource.playOnAwake = false;
        runAudioSource.spatialBlend = 0.65f;
        runAudioSource.minDistance = 4f;
        runAudioSource.maxDistance = 32f;
        runAudioSource.loop = !isFoxAnimal;

        if (runningLoopClip == null)
        {
            if (isFoxAnimal)
                runningLoopClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/hunter_boot_step");
            else
                runningLoopClip = Resources.Load<AudioClip>("Audio/Map2/Animals/deer_hooves_run");
        }
    }

    private CageDoorUnity FindNearestCageDoor()
    {
        CageDoorUnity[] all = FindObjectsByType<CageDoorUnity>(FindObjectsSortMode.None);
        CageDoorUnity best = null;
        float bestDistSqr = float.MaxValue;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null || !all[i].gameObject.activeInHierarchy) continue;
            float d = (all[i].transform.position - transform.position).sqrMagnitude;
            if (d < bestDistSqr)
            {
                bestDistSqr = d;
                best = all[i];
            }
        }
        return best;
    }

    private void CalculateDoorExit()
    {
        if (cageDoor != null)
        {
            Transform doorFrame = null;
            foreach (Transform t in cageDoor.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Door_Outer_Frame")
                {
                    doorFrame = t;
                    break;
                }
            }

            if (doorFrame != null)
            {
                Renderer r = doorFrame.GetComponent<Renderer>();
                Vector3 doorCenter = r != null ? r.bounds.center : doorFrame.position;
                Vector3 outward = (doorCenter - cageDoor.transform.position);
                outward.y = 0f;
                runDirection = outward.sqrMagnitude > 0.001f ? outward.normalized : Vector3.forward;
                float scaleMul = Mathf.Max(1f, cageDoor.transform.lossyScale.x);
                doorExitPoint = new Vector3(doorCenter.x, transform.position.y, doorCenter.z) + runDirection * (0.65f * scaleMul);
                return;
            }
        }

        runDirection = transform.forward;
        runDirection.y = 0f;
        if (runDirection.sqrMagnitude < 0.001f) runDirection = Vector3.forward;
        runDirection.Normalize();
        doorExitPoint = transform.position + runDirection * 1.4f;
    }

    private void OnEnable()
    {
        if (cageDoor != null)
        {
            cageDoor.OnDoorStateChanged += HandleDoorStateChanged;
        }
    }

    private void OnDisable()
    {
        if (cageDoor != null)
        {
            cageDoor.OnDoorStateChanged -= HandleDoorStateChanged;
        }
    }

    private void Start()
    {
        SnapToTerrain(immediate: true);
        if (cageDoor != null)
        {
            HandleDoorStateChanged(cageDoor.IsOpen);
        }
    }

    private void SnapToTerrain(bool immediate)
    {
        Vector3 origin = new Vector3(transform.position.x, transform.position.y + 2.2f, transform.position.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 6.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<CageDoorUnity>() != null) continue;
            if (c.GetComponentInParent<HangingCageDropAndBreak>() != null) continue;
            if (c.GetComponentInParent<WoodenCrateShatter>() != null) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<HunterController>() != null) continue;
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
            if (immediate)
            {
                // Saat Start di dalam kurungan: naikkan jika terpendam tanah, atau turunkan hanya jika melayang terlalu tinggi
                if (bestY > p.y || (p.y - bestY) > 0.45f)
                {
                    p.y = bestY;
                    transform.position = p;
                }
            }
            else
            {
                p.y = Mathf.Lerp(p.y, bestY, Mathf.Clamp01(Time.deltaTime * 16f));
                transform.position = p;
            }
        }
    }

    private void HandleDoorStateChanged(bool isOpen)
    {
        if (animator == null) return;

        if (isOpen)
        {
            animator.SetBool(doorOpenHash, true);
            if (!hasStartedEscape)
            {
                waitingToRun = true;
                alertTimer = 0f;
            }
        }
        else
        {
            if (!hasStartedEscape)
            {
                waitingToRun = false;
                alertTimer = 0f;
                animator.SetBool(doorOpenHash, false);
                animator.SetBool(runOutHash, false);
            }
        }
    }

    private void Update()
    {
        if (animator == null || fadeFinished) return;

        // Fase 1: Pintu mulai terbuka -> Lying_Breathing_01 sebentar lalu berdiri & lari
        if (waitingToRun && !hasStartedEscape)
        {
            alertTimer += Time.deltaTime;
            if (alertTimer >= alertDuration)
            {
                waitingToRun = false;
                hasStartedEscape = true;
                animator.SetBool(runOutHash, true);
            }
        }

        if (!hasStartedEscape) return;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo nextState = animator.GetNextAnimatorStateInfo(0);
        bool isStandingUp = state.IsName("Trans_Lying_to_Stand");
        bool isRunning = state.IsName("Run") || (animator.IsInTransition(0) && nextState.IsName("Run"));

        Vector3 moveDir;
        if (!hasExitedDoor)
        {
            Vector3 toExit = doorExitPoint - transform.position;
            toExit.y = 0f;
            if (toExit.magnitude < 0.35f)
            {
                hasExitedDoor = true;
                moveDir = runDirection;
            }
            else
            {
                moveDir = toExit.normalized;
            }
        }
        else
        {
            moveDir = runDirection;
        }

        if ((isStandingUp || isRunning) && moveDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
        }

        if (isRunning)
        {
            runAccelTimer += Time.deltaTime;
            float accelFactor = Mathf.SmoothStep(0.35f, 1f, Mathf.Clamp01(runAccelTimer / 0.38f));
            float fadeStartDist = (maxRunDistance > 0f) ? Mathf.Max(2.5f, maxRunDistance - 2.5f) : 12f;

            // Terus berlari mulus sampai selesai fade out (tidak berhenti canggung di ujung!)
            if (maxRunDistance <= 0f || distanceRun < maxRunDistance || isFadingOut)
            {
                float step = (runSpeed * accelFactor) * Time.deltaTime;
                transform.position += moveDir * step;
                distanceRun += step;
                SnapToTerrain(immediate: false);
            }

            UpdateRunningAudio(accelFactor);

            if (fadeOutAtEnd && !isFadingOut && maxRunDistance > 0f && distanceRun >= fadeStartDist)
            {
                BeginOpacityFadeOut();
            }
        }
        else if (runAudioSource != null && runAudioSource.isPlaying && runAudioSource.loop)
        {
            runAudioSource.Stop();
        }

        if (isFadingOut)
        {
            UpdateOpacityFadeOut();
        }
    }

    private void UpdateRunningAudio(float accelFactor)
    {
        if (runAudioSource == null || runningLoopClip == null) return;

        float fadeMult = isFadingOut ? CurrentOpacity : 1f;
        if (isFoxAnimal)
        {
            foxStepTimer -= Time.deltaTime;
            if (foxStepTimer <= 0f && fadeMult > 0.05f)
            {
                runAudioSource.pitch = Random.Range(1.42f, 1.62f);
                runAudioSource.PlayOneShot(runningLoopClip, runAudioVolume * 0.42f * fadeMult);
                foxStepTimer = 0.19f;
            }
        }
        else
        {
            if (!runAudioSource.isPlaying)
            {
                runAudioSource.clip = runningLoopClip;
                runAudioSource.loop = true;
                runAudioSource.Play();
            }
            runAudioSource.pitch = Mathf.Lerp(1.05f, 1.24f, accelFactor);
            runAudioSource.volume = runAudioVolume * Mathf.Lerp(0.55f, 1.0f, accelFactor) * fadeMult;
        }
    }

    private void BeginOpacityFadeOut()
    {
        isFadingOut = true;
        fadeTimer = 0f;
        fadeMaterials.Clear();
        baseColors.Clear();
        usesBaseColorProp.Clear();

        if (animalRenderers == null || animalRenderers.Length == 0)
        {
            animalRenderers = GetComponentsInChildren<Renderer>(true);
        }

        Shader fadeShader = Shader.Find("Custom/URP_AnimalFadeLit");

        foreach (Renderer r in animalRenderers)
        {
            if (r == null) continue;
            // Instansiasi material khusus hewan ini agar tidak mengubah aset material asli di project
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
                    usesBaseColorProp.Add(true);
                }
                else
                {
                    ConfigureMaterialForURPFade(m);
                    fadeMaterials.Add(m);
                    baseColors.Add(origColor);
                    usesBaseColorProp.Add(m.HasProperty("_BaseColor"));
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

            if (usesBaseColorProp[i])
                m.SetColor("_BaseColor", c);
            else if (m.HasProperty("_Color"))
                m.SetColor("_Color", c);
        }

        // Matikan bayangan saat tubuh sudah mulai sangat transparan agar tidak ada bayangan tertinggal di tanah
        if (alpha < 0.45f && animalRenderers != null)
        {
            for (int i = 0; i < animalRenderers.Length; i++)
            {
                if (animalRenderers[i] != null)
                {
                    animalRenderers[i].shadowCastingMode = ShadowCastingMode.Off;
                }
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

    private static void ConfigureMaterialForURPFade(Material mat)
    {
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_SrcBlendAlpha")) mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        if (mat.HasProperty("_DstBlendAlpha")) mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }
}
