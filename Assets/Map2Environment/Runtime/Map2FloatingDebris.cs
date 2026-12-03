using UnityEngine;

namespace Map2Environment
{
    /// <summary>
    /// Fisika apung (buoyancy) alami untuk rongsokan kayu/rakit mengambang di sungai Map 2:
    /// - Mengikuti tinggi & kemiringan gelombang real-time dari Map2WaterHeightfieldSim + alunan arus sungai halus.
    /// - Reaktif terhadap bobot player (spring-damper): saat Aru mendarat di atas rongsokan,
    ///   objek turun sesaat (dip), miring halus ke arah pijakan Aru, dan memancarkan riak gelombang air nyata!
    /// - Stabil 100% untuk CharacterController:
    ///   1) Kemiringan ombak (pitch/roll) diterapkan pada child visual ("Mesh") sementara BoxCollider root tetap rata horizontal
    ///      agar kaki Aru tidak terpeleset atau kehilangan grounded di pinggiran kayu.
    ///   2) Pergerakan vertikal naik tidak pernah memanggil cc.Move(+deltaY) yang menghapus CollisionFlags.Below;
    ///      Physics.SyncTransforms() dipanggil segera agar lompatan selalu responsif 100%.
    /// </summary>
    [DisallowMultipleComponent]
    public class Map2FloatingDebris : MonoBehaviour
    {
        [Header("Referensi Permukaan Air")]
        public float waterSurfaceY = 0.04f;
        [Tooltip("Offset vertikal dasar agar permukaan atas pijakan nyaman di atas air")]
        public float buoyancyHeightOffset = 0.02f;

        [Header("Alunan Ombak Alami")]
        public float idleBobAmplitude = 0.022f;
        public float idleBobFrequency = 1.20f;
        public float idleTiltDegrees = 2.1f;
        public float maxTotalTiltDegrees = 5.5f;
        [Tooltip("Keacakan fase otomatis berbasis posisi world agar tiap objek mengambang independen")]
        public bool randomizePhaseFromPosition = true;
        public float phaseOffset = 0f;

        [Header("Reaksi Bobot Player (Spring-Damper)")]
        [Tooltip("Kedalaman turun mantap saat Aru berdiri di atasnya (meter)")]
        public float playerWeightDipMeters = 0.080f;
        [Tooltip("Impuls hentakan ke bawah saat Aru baru mendarat dari loncatan")]
        public float landingDipVelocity = 0.65f;
        [Tooltip("Kekakuan pegas apung (Archimedes restoring force)")]
        public float springStiffness = 28f;
        [Tooltip("Redaman viskositas air (critical-ish damping agar tidak memantul berlebihan)")]
        public float springDamping = 6.8f;
        [Tooltip("Kemiringan tambahan (derajat) menuju sisi tempat Aru berpijak")]
        public float playerOffCenterTiltDegrees = 3.2f;

        [Header("Kopling Riak Air")]
        public float rippleRadius = 1.15f;
        public float landingWavePower = 0.42f;

        private Vector3 basePosition;
        private Quaternion baseRotation;
        private BoxCollider boxCollider;
        private Transform visualChild;
        private Quaternion visualBaseLocalRot = Quaternion.identity;

        private float dipOffset;
        private float dipVelocity;
        private float currentPitch;
        private float currentRoll;
        private float currentVisualY;

        private bool playerWasOnTop;
        private float splashCooldown;

        private static PlayerMovement cachedPlayerMovement;
        private static CharacterController cachedPlayerCC;
        private static Map2WaterSplashVFX cachedSplashVFX;
        private static float nextLookupTime;

        private void Awake()
        {
            basePosition = transform.position;
            baseRotation = transform.rotation;
            boxCollider = GetComponent<BoxCollider>();

            Transform meshT = transform.Find("Mesh");
            if (meshT == null && transform.childCount > 0) meshT = transform.GetChild(0);
            visualChild = meshT;
            if (visualChild != null) visualBaseLocalRot = visualChild.localRotation;

            if (randomizePhaseFromPosition)
            {
                phaseOffset = (basePosition.x * 0.73f + basePosition.z * 1.19f) % (Mathf.PI * 2f);
            }

            currentVisualY = waterSurfaceY + buoyancyHeightOffset;
        }

        private void OnEnable()
        {
            basePosition = transform.position;
            baseRotation = transform.rotation;
            currentVisualY = basePosition.y;
        }

        private static void EnsureCachedRefs()
        {
            if (cachedPlayerMovement == null || cachedPlayerCC == null || cachedSplashVFX == null)
            {
                if (Time.time < nextLookupTime) return;
                nextLookupTime = Time.time + 0.25f;

                if (cachedPlayerMovement == null)
                    cachedPlayerMovement = FindFirstObjectByType<PlayerMovement>();
                if (cachedPlayerMovement != null && cachedPlayerCC == null)
                    cachedPlayerCC = cachedPlayerMovement.GetComponent<CharacterController>();
                if (cachedSplashVFX == null)
                    cachedSplashVFX = FindFirstObjectByType<Map2WaterSplashVFX>();
            }
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0.0001f) return;

            EnsureCachedRefs();
            if (splashCooldown > 0f) splashCooldown -= dt;

            // 1. Cek apakah Aru sedang berdiri di atas platform rongsokan ini (dalam ruang lokal BoxCollider yang selalu rata!)
            bool playerOnTop = false;
            Vector3 playerLocalOffset = Vector3.zero;

            if (cachedPlayerCC != null && cachedPlayerMovement != null && boxCollider != null && cachedPlayerCC.enabled)
            {
                // Jangan anggap berdiri jika Aru baru saja meloncat naik ke udara!
                bool isRisingJump = cachedPlayerMovement.CurrentWorldVelocity.y > 0.85f;
                if (!isRisingJump)
                {
                    Vector3 ccPos = cachedPlayerCC.transform.position;
                    Vector3 localPos = transform.InverseTransformPoint(ccPos);
                    Vector3 half = boxCollider.size * 0.5f;
                    Vector3 c = boxCollider.center;

                    float footWorldY = ccPos.y + cachedPlayerCC.center.y - cachedPlayerCC.height * 0.5f - cachedPlayerCC.skinWidth;
                    float colTopWorldY = transform.TransformPoint(new Vector3(c.x, c.y + half.y, c.z)).y;

                    bool withinXZ = Mathf.Abs(localPos.x - c.x) <= half.x + cachedPlayerCC.radius * 0.75f
                                 && Mathf.Abs(localPos.z - c.z) <= half.z + cachedPlayerCC.radius * 0.75f;
                    float footDeltaY = footWorldY - colTopWorldY;
                    bool nearTop = footDeltaY >= -0.22f && footDeltaY <= 0.16f;

                    if (withinXZ && nearTop && (cachedPlayerCC.isGrounded || footDeltaY <= 0.09f))
                    {
                        playerOnTop = true;
                        playerLocalOffset = localPos - c;
                    }
                }
            }

            // 2. Deteksi momen mendarat (landing) dan momen tolakan loncat (takeoff)
            Map2WaterHeightfieldSim sim = Map2WaterHeightfieldSim.Instance;
            if (playerOnTop && !playerWasOnTop)
            {
                dipVelocity -= landingDipVelocity;
                EmitPlatformWaterRipple(sim, landingWavePower, true);
            }
            else if (!playerOnTop && playerWasOnTop)
            {
                dipVelocity -= landingDipVelocity * 0.45f;
                EmitPlatformWaterRipple(sim, landingWavePower * 0.55f, false);
            }
            playerWasOnTop = playerOnTop;

            // 3. Integrasi spring-damper untuk efek turun-naik oleh bobot Aru
            float targetDip = playerOnTop ? -playerWeightDipMeters : 0f;
            float accel = (targetDip - dipOffset) * springStiffness - dipVelocity * springDamping;
            dipVelocity += accel * dt;
            dipOffset += dipVelocity * dt;
            dipOffset = Mathf.Clamp(dipOffset, -0.14f, 0.05f);

            // 4. Sampel tinggi & normal gelombang heightfield + ombak sungai halus
            float t = Time.time;
            float simWaterY = (sim != null) ? sim.SampleWaterHeight(basePosition.x, basePosition.z) : waterSurfaceY;
            float swellY = Mathf.Sin(t * idleBobFrequency + phaseOffset) * idleBobAmplitude
                         + Mathf.Sin(t * (idleBobFrequency * 1.73f) + phaseOffset * 1.4f) * (idleBobAmplitude * 0.35f);

            float targetY = simWaterY + buoyancyHeightOffset + swellY + dipOffset;
            float prevY = transform.position.y;
            currentVisualY = Mathf.Lerp(currentVisualY, targetY, 1f - Mathf.Exp(-12f * dt));
            float deltaY = currentVisualY - prevY;

            // 5. Kemiringan halus diterapkan HANYA pada child visual ("Mesh") agar BoxCollider tetap rata & pijakan tidak goyang!
            float targetPitch = Mathf.Sin(t * (idleBobFrequency * 0.91f) + phaseOffset + 0.7f) * idleTiltDegrees;
            float targetRoll = Mathf.Cos(t * (idleBobFrequency * 0.77f) + phaseOffset + 1.9f) * idleTiltDegrees;

            if (sim != null)
            {
                Vector3 wn = sim.SampleWaterNormal(basePosition.x, basePosition.z);
                Vector3 localN = Quaternion.Inverse(baseRotation) * wn;
                targetPitch += Mathf.Clamp(localN.z * 16f, -2.5f, 2.5f);
                targetRoll += Mathf.Clamp(-localN.x * 16f, -2.5f, 2.5f);
            }

            if (playerOnTop)
            {
                targetPitch += Mathf.Clamp(playerLocalOffset.z * 2.0f, -1f, 1f) * playerOffCenterTiltDegrees;
                targetRoll += Mathf.Clamp(-playerLocalOffset.x * 1.6f, -1f, 1f) * playerOffCenterTiltDegrees;
            }

            targetPitch = Mathf.Clamp(targetPitch, -maxTotalTiltDegrees, maxTotalTiltDegrees);
            targetRoll = Mathf.Clamp(targetRoll, -maxTotalTiltDegrees, maxTotalTiltDegrees);

            float tiltLerp = 1f - Mathf.Exp(-6.5f * dt);
            currentPitch = Mathf.Lerp(currentPitch, targetPitch, tiltLerp);
            currentRoll = Mathf.Lerp(currentRoll, targetRoll, tiltLerp);

            // 6. Terapkan posisi vertikal ke root (BoxCollider tetap rata!) dan kemiringan ombak ke visual Mesh
            transform.position = new Vector3(basePosition.x, currentVisualY, basePosition.z);
            transform.rotation = baseRotation;
            if (visualChild != null)
            {
                visualChild.localRotation = visualBaseLocalRot * Quaternion.Euler(currentPitch, 0f, currentRoll);
            }

            // Sinkronisasi collider sebelum memindahkan player
            Physics.SyncTransforms();

            // 7. Ikutkan posisi vertikal Aru TANPA merusak CharacterController.isGrounded!
            if (playerOnTop && cachedPlayerCC != null && cachedPlayerCC.enabled && Mathf.Abs(deltaY) > 0.00002f && Mathf.Abs(deltaY) < 0.08f)
            {
                if (deltaY > 0f)
                {
                    // Rakit naik: angkat transform + dorong mikro ke bawah agar CollisionFlags.Below tetap aktif (isGrounded = true!)
                    cachedPlayerCC.transform.position += new Vector3(0f, deltaY, 0f);
                    Physics.SyncTransforms();
                    cachedPlayerCC.Move(new Vector3(0f, -0.004f, 0f));
                }
                else
                {
                    // Rakit turun: ikuti turun ke bawah agar kaki tetap menempel tanpa sempat melayang
                    cachedPlayerCC.Move(new Vector3(0f, deltaY - 0.004f, 0f));
                }
            }
        }

        private void EmitPlatformWaterRipple(Map2WaterHeightfieldSim sim, float power, bool emitDroplets)
        {
            if (splashCooldown > 0f) return;
            splashCooldown = 0.22f;

            Vector3 ripplePos = new Vector3(basePosition.x, waterSurfaceY, basePosition.z);
            if (sim != null)
            {
                sim.InjectSplashRing(ripplePos, Mathf.Clamp(power, 0.18f, 0.65f));
            }

            if (cachedSplashVFX != null)
            {
                cachedSplashVFX.EmitRippleRing(
                    new Vector3(basePosition.x, waterSurfaceY + 0.02f, basePosition.z),
                    rippleRadius * 1.15f,
                    1.55f,
                    Mathf.Clamp01(power * 0.95f));

                if (emitDroplets)
                {
                    cachedSplashVFX.EmitJumpTakeoffSplash(
                        new Vector3(basePosition.x, waterSurfaceY, basePosition.z),
                        waterSurfaceY,
                        new Vector3(0f, 3.0f, 0f));
                }
            }
        }
    }
}
