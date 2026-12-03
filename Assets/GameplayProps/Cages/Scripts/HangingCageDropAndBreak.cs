using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class HangingCageDropAndBreak : MonoBehaviour
{
    [Header("Mekanik Lompat 3x di Atas Kurungan")]
    [Tooltip("Jumlah lompatan Aru di atas kurungan untuk mematahkan tali & memecahkan kurungan")]
    public int jumpsRequiredToBreak = 3;
    [Tooltip("Matikan tombol pintas agar kurungan hanya pecah jika dilompati Aru 3x")]
    public bool allowKeyDrop = false;
    public KeyCode dropKey = KeyCode.None;
    public bool showJumpProgressHUD = false;

    [Header("Bagian yang Tetap Nyantol di Atas")]
    [Tooltip("Cincin besi atas (Suspension_Ring) ikut tetap nyantol di simpul tali")]
    public bool keepRingWithRope = true;

    [Header("Ayunan Kurungan Sebelum Jatuh")]
    public bool enableIdleSway = true;
    public float swayAngle = 2.0f;
    public float swaySpeed = 1.6f;

    [Header("Fisika Jatuh")]
    public float cageFallMass = 95f;
    [Tooltip("Tambahan percepatan jatuh agar terasa berat meski jarak jatuh tidak terlalu tinggi")]
    public float extraFallGravity = 10f;

    [Header("Fisika Pecah & Menyebar di Lantai")]
    public float minSpreadSpeed = 2.6f;
    public float maxSpreadSpeed = 6.2f;
    public float topCollapseSpreadBoost = 1.35f;
    public float maxVerticalHop = 0.65f;
    public float tumbleTorque = 6.5f;
    [Range(0f, 0.4f)]
    public float ironBounciness = 0.14f;
    [Range(0.05f, 0.6f)]
    public float slidingFriction = 0.24f;

    [Header("Animasi Akhir Fade Out")]
    public bool enableFadeOut = true;
    public float delayBeforeFadeOut = 2.5f;
    public float fadeOutDuration = 2.0f;

    [Header("Optimasi Performa")]
    public bool shatterSmallBolts = true;

    private enum CageState { Hanging, Falling, Shattered, FadingOut, Finished }
    private CageState currentState = CageState.Hanging;

    private float swayTimer = 0f;
    private float ropeRecoilTimer = 0f;
    private bool ropeRecoiling = false;

    // Dinamika hentakan saat Aru melompat di atas kurungan (1/3, 2/3, 3/3 PECAH!)
    private int currentJumpHits = 0;
    private float impactJoltAmp = 0f;
    private float impactJoltPhase = 0f;
    private float verticalBounceOffset = 0f;
    private float verticalBounceVel = 0f;

    // Deteksi lompatan Aru pada atap kurungan gantung
    private PlayerMovement cachedPlayer;
    private CharacterController cachedPlayerCC;
    private bool playerWasAirborneAbove = false;
    private float playerAirborneTime = 0f;
    private float lastStompTime = -10f;

    private GameObject fallingCageBody;
    private GameObject hangingCollidersRoot;
    private BoxCollider hangingRoofCollider;
    private BoxCollider hangingBodyCollider;
    private Rigidbody cageRb;
    private BoxCollider cageFallCollider;
    private Vector3 lastFallVelocity;
    private Vector3 cageBodyBaseLocalPos;
    private float localRoofTopY = -0.32f;

    [Header("Audio Kurungan Gantung (Real CC0 Clips)")]
    public AudioClip metalClangClip;
    public AudioClip ropeCreakClip;
    public AudioClip ropeSnapClip;
    public AudioClip dropWhooshClip;
    public AudioClip cageCrashClip;
    public AudioClip metalScatterClip;

    private AudioSource audioSource;

    public Transform FallingCageBody => fallingCageBody != null ? fallingCageBody.transform : null;
    public int CurrentJumpHits => currentJumpHits;
    public bool IsHanging => currentState == CageState.Hanging;
    public bool IsShattered => currentState == CageState.Shattered || currentState == CageState.FadingOut || currentState == CageState.Finished;
    public float RoofWorldTopY => hangingRoofCollider != null ? hangingRoofCollider.bounds.max.y : (transform.position.y + localRoofTopY);

    public event Action<int, int> OnJumpHit;
    public event Action OnCageDropped;
    public event Action<Vector3, Vector3> OnCageShattered;

    private readonly List<FragmentPiece> fragments = new List<FragmentPiece>();

#if UNITY_6000_0_OR_NEWER
    private PhysicsMaterial ironPhysMat;
#else
    private PhysicMaterial ironPhysMat;
#endif

    private class FragmentPiece
    {
        public GameObject go;
        public Rigidbody rb;
        public BoxCollider col;
        public MeshRenderer renderer;
    }

    private readonly struct SpatialVertexKey : IEquatable<SpatialVertexKey>
    {
        private readonly int x, y, z;

        public SpatialVertexKey(Vector3 v)
        {
            x = Mathf.RoundToInt(v.x * 10000f);
            y = Mathf.RoundToInt(v.y * 10000f);
            z = Mathf.RoundToInt(v.z * 10000f);
        }

        public bool Equals(SpatialVertexKey other) => x == other.x && y == other.y && z == other.z;
        public override bool Equals(object obj) => obj is SpatialVertexKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(x, y, z);
    }

    private void Start()
    {
        CreateIronPhysicsMaterial();
        SetupCageAudio();
        PrepareCageAndRope();
        SetupHangingSupportColliders();
        CachePlayerReference();
    }

    private void CachePlayerReference()
    {
        if (cachedPlayer == null)
        {
            cachedPlayer = FindFirstObjectByType<PlayerMovement>();
            if (cachedPlayer != null)
                cachedPlayerCC = cachedPlayer.GetComponent<CharacterController>();
        }
    }

    private void Update()
    {
        if (currentState == CageState.Hanging)
        {
            UpdateHangingMotion();
            UpdatePlayerJumpStompDetection();

            if (allowKeyDrop && dropKey != KeyCode.None && IsDropKeyPressed())
            {
                TriggerDrop();
            }
        }

        // Efek pantulan ringan pada tali atas setelah beban kurungan terlepas
        if (ropeRecoiling)
        {
            ropeRecoilTimer += Time.deltaTime;
            float damping = Mathf.Exp(-ropeRecoilTimer * 2.5f);
            float recoilAngle = Mathf.Sin(ropeRecoilTimer * 9f) * 2.5f * damping;
            transform.localRotation = Quaternion.Euler(recoilAngle, 0f, -recoilAngle * 0.6f);

            if (damping < 0.02f)
            {
                transform.localRotation = Quaternion.identity;
                ropeRecoiling = false;
            }
        }
    }

    private void UpdateHangingMotion()
    {
        if (fallingCageBody == null) return;

        float dt = Time.deltaTime;
        swayTimer += dt;

        // Pegas turun-naik vertikal saat Aru menghentak mendarat di atas kurungan
        float springK = 85f;
        float damp = 9.5f;
        float accelY = -springK * verticalBounceOffset - damp * verticalBounceVel;
        verticalBounceVel += accelY * dt;
        verticalBounceOffset = Mathf.Clamp(verticalBounceOffset + verticalBounceVel * dt, -0.22f, 0.12f);

        fallingCageBody.transform.localPosition = cageBodyBaseLocalPos + Vector3.up * verticalBounceOffset;

        // Ayunan idle halus + goyangan keras saat baru saja dilompati!
        float angleX = 0f;
        float angleZ = 0f;
        if (enableIdleSway)
        {
            float stressMult = 1f + currentJumpHits * 0.65f;
            angleX += Mathf.Sin(swayTimer * swaySpeed * stressMult) * swayAngle * stressMult;
            angleZ += Mathf.Cos(swayTimer * swaySpeed * 0.8f * stressMult) * (swayAngle * 0.7f * stressMult);
        }

        if (impactJoltAmp > 0.05f)
        {
            impactJoltPhase += dt * 16f;
            impactJoltAmp = Mathf.MoveTowards(impactJoltAmp, 0f, dt * 14f);
            angleX += Mathf.Sin(impactJoltPhase) * impactJoltAmp;
            angleZ += Mathf.Cos(impactJoltPhase * 1.15f) * (impactJoltAmp * 0.85f);
        }

        fallingCageBody.transform.localRotation = Quaternion.Euler(angleX, 0f, angleZ);
    }

    // Deteksi Lompatan Aru
    private void UpdatePlayerJumpStompDetection()
    {
        if (cachedPlayer == null || cachedPlayerCC == null)
        {
            CachePlayerReference();
            if (cachedPlayer == null || cachedPlayerCC == null) return;
        }

        if (hangingRoofCollider == null) return;

        Bounds roofBounds = hangingRoofCollider.bounds;
        Vector3 pPos = cachedPlayer.transform.position;
        float dx = Mathf.Abs(pPos.x - roofBounds.center.x);
        float dz = Mathf.Abs(pPos.z - roofBounds.center.z);

        bool horizontallyOverRoof = dx <= (roofBounds.extents.x + 0.34f) && dz <= (roofBounds.extents.z + 0.34f);

        float footDeltaY = pPos.y - roofBounds.max.y;
        bool standingOnRoof = horizontallyOverRoof
                              && cachedPlayerCC.isGrounded
                              && !cachedPlayer.IsClimbing
                              && footDeltaY >= -0.22f
                              && footDeltaY <= 0.25f;

        bool airborneAboveRoof = horizontallyOverRoof
                                 && !cachedPlayerCC.isGrounded
                                 && !cachedPlayer.IsClimbing
                                 && footDeltaY >= -0.10f
                                 && footDeltaY <= 2.5f;

        if (airborneAboveRoof)
        {
            playerAirborneTime += Time.deltaTime;
            if (playerAirborneTime >= 0.08f)
            {
                playerWasAirborneAbove = true;
            }
        }
        else if (standingOnRoof)
        {
            if (playerWasAirborneAbove && (Time.time - lastStompTime) >= 0.28f)
            {
                playerWasAirborneAbove = false;
                playerAirborneTime = 0f;
                lastStompTime = Time.time;
                RegisterJumpStompHit();
            }
            else
            {
                playerAirborneTime = 0f;
            }
        }
        else if (!horizontallyOverRoof)
        {
            playerWasAirborneAbove = false;
            playerAirborneTime = 0f;
        }
    }
    // Akumulasi Hentakan
    public void RegisterJumpStompHit()
    {
        if (currentState != CageState.Hanging) return;

        currentJumpHits++;
        int required = Mathf.Max(1, jumpsRequiredToBreak);
        OnJumpHit?.Invoke(currentJumpHits, required);

        // Hentakan berat & guncangan kurungan saat dilompati!
        verticalBounceVel = -1.65f - currentJumpHits * 0.35f;
        impactJoltAmp = 5.5f + currentJumpHits * 3.0f;
        impactJoltPhase = 0f;

        if (currentJumpHits >= required)
        {
            if (audioSource != null)
            {
                audioSource.pitch = 1f;
                if (ropeSnapClip != null) audioSource.PlayOneShot(ropeSnapClip, 0.95f);
                if (metalClangClip != null) audioSource.PlayOneShot(metalClangClip, 0.72f);
                if (dropWhooshClip != null) audioSource.PlayOneShot(dropWhooshClip, 0.75f);
            }
            TriggerDrop();
        }
        else
        {
            if (audioSource != null)
            {
                if (metalClangClip != null)
                {
                    audioSource.pitch = 0.92f + currentJumpHits * 0.10f;
                    audioSource.PlayOneShot(metalClangClip, 0.85f);
                }
                if (ropeCreakClip != null)
                {
                    audioSource.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
                    audioSource.PlayOneShot(ropeCreakClip, 0.65f);
                }
                audioSource.pitch = 1f;
            }
        }
    }

    private void FixedUpdate()
    {
        if (currentState == CageState.Falling && cageRb != null)
        {
            if (extraFallGravity > 0f)
            {
                cageRb.AddForce(Vector3.down * extraFallGravity, ForceMode.Acceleration);
            }

#if UNITY_6000_0_OR_NEWER
            lastFallVelocity = cageRb.linearVelocity;
#else
            lastFallVelocity = cageRb.velocity;
#endif
        }
    }

    private bool IsDropKeyPressed()
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (dropKey == KeyCode.E && Keyboard.current.eKey.wasPressedThisFrame)
                pressed = true;
            else if (dropKey == KeyCode.Space && Keyboard.current.spaceKey.wasPressedThisFrame)
                pressed = true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(dropKey))
            pressed = true;
#endif
        return pressed;
    }

    public void TriggerDrop()
    {
        if (currentState != CageState.Hanging || fallingCageBody == null) return;
        currentState = CageState.Falling;

        // 1. Matikan segera semua ScriptPanjat & ZonaPanjat di kurungan/tali ini agar Aru TIDAK memanjat naik ke cincin/tali saat kurungan jatuh!
        foreach (ScriptPanjat sp in GetComponentsInChildren<ScriptPanjat>(true))
        {
            if (sp != null) sp.enabled = false;
        }
        foreach (ZonaPanjat zp in GetComponentsInChildren<ZonaPanjat>(true))
        {
            if (zp != null) zp.enabled = false;
        }

        // 2. Nonaktifkan collider penyangga SEKETIKA pada frame ini juga (jangan tunggu Destroy akhir frame!)
        if (hangingCollidersRoot != null)
        {
            if (hangingRoofCollider != null) hangingRoofCollider.enabled = false;
            if (hangingBodyCollider != null) hangingBodyCollider.enabled = false;
            hangingCollidersRoot.SetActive(false);
            Destroy(hangingCollidersRoot);
            hangingCollidersRoot = null;
            hangingRoofCollider = null;
            hangingBodyCollider = null;
        }

        // Jika Aru kebetulan sedang dalam transisi panjat di kurungan ini saat jatuh, lepaskan agar jatuh wajar ke bawah
        if (cachedPlayer != null && cachedPlayer.IsClimbing)
        {
            cachedPlayer.ForceFallingState(false);
        }

        // Lepaskan fallingCageBody dari parent tali agar ayunan recoil tali tidak memutar kurungan yang jatuh
        // dan agar collider jatuh tidak lagi berada di bawah hierarki tali/cincin
        fallingCageBody.transform.SetParent(transform.parent, true);

        // Picu getaran halus pada tali atas yang tetap nyantol
        ropeRecoiling = true;
        ropeRecoilTimer = 0f;

        Bounds combinedBounds = new Bounds();
        bool hasBounds = false;
        foreach (var frag in fragments)
        {
            if (frag.renderer == null) continue;
            if (!hasBounds)
            {
                combinedBounds = frag.renderer.bounds;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(frag.renderer.bounds);
            }
        }

        cageFallCollider = fallingCageBody.AddComponent<BoxCollider>();
        if (hasBounds)
        {
            cageFallCollider.center = fallingCageBody.transform.InverseTransformPoint(combinedBounds.center);
            Vector3 lossy = fallingCageBody.transform.lossyScale;
            cageFallCollider.size = new Vector3(
                combinedBounds.size.x / Mathf.Max(0.001f, Mathf.Abs(lossy.x)),
                combinedBounds.size.y / Mathf.Max(0.001f, Mathf.Abs(lossy.y)),
                combinedBounds.size.z / Mathf.Max(0.001f, Mathf.Abs(lossy.z))
            );
        }

        cageRb = fallingCageBody.AddComponent<Rigidbody>();
        cageRb.mass = cageFallMass;
        cageRb.useGravity = true;
        cageRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        cageRb.angularVelocity = new Vector3(
            UnityEngine.Random.Range(-0.45f, 0.45f),
            UnityEngine.Random.Range(-0.2f, 0.2f),
            UnityEngine.Random.Range(-0.45f, 0.45f)
        );

        // Pastikan kurungan jatuh & pecahannya TIDAK bertabrakan dengan Aru atau Hunter (hanya pecah saat menghantam lantai!)
        IgnoreActorsCollisions();

        CageImpactRelay relay = fallingCageBody.AddComponent<CageImpactRelay>();
        relay.owner = this;

        OnCageDropped?.Invoke();
    }

    private void IgnoreActorsCollisions()
    {
        List<Collider> actorCols = new List<Collider>();
        foreach (var pm in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            actorCols.AddRange(pm.GetComponentsInChildren<Collider>(true));
        }
        foreach (var hc in FindObjectsByType<HunterController>(FindObjectsSortMode.None))
        {
            actorCols.AddRange(hc.GetComponentsInChildren<Collider>(true));
        }
        foreach (var npc in FindObjectsByType<PrisonerNpcController>(FindObjectsSortMode.None))
        {
            actorCols.AddRange(npc.GetComponentsInChildren<Collider>(true));
        }
        IgnoreCollisionsWith(actorCols.ToArray());
    }

    internal void HandleCageImpact(Collision collision)
    {
        if (currentState != CageState.Falling) return;
        if (collision != null && collision.collider != null)
        {
            if (collision.collider.GetComponentInParent<PlayerMovement>() != null) return;
            if (collision.collider.GetComponentInParent<HunterController>() != null) return;
            if (collision.collider.GetComponentInParent<PrisonerNpcController>() != null) return;
        }
        ShatterCage(collision);
    }
    // Pecah Berkeping (Shatter)
    private void ShatterCage(Collision collision)
    {
        if (currentState == CageState.Shattered) return;
        currentState = CageState.Shattered;

        if (audioSource != null)
        {
            audioSource.pitch = UnityEngine.Random.Range(0.93f, 1.04f);
            if (cageCrashClip != null) audioSource.PlayOneShot(cageCrashClip, 1.0f);
            if (metalScatterClip != null) audioSource.PlayOneShot(metalScatterClip, 0.78f);
            audioSource.pitch = 1f;
        }

        Vector3 impactCenter = fallingCageBody != null
            ? fallingCageBody.transform.position
            : transform.position;
        float minY = impactCenter.y - 0.6f;
        float maxY = impactCenter.y + 0.6f;

        if (cageFallCollider != null)
        {
            Bounds worldB = cageFallCollider.bounds;
            impactCenter = worldB.center;
            minY = worldB.min.y;
            maxY = worldB.max.y;
            Destroy(cageFallCollider);
        }
        if (cageRb != null)
        {
            Destroy(cageRb);
        }

        float impactSpeed = lastFallVelocity.magnitude;
        float speedMultiplier = Mathf.Clamp(impactSpeed / 5.5f, 0.90f, 1.65f);
        float heightSpan = Mathf.Max(0.1f, maxY - minY);

        foreach (var frag in fragments)
        {
            if (frag.go == null) continue;

            frag.go.transform.SetParent(transform.parent, true);
            frag.go.layer = 2; // Ignore Raycast agar tidak mengganggu raycast Hunter/Aru

            Vector3 pieceWorldPos = frag.renderer != null
                ? frag.renderer.bounds.center
                : frag.go.transform.position;

            float normalizedHeight = Mathf.Clamp01((pieceWorldPos.y - minY) / heightSpan);
            float heightBoost = Mathf.Lerp(1.0f, topCollapseSpreadBoost, normalizedHeight);

            Vector3 radialDir = pieceWorldPos - impactCenter;
            radialDir.y = 0f;
            if (radialDir.sqrMagnitude < 0.0004f)
            {
                Vector2 rnd = UnityEngine.Random.insideUnitCircle.normalized;
                radialDir = new Vector3(rnd.x, 0f, rnd.y);
            }
            else
            {
                radialDir.Normalize();
            }

            Vector3 tangentDir = new Vector3(-radialDir.z, 0f, radialDir.x);
            Vector3 spreadDir = (radialDir + tangentDir * UnityEngine.Random.Range(-0.32f, 0.32f)).normalized;

            float spreadSpeed = UnityEngine.Random.Range(minSpreadSpeed, maxSpreadSpeed)
                                * speedMultiplier
                                * heightBoost;

            frag.go.transform.position += spreadDir * 0.035f;

            frag.col.enabled = true;
            frag.rb.isKinematic = false;
            frag.rb.useGravity = true;

            Vector3 scatterVelocity = spreadDir * spreadSpeed;
            scatterVelocity.y = UnityEngine.Random.Range(0.05f, maxVerticalHop) * (1.1f - normalizedHeight * 0.5f);

#if UNITY_6000_0_OR_NEWER
            frag.rb.linearVelocity = scatterVelocity;
#else
            frag.rb.velocity = scatterVelocity;
#endif
            frag.rb.AddTorque(
                UnityEngine.Random.insideUnitSphere * tumbleTorque * speedMultiplier,
                ForceMode.VelocityChange
            );
        }

        // Pastikan seluruh potongan besi pecah tembus terhadap Aru & Hunter (Aru tidak naik-naik di pecahan!)
        IgnoreActorsCollisions();

        if (fallingCageBody != null)
        {
            Destroy(fallingCageBody);
        }

        OnCageShattered?.Invoke(impactCenter, lastFallVelocity);

        if (enableFadeOut)
        {
            StartCoroutine(FadeOutAndCleanupRoutine());
        }
    }

    public void IgnoreCollisionsWith(Collider[] otherColliders)
    {
        if (otherColliders == null || otherColliders.Length == 0) return;

        foreach (var other in otherColliders)
        {
            if (other == null) continue;
            if (cageFallCollider != null && cageFallCollider.enabled)
            {
                Physics.IgnoreCollision(cageFallCollider, other, true);
            }
            foreach (var frag in fragments)
            {
                if (frag.col != null && frag.col.enabled)
                {
                    Physics.IgnoreCollision(frag.col, other, true);
                }
            }
        }
    }

    private IEnumerator FadeOutAndCleanupRoutine()
    {
        yield return new WaitForSeconds(delayBeforeFadeOut);

        currentState = CageState.FadingOut;

        Shader fadeShader = Shader.Find("Custom/URP_AnimalFadeLit");
        Dictionary<Material, Material> fadeMaterialMap = new Dictionary<Material, Material>();
        List<Material> createdFadeMats = new List<Material>();

        foreach (var frag in fragments)
        {
            if (frag.go == null || frag.renderer == null) continue;

            frag.renderer.shadowCastingMode = ShadowCastingMode.Off;

            Material[] sharedMats = frag.renderer.sharedMaterials;
            Material[] newMats = new Material[sharedMats.Length];

            for (int i = 0; i < sharedMats.Length; i++)
            {
                Material orig = sharedMats[i];
                if (orig == null) continue;

                if (!fadeMaterialMap.TryGetValue(orig, out Material fadeMat))
                {
                    if (fadeShader != null)
                    {
                        fadeMat = new Material(fadeShader);
                        fadeMat.name = orig.name + "_URPFade";
                        Texture baseTex = orig.HasProperty("_BaseMap") ? orig.GetTexture("_BaseMap")
                                        : (orig.HasProperty("_MainTex") ? orig.GetTexture("_MainTex") : null);
                        Color origCol = orig.HasProperty("_BaseColor") ? orig.GetColor("_BaseColor")
                                      : (orig.HasProperty("_Color") ? orig.GetColor("_Color") : Color.gray);
                        if (baseTex != null) fadeMat.SetTexture("_BaseMap", baseTex);
                        fadeMat.SetColor("_BaseColor", origCol);
                    }
                    else
                    {
                        fadeMat = new Material(orig);
                        fadeMat.name = orig.name + "_FadeInstance";
                        SetMaterialToTransparent(fadeMat);
                    }
                    fadeMaterialMap[orig] = fadeMat;
                    createdFadeMats.Add(fadeMat);
                }
                newMats[i] = fadeMat;
            }

            frag.renderer.sharedMaterials = newMats;
        }

        Color[] initialBaseColors = new Color[createdFadeMats.Count];
        bool[] hasBaseColor = new bool[createdFadeMats.Count];
        bool[] hasLegacyColor = new bool[createdFadeMats.Count];

        for (int i = 0; i < createdFadeMats.Count; i++)
        {
            Material m = createdFadeMats[i];
            if (m.HasProperty("_BaseColor"))
            {
                hasBaseColor[i] = true;
                initialBaseColors[i] = m.GetColor("_BaseColor");
            }
            else if (m.HasProperty("_Color"))
            {
                hasLegacyColor[i] = true;
                initialBaseColors[i] = m.GetColor("_Color");
            }
        }

        float elapsed = 0f;
        float duration = Mathf.Max(0.1f, fadeOutDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float alpha = Mathf.SmoothStep(1f, 0f, t);

            for (int i = 0; i < createdFadeMats.Count; i++)
            {
                Material m = createdFadeMats[i];
                if (m == null) continue;

                Color c = initialBaseColors[i];
                c.a *= alpha;

                if (hasBaseColor[i]) m.SetColor("_BaseColor", c);
                if (hasLegacyColor[i]) m.SetColor("_Color", c);
            }

            yield return null;
        }

        foreach (var frag in fragments)
        {
            if (frag.go != null) Destroy(frag.go);
        }
        fragments.Clear();

        foreach (Material m in createdFadeMats)
        {
            if (m != null) Destroy(m);
        }

        currentState = CageState.Finished;
    }

    private static void SetMaterialToTransparent(Material mat)
    {
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    private void PrepareCageAndRope()
    {
        fallingCageBody = new GameObject("Cage_Falling_Body");
        fallingCageBody.transform.SetParent(transform, false);
        fallingCageBody.transform.localPosition = Vector3.zero;
        fallingCageBody.transform.localRotation = Quaternion.identity;
        fallingCageBody.transform.localScale = Vector3.one;
        cageBodyBaseLocalPos = fallingCageBody.transform.localPosition;

        MeshFilter[] allFilters = GetComponentsInChildren<MeshFilter>(true);

        foreach (MeshFilter mf in allFilters)
        {
            if (mf.sharedMesh == null) continue;

            string objName = mf.gameObject.name;

            if (objName.Contains("Rope_Main") ||
                objName.Contains("Rope_Knot") ||
                (keepRingWithRope && objName.Contains("Suspension_Ring")))
            {
                continue;
            }

            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            Material[] mats = mr != null ? mr.sharedMaterials : Array.Empty<Material>();
            EnableInstancingOnMaterials(mats);

            bool isBoltMesh = objName.Contains("Bolts");
            if (isBoltMesh && !shatterSmallBolts)
            {
                mf.transform.SetParent(fallingCageBody.transform, true);
                RegisterFragmentObject(mf.gameObject, mf.sharedMesh, mr, false);
                continue;
            }

            mf.transform.SetParent(fallingCageBody.transform, true);
            List<Mesh> islands = SplitMeshBySpatialPosition(mf.sharedMesh);

            if (islands.Count <= 1)
            {
                RegisterFragmentObject(mf.gameObject, mf.sharedMesh, mr, !isBoltMesh);
            }
            else
            {
                Vector3 localPos = mf.transform.localPosition;
                Quaternion localRot = mf.transform.localRotation;
                Vector3 localScale = mf.transform.localScale;

                for (int i = 0; i < islands.Count; i++)
                {
                    GameObject pieceGo = new GameObject($"{objName}_Piece_{i:00}");
                    pieceGo.transform.SetParent(fallingCageBody.transform, false);
                    pieceGo.transform.localPosition = localPos;
                    pieceGo.transform.localRotation = localRot;
                    pieceGo.transform.localScale = localScale;
                    pieceGo.layer = mf.gameObject.layer;

                    MeshFilter pieceMf = pieceGo.AddComponent<MeshFilter>();
                    pieceMf.sharedMesh = islands[i];

                    MeshRenderer pieceMr = pieceGo.AddComponent<MeshRenderer>();
                    pieceMr.sharedMaterials = mats;
                    if (isBoltMesh) pieceMr.shadowCastingMode = ShadowCastingMode.Off;

                    RegisterFragmentObject(pieceGo, islands[i], pieceMr, !isBoltMesh);
                }

                Destroy(mf.gameObject);
            }
        }
    }

    private void SetupHangingSupportColliders()
    {
        if (fallingCageBody == null) return;

        // Hitung batas akurat tubuh kurungan & atap kurungan dari fragmen (agar Aru bisa memanjat, berdiri rata, & melompat 3x di atasnya!)
        Bounds topBounds = new Bounds();
        bool hasTop = false;
        Bounds bodyBounds = new Bounds();
        bool hasBody = false;

        foreach (var frag in fragments)
        {
            if (frag.renderer == null) continue;
            string n = frag.go.name;
            if (n.Contains("Cage_Top_Frame"))
            {
                if (!hasTop) { topBounds = frag.renderer.bounds; hasTop = true; }
                else topBounds.Encapsulate(frag.renderer.bounds);
            }
            if (n.Contains("Cage_Bottom_Frame") || n.Contains("Cage_Top_Frame") || n.Contains("Cage_Vertical_Bars") || n.Contains("Cage_Main_Frame"))
            {
                if (!hasBody) { bodyBounds = frag.renderer.bounds; hasBody = true; }
                else bodyBounds.Encapsulate(frag.renderer.bounds);
            }
        }

        hangingCollidersRoot = new GameObject("Hanging_Support_Colliders");
        hangingCollidersRoot.transform.SetParent(fallingCageBody.transform, false);

        // 1. Platform atap kokoh rata dengan puncak Cage_Top_Frame agar kaki Aru menempel rata saat berdiri & melompat 3x
        GameObject roofGo = new GameObject("Hanging_Roof_Platform");
        roofGo.transform.SetParent(hangingCollidersRoot.transform, false);
        hangingRoofCollider = roofGo.AddComponent<BoxCollider>();

        if (hasTop)
        {
            Vector3 cLocal = fallingCageBody.transform.InverseTransformPoint(topBounds.center);
            Vector3 maxLocal = fallingCageBody.transform.InverseTransformPoint(topBounds.max);
            Vector3 lossy = fallingCageBody.transform.lossyScale;
            float sx = Mathf.Max(0.001f, Mathf.Abs(lossy.x));
            float sy = Mathf.Max(0.001f, Mathf.Abs(lossy.y));
            float sz = Mathf.Max(0.001f, Mathf.Abs(lossy.z));
            float thickLocal = 0.12f / sy;
            hangingRoofCollider.center = new Vector3(cLocal.x, maxLocal.y - thickLocal * 0.5f, cLocal.z);
            hangingRoofCollider.size = new Vector3(
                Mathf.Max((topBounds.size.x + 0.14f) / sx, 0.90f / sx),
                thickLocal,
                Mathf.Max((topBounds.size.z + 0.14f) / sz, 0.90f / sz)
            );
            localRoofTopY = maxLocal.y;
        }
        else
        {
            hangingRoofCollider.center = new Vector3(0f, -0.38f, 0f);
            hangingRoofCollider.size = new Vector3(0.96f, 0.12f, 0.96f);
            localRoofTopY = -0.32f;
        }

        // 2. Collider dinding badan kurungan agar Aru bisa melompat & memanjat (Ledge Climb) sisi kurungan serta tidak tembus!
        GameObject bodyGo = new GameObject("Hanging_Body_Collider");
        bodyGo.transform.SetParent(hangingCollidersRoot.transform, false);
        hangingBodyCollider = bodyGo.AddComponent<BoxCollider>();

        if (hasBody)
        {
            Vector3 cLocal = fallingCageBody.transform.InverseTransformPoint(bodyBounds.center);
            Vector3 lossy = fallingCageBody.transform.lossyScale;
            float sx = Mathf.Max(0.001f, Mathf.Abs(lossy.x));
            float sy = Mathf.Max(0.001f, Mathf.Abs(lossy.y));
            float sz = Mathf.Max(0.001f, Mathf.Abs(lossy.z));
            hangingBodyCollider.center = cLocal;
            hangingBodyCollider.size = new Vector3(
                Mathf.Max(bodyBounds.size.x / sx, 0.78f / sx),
                Mathf.Max((bodyBounds.size.y - 0.06f) / sy, 1.15f / sy),
                Mathf.Max(bodyBounds.size.z / sz, 0.74f / sz)
            );
        }
        else
        {
            hangingBodyCollider.center = new Vector3(0f, -0.98f, 0f);
            hangingBodyCollider.size = new Vector3(0.80f, 1.25f, 0.76f);
        }
    }

    private void SetupCageAudio()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0.5f;
        audioSource.minDistance = 4f;
        audioSource.maxDistance = 38f;
        audioSource.playOnAwake = false;

        if (metalClangClip == null)
            metalClangClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_stomp_clang");
        if (ropeSnapClip == null)
            ropeSnapClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_latch_open");
        if (cageCrashClip == null)
            cageCrashClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_crash_impact");
        if (metalScatterClip == null)
            metalScatterClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_metal_scatter");
    }

    private void RegisterFragmentObject(GameObject go, Mesh mesh, MeshRenderer mr, bool highPrecisionPhysics)
    {
        Bounds b = mesh.bounds;
        float volume = Mathf.Max(0.0001f, b.size.x * b.size.y * b.size.z);
        float mass = Mathf.Clamp(volume * 1800f, 0.2f, 12f);

        BoxCollider col = go.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = new Vector3(
            Mathf.Max(0.018f, b.size.x),
            Mathf.Max(0.018f, b.size.y),
            Mathf.Max(0.018f, b.size.z)
        );
        col.material = ironPhysMat;
        col.enabled = false;

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.linearDamping = 0.25f;
        rb.angularDamping = 0.35f;
        rb.collisionDetectionMode = highPrecisionPhysics
            ? CollisionDetectionMode.ContinuousSpeculative
            : CollisionDetectionMode.Discrete;

        fragments.Add(new FragmentPiece
        {
            go = go,
            rb = rb,
            col = col,
            renderer = mr
        });
    }

    private static void EnableInstancingOnMaterials(Material[] mats)
    {
        if (mats == null) return;
        foreach (Material m in mats)
        {
            if (m != null && !m.enableInstancing) m.enableInstancing = true;
        }
    }

    private void CreateIronPhysicsMaterial()
    {
#if UNITY_6000_0_OR_NEWER
        ironPhysMat = new PhysicsMaterial("IronFragmentPhysMat")
#else
        ironPhysMat = new PhysicMaterial("IronFragmentPhysMat")
#endif
        {
            bounciness = ironBounciness,
            dynamicFriction = slidingFriction,
            staticFriction = slidingFriction + 0.08f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
    }

    private static List<Mesh> SplitMeshBySpatialPosition(Mesh source)
    {
        Vector3[] verts = source.vertices;
        Vector3[] normals = source.normals;
        Vector2[] uvs = source.uv;
        int[] tris = source.triangles;

        int vCount = verts.Length;
        if (vCount == 0 || tris.Length == 0)
            return new List<Mesh> { source };

        int[] parent = new int[vCount];
        for (int i = 0; i < vCount; i++) parent[i] = i;

        int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        void Union(int a, int b)
        {
            int ra = Find(a);
            int rb = Find(b);
            if (ra != rb) parent[rb] = ra;
        }

        Dictionary<SpatialVertexKey, int> firstVertAtPos = new Dictionary<SpatialVertexKey, int>(vCount);
        for (int i = 0; i < vCount; i++)
        {
            SpatialVertexKey key = new SpatialVertexKey(verts[i]);
            if (firstVertAtPos.TryGetValue(key, out int existingIdx))
                Union(i, existingIdx);
            else
                firstVertAtPos[key] = i;
        }

        for (int i = 0; i < tris.Length; i += 3)
        {
            Union(tris[i], tris[i + 1]);
            Union(tris[i + 1], tris[i + 2]);
        }

        Dictionary<int, List<int>> islandTris = new Dictionary<int, List<int>>();
        for (int i = 0; i < tris.Length; i += 3)
        {
            int root = Find(tris[i]);
            if (!islandTris.TryGetValue(root, out List<int> list))
            {
                list = new List<int>();
                islandTris[root] = list;
            }
            list.Add(tris[i]);
            list.Add(tris[i + 1]);
            list.Add(tris[i + 2]);
        }

        if (islandTris.Count <= 1)
            return new List<Mesh> { source };

        List<Mesh> result = new List<Mesh>(islandTris.Count);
        bool hasNormals = normals != null && normals.Length == vCount;
        bool hasUvs = uvs != null && uvs.Length == vCount;

        foreach (var kvp in islandTris)
        {
            List<int> srcTris = kvp.Value;
            Dictionary<int, int> remap = new Dictionary<int, int>();
            List<Vector3> newVerts = new List<Vector3>();
            List<Vector3> newNormals = hasNormals ? new List<Vector3>() : null;
            List<Vector2> newUvs = hasUvs ? new List<Vector2>() : null;
            int[] newTris = new int[srcTris.Count];

            for (int i = 0; i < srcTris.Count; i++)
            {
                int oldIdx = srcTris[i];
                if (!remap.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = newVerts.Count;
                    remap[oldIdx] = newIdx;
                    newVerts.Add(verts[oldIdx]);
                    if (hasNormals) newNormals.Add(normals[oldIdx]);
                    if (hasUvs) newUvs.Add(uvs[oldIdx]);
                }
                newTris[i] = newIdx;
            }

            Mesh m = new Mesh();
            m.SetVertices(newVerts);
            if (hasNormals) m.SetNormals(newNormals);
            if (hasUvs) m.SetUVs(0, newUvs);
            m.SetTriangles(newTris, 0);
            m.RecalculateBounds();
            result.Add(m);
        }

        return result;
    }
}

public class CageImpactRelay : MonoBehaviour
{
    [HideInInspector] public HangingCageDropAndBreak owner;

    private void OnCollisionEnter(Collision collision)
    {
        if (owner != null)
        {
            owner.HandleCageImpact(collision);
        }
    }
}
