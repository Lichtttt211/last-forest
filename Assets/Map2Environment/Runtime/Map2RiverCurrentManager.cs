using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Map2Environment
{
    /// <summary>
    /// Simulasi fisika air sungai Map 2 bergaya Limbo / Little Nightmares (No-Swim + Fisika Fluida Newton + Energi Kinetik):
    /// - Tepian dangkal (wajah masih di atas air): Aru berjalan di dasar sungai miring nyata dengan hambatan air proporsional
    ///   dan efek riak/butiran air berbasis Energi Kinetik (jalan pelan = riak halus tipis, jatuh tinggi = cipratan & gelombang melingkar).
    /// - Air dalam (begitu mulut/wajah terendam di bawah permukaan air): aturan No-Swim aktif seketika — TIDAK bisa berjalan-jalan
    ///   di dasar sungai! Input terkunci, momentum masuk diredam fluid drag, tubuh tenggelam pasif mengikuti gravitasi teredam air
    ///   ke dasar sungai, tanpa gelembung sabun & tanpa animasi lari di tempat -> fade mati ala Map 1 -> respawn di tepian awal sungai.
    /// </summary>
    public class Map2RiverCurrentManager : MonoBehaviour
    {
        [Header("Referensi (Otomatis Dicari Jika Kosong / Dari DontDestroyOnLoad)")]
        public Transform player;
        public Camera mainCamera;
        public CameraMove cameraMove;
        public Volume postProcessVolume;
        public Material irisMaterial;
        public Map2WaterHeightfieldSim heightfield;
        public Map2WaterSplashVFX splashVFX;

        [Header("Batas Domain Sungai (Sesuai River_Surface)")]
        public float waterSurfaceY = 0.04f;
        public float riverMinX = -15.0f;
        public float riverMaxX = 50.0f;
        public float riverMinZ = -12.0f;
        public float riverMaxZ = 60.0f;

        [Header("Fisika Tenggelam (No-Swim Seperti Limbo / Little Nightmares)")]
        [Tooltip("Jeda alami melihat tubuh tenggelam pasif di bawah air sebelum layar mulai meredup hitam (detik)")]
        public float sinkWatchBeforeFadeSeconds = 0.65f;
        [Tooltip("Rasio gaya apung terhadap gravitasi saat tenggelam pasif (< 1.0 = tenggelam alami oleh gravitasi)")]
        public float submergedBuoyancyRatio = 0.45f;
        [Tooltip("Redaman viskositas air terhadap kecepatan tubuh saat tenggelam")]
        public float underwaterLinearDrag = 2.6f;
        public float underwaterQuadraticDrag = 0.45f;

        [Header("Animasi Fade Mati Ala Map 1 (DeathIrisSpotlight)")]
        public float deathDarkenDuration = 1.35f;
        public float deathMinExposure = -3.8f;
        public float deathDesaturation = -35f;
        [Range(0f, 0.5f)] public float spotlightStartNormalized = 0.15f;
        public float irisStartRadius = 1.85f;
        public float irisEndRadius = 0.42f;
        public float irisStartSoftness = 0.78f;
        public float irisEndSoftness = 0.50f;
        public float blackHoldBeforeRespawn = 0.35f;
        public float respawnRevealDuration = 1.15f;

        private static readonly int PropCenter = Shader.PropertyToID("_Center");
        private static readonly int PropRadius = Shader.PropertyToID("_Radius");
        private static readonly int PropSoftness = Shader.PropertyToID("_Softness");
        private static readonly int PropAspect = Shader.PropertyToID("_Aspect");
        private static readonly int PropDarkness = Shader.PropertyToID("_Darkness");

        private PlayerMovement playerMovement;
        private CharacterController playerController;
        private Animator playerAnimator;
        private PlayerAudioController playerAudio;
        private ColorAdjustments colorAdjustments;

        private Canvas fadeCanvas;
        private Image fadeImage;
        private Material runtimeIrisMat;

        private float savedExposure;
        private float savedSaturation;
        private bool hasCachedPostProcess;
        private float measuredCharHeight = 1.805f;
        private bool hasMeasuredCharHeight;
        private bool jumpHooked;

        private float wadeSplashCooldown;
        private float impactCooldown;
        private Vector3 lastTrackedPos;
        private bool hasLastTrackedPos;
        private bool wasFeetInWater;
        private bool wasAirborneInWater;
        private float peakFallSpeedBeforeWater;
        private bool isSubmergedDrowning;

        private readonly RaycastHit[] rayBuffer = new RaycastHit[12];

        private void Start()
        {
            EnsureSubsystems();
            ResolveReferences();
            BuildFadeOverlay();
        }

        private void OnDestroy()
        {
            UnhookJump();
            if (playerMovement != null)
            {
                playerMovement.ResetFluidPhysicsState();
            }
            if (runtimeIrisMat != null)
            {
                Destroy(runtimeIrisMat);
                runtimeIrisMat = null;
            }
        }

        private void EnsureSubsystems()
        {
            if (heightfield == null) heightfield = GetComponent<Map2WaterHeightfieldSim>();
            if (heightfield == null) heightfield = FindFirstObjectByType<Map2WaterHeightfieldSim>();
            if (heightfield == null) heightfield = gameObject.AddComponent<Map2WaterHeightfieldSim>();
            heightfield.baseWaterY = waterSurfaceY;

            if (splashVFX == null) splashVFX = GetComponent<Map2WaterSplashVFX>();
            if (splashVFX == null) splashVFX = FindFirstObjectByType<Map2WaterSplashVFX>();
            if (splashVFX == null) splashVFX = gameObject.AddComponent<Map2WaterSplashVFX>();
            splashVFX.InitializeSystems();
        }

        private void ResolveReferences()
        {
            if (player == null)
            {
                PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
                if (pm != null) player = pm.transform;
            }

            if (player != null)
            {
                if (playerMovement == null) playerMovement = player.GetComponent<PlayerMovement>();
                if (playerController == null) playerController = player.GetComponent<CharacterController>();
                if (playerAnimator == null) playerAnimator = player.GetComponent<Animator>();
                if (playerAudio == null) playerAudio = player.GetComponent<PlayerAudioController>();

                if (!jumpHooked && playerMovement != null)
                {
                    playerMovement.OnJumpTriggered += HandlePlayerJumpInWater;
                    jumpHooked = true;
                }

                if (!hasMeasuredCharHeight)
                {
                    MeasureCharacterHeight();
                }
            }

            if (mainCamera == null) mainCamera = Camera.main;
            if (cameraMove == null && mainCamera != null) cameraMove = mainCamera.GetComponent<CameraMove>();
        }

        private void UnhookJump()
        {
            if (jumpHooked && playerMovement != null)
            {
                playerMovement.OnJumpTriggered -= HandlePlayerJumpInWater;
                jumpHooked = false;
            }
        }

        private void HandlePlayerJumpInWater()
        {
            if (isSubmergedDrowning || player == null) return;
            Vector3 p = player.position;
            if (!IsInsideRiverXZ(p)) return;

            float liveWaterY = heightfield != null ? heightfield.SampleWaterHeight(p.x, p.z) : waterSurfaceY;
            if (p.y < liveWaterY - 0.02f)
            {
                Vector3 takeoffVel = playerMovement != null ? playerMovement.CurrentWorldVelocity : Vector3.up * 4.5f;
                takeoffVel.y = Mathf.Max(takeoffVel.y, 4.2f);
                if (splashVFX != null) splashVFX.EmitJumpTakeoffSplash(p, liveWaterY, takeoffVel);
                if (heightfield != null) heightfield.InjectSplashRing(p, 0.55f);
                PlayWaterSplash(0.65f);
            }
        }

        private void MeasureCharacterHeight()
        {
            if (player == null) return;
            float maxTop = 0f;
            Renderer[] rends = player.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null || !rends[i].enabled) continue;
                float top = rends[i].bounds.max.y - player.position.y;
                if (top > maxTop) maxTop = top;
            }
            if (maxTop >= 0.9f && maxTop <= 3.0f)
            {
                measuredCharHeight = maxTop;
                hasMeasuredCharHeight = true;
            }
            else if (playerController != null && playerController.height > 0.8f)
            {
                measuredCharHeight = playerController.height;
                hasMeasuredCharHeight = true;
            }
        }

        private bool IsInsideRiverXZ(Vector3 p)
        {
            return p.x >= riverMinX && p.x <= riverMaxX && p.z >= riverMinZ && p.z <= riverMaxZ;
        }

        private bool SampleTerrainGroundY(float x, float z, out float groundY)
        {
            int count = Physics.RaycastNonAlloc(
                new Vector3(x, waterSurfaceY + 12f, z),
                Vector3.down,
                rayBuffer,
                28f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestY = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider c = rayBuffer[i].collider;
                if (c == null) continue;
                if (player != null && (c.transform == player || c.transform.IsChildOf(player))) continue;
                if (rayBuffer[i].point.y > bestY)
                {
                    bestY = rayBuffer[i].point.y;
                    found = true;
                }
            }

            groundY = found ? bestY : waterSurfaceY + 1f;
            return found;
        }

        private void CachePostProcess()
        {
            if (postProcessVolume == null)
            {
                postProcessVolume = (cameraMove != null && cameraMove.postProcessVolume != null)
                    ? cameraMove.postProcessVolume
                    : FindAnyObjectByType<Volume>();
            }

            if (postProcessVolume != null && postProcessVolume.profile != null)
            {
                if (postProcessVolume.profile.TryGet(out colorAdjustments))
                {
                    if (!hasCachedPostProcess)
                    {
                        savedExposure = colorAdjustments.postExposure.value;
                        savedSaturation = colorAdjustments.saturation.value;
                        hasCachedPostProcess = true;
                    }
                }
            }
        }

        private void BuildFadeOverlay()
        {
            if (fadeCanvas != null) return;

            GameObject canvasGo = new GameObject("RiverDeathFade_Canvas");
            canvasGo.transform.SetParent(transform, false);

            fadeCanvas = canvasGo.AddComponent<Canvas>();
            fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            fadeCanvas.sortingOrder = 9990;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject imgGo = new GameObject("RiverDeathIrisOverlay");
            imgGo.transform.SetParent(canvasGo.transform, false);
            RectTransform rt = imgGo.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            fadeImage = imgGo.AddComponent<Image>();
            fadeImage.raycastTarget = false;
            fadeImage.color = Color.black;

            if (irisMaterial != null)
            {
                runtimeIrisMat = new Material(irisMaterial);
                fadeImage.material = runtimeIrisMat;
            }
            else
            {
                Shader s = Shader.Find("Custom/DeathIrisSpotlight");
                if (s != null)
                {
                    runtimeIrisMat = new Material(s);
                    fadeImage.material = runtimeIrisMat;
                }
            }

            SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
            fadeCanvas.gameObject.SetActive(false);
        }

        private void SetIris(Vector2 centerUV, float radius, float softness, float baseDarkness)
        {
            if (runtimeIrisMat != null)
            {
                float aspect = (Screen.height > 0) ? ((float)Screen.width / Screen.height) : 1.777f;
                runtimeIrisMat.SetVector(PropCenter, new Vector4(centerUV.x, centerUV.y, 0f, 0f));
                runtimeIrisMat.SetFloat(PropRadius, radius);
                runtimeIrisMat.SetFloat(PropSoftness, softness);
                runtimeIrisMat.SetFloat(PropAspect, aspect);
                runtimeIrisMat.SetFloat(PropDarkness, baseDarkness);
            }
            else if (fadeImage != null)
            {
                Color c = fadeImage.color;
                c.a = Mathf.Clamp01(baseDarkness);
                fadeImage.color = c;
            }
        }

        private void SetBrightnessProgress(float darkAmount01)
        {
            if (colorAdjustments == null) return;
            float clamped = Mathf.Clamp01(darkAmount01);
            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.postExposure.value = Mathf.Lerp(savedExposure, deathMinExposure, clamped);
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.saturation.value = Mathf.Lerp(savedSaturation, deathDesaturation, clamped);
        }

        private void Update()
        {
            if (isSubmergedDrowning) return;

            if (player == null || mainCamera == null)
            {
                ResolveReferences();
                if (player == null) return;
            }

            if (heightfield == null || splashVFX == null) EnsureSubsystems();
            if (playerMovement != null && !playerMovement.enabled) return;

            float dt = Time.deltaTime;
            Vector3 p = player.position;
            Vector3 worldVel = (hasLastTrackedPos && dt > 0.0001f) ? ((p - lastTrackedPos) / dt) : Vector3.zero;
            lastTrackedPos = p;
            hasLastTrackedPos = true;

            float liveWaterY = (heightfield != null && IsInsideRiverXZ(p))
                ? heightfield.SampleWaterHeight(p.x, p.z)
                : waterSurfaceY;

            bool inRiverXZ = IsInsideRiverXZ(p);
            float submergedDepth = inRiverXZ ? Mathf.Max(0f, liveWaterY - p.y) : 0f;
            bool feetInWater = inRiverXZ && submergedDepth > 0.03f;

            bool isGrounded = playerController != null && playerController.isGrounded;
            if (impactCooldown > 0f) impactCooldown -= dt;

            if (!isGrounded && worldVel.y < -0.5f)
            {
                peakFallSpeedBeforeWater = Mathf.Max(peakFallSpeedBeforeWater, -worldVel.y);
            }
            else if (isGrounded && !feetInWater)
            {
                peakFallSpeedBeforeWater = 0f;
            }

            // 1. Entry / Plunge / Jump-Landing Splash berbasis Energi Kinetik (E_k = 0.5 * v_y^2)
            bool enteredWaterFromAir = feetInWater && !wasFeetInWater;
            bool landedFromJumpInWater = feetInWater && wasAirborneInWater && isGrounded && peakFallSpeedBeforeWater > 2.2f;

            if ((enteredWaterFromAir || landedFromJumpInWater) && impactCooldown <= 0f)
            {
                float impactSpd = Mathf.Max(peakFallSpeedBeforeWater, Mathf.Abs(worldVel.y));
                if (impactSpd > 2.0f)
                {
                    float energy01 = Mathf.Clamp01((impactSpd * impactSpd) / 90.0f);
                    if (splashVFX != null) splashVFX.EmitImpactSplash(p, liveWaterY, impactSpd, worldVel);
                    if (heightfield != null) heightfield.InjectSplashRing(p, Mathf.Lerp(0.35f, 1.15f, energy01));
                    PlayWaterSplash(Mathf.Lerp(0.35f, 0.92f, energy01));
                    impactCooldown = 0.45f;
                }
                else if (enteredWaterFromAir)
                {
                    if (splashVFX != null) splashVFX.EmitRippleRing(new Vector3(p.x, liveWaterY, p.z), 0.36f, 1.05f, 0.28f);
                }
                peakFallSpeedBeforeWater = 0f;
            }
            wasFeetInWater = feetInWater;
            wasAirborneInWater = feetInWater && !isGrounded;

            // 2. Hitung fraksi terendam murni -> teruskan ke fisika fluida Newton di PlayerMovement
            float submergedFraction = feetInWater
                ? Mathf.Clamp01(submergedDepth / Mathf.Max(0.9f, measuredCharHeight))
                : 0f;

            if (playerMovement != null)
            {
                playerMovement.SetFluidPhysicsState(submergedFraction);
            }

            if (feetInWater)
            {
                // 3. Aturan No-Swim (Limbo / Little Nightmares):
                // Begitu mulut/wajah masuk di bawah permukaan air -> KUNCI kontrol segera (TIDAK bisa jalan-jalan di dasar sungai!)
                // lalu biarkan fisika fluida Newton (gravitasi + buoyancy + drag) menenggelamkan tubuh secara alami!
                float mouthY = p.y + measuredCharHeight * 0.78f;
                if (mouthY < liveWaterY - 0.02f)
                {
                    StartCoroutine(PhysicsSinkAndRespawnRoutine(worldVel));
                    return;
                }

                // Di air dangkal (wajah masih di atas air): riak & percikan halus berbasis energi kinetik v^2
                if (heightfield != null)
                {
                    heightfield.InjectBodyWake(p, worldVel, 0.45f, submergedFraction);
                }
                if (splashVFX != null)
                {
                    splashVFX.EmitVelocityWade(p, liveWaterY, worldVel, submergedFraction, dt);
                }

                float horizSpd = new Vector2(worldVel.x, worldVel.z).magnitude;
                if (horizSpd > 0.45f)
                {
                    wadeSplashCooldown -= dt;
                    if (wadeSplashCooldown <= 0f)
                    {
                        float k = Mathf.Clamp01((horizSpd * horizSpd) / 25.0f);
                        PlayWaterSplash(Mathf.Lerp(0.18f, 0.58f, k));
                        wadeSplashCooldown = Mathf.Lerp(0.62f, 0.32f, k);
                    }
                }
            }
        }

        /// <summary>
        /// Tenggelam murni secara fisika fluida Newton (tanpa bisa jalan di bawah air, tanpa gelembung sabun, tanpa animasi lari):
        /// kontrol langsung terkunci saat wajah terendam -> momentum masuk diredam air -> tubuh turun pasif oleh gravitasi vs buoyancy
        /// ke dasar sungai nyata -> fade mati ala Map 1 -> respawn di tepian awal sungai.
        /// </summary>
        private IEnumerator PhysicsSinkAndRespawnRoutine(Vector3 entryVel)
        {
            isSubmergedDrowning = true;
            ResolveReferences();
            CachePostProcess();
            BuildFadeOverlay();

            // 1. Kamera berhenti tenang & kontrol jalan dikunci seketika (tidak bisa jalan di dasar air!)
            if (cameraMove != null) cameraMove.isPlayerDead = true;
            if (playerMovement != null) playerMovement.enabled = false;

            if (playerAnimator != null)
            {
                playerAnimator.SetBool("isMoving", false);
                playerAnimator.SetBool("isFalling", false);
                playerAnimator.CrossFade("Idle_3", 0.18f);
            }

            // Riak tenang terakhir di permukaan saat tubuh masuk ke dalam air
            if (player != null)
            {
                float wy = heightfield != null ? heightfield.SampleWaterHeight(player.position.x, player.position.z) : waterSurfaceY;
                if (splashVFX != null) splashVFX.EmitRippleRing(new Vector3(player.position.x, wy, player.position.z), 0.55f, 1.45f, 0.40f);
            }

            // 2. Simulasi Fisika Newton Murni (gravitasi + gaya apung Archimedes + fluid drag) hingga menyentuh dasar sungai nyata
            Vector3 vel = entryVel;
            vel.x *= 0.45f;
            vel.z *= 0.45f;

            float watchElapsed = 0f;
            while (watchElapsed < sinkWatchBeforeFadeSeconds)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                watchElapsed += dt;

                StepUnderwaterPassivePhysics(ref vel, dt);
                yield return null;
            }

            // 3. Fade mati ala Map 1 (DeathIrisSpotlight + redup exposure) sambil tubuh tetap mengikuti fisika pasif
            Vector2 lastViewportPos = GetPlayerViewportCenter();
            if (fadeCanvas != null) fadeCanvas.gameObject.SetActive(true);
            float fadeElapsed = 0f;
            while (fadeElapsed < deathDarkenDuration)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                fadeElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(fadeElapsed / Mathf.Max(0.1f, deathDarkenDuration));

                StepUnderwaterPassivePhysics(ref vel, dt);

                float brightnessT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f));
                SetBrightnessProgress(brightnessT);

                float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(t / 0.48f));
                float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, t));
                float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

                float spotT = Mathf.InverseLerp(spotlightStartNormalized, 0.92f, t);
                float radiusCurve = Mathf.SmoothStep(0f, 1f, spotT);
                float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
                float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

                SetIris(lastViewportPos, radius, softness, baseDark);
                yield return null;
            }

            SetBrightnessProgress(1f);
            SetIris(lastViewportPos, irisEndRadius, irisEndSoftness, 1f);

            if (blackHoldBeforeRespawn > 0f)
            {
                yield return new WaitForSecondsRealtime(blackHoldBeforeRespawn);
            }

            // 4. Respawn di kotak ZonaCheckpoint aktif + pulihkan kamera & kontrol
            RespawnAtCheckpoint();
            yield return new WaitForSecondsRealtime(0.12f);

            // 5. Reverse iris reveal ala Map 1
            float revealElapsed = 0f;
            while (revealElapsed < respawnRevealDuration)
            {
                revealElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(revealElapsed / Mathf.Max(0.1f, respawnRevealDuration));
                float r = 1f - t;

                Vector2 center = GetPlayerViewportCenter();

                float spotR = Mathf.InverseLerp(spotlightStartNormalized, 0.92f, r);
                float radiusCurve = Mathf.SmoothStep(0f, 1f, spotR);
                float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
                float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

                float brightnessDark = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r / 0.75f));
                SetBrightnessProgress(brightnessDark);

                float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(r / 0.48f));
                float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, r));
                float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

                SetIris(center, radius, softness, baseDark);
                yield return null;
            }

            SetBrightnessProgress(0f);
            SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
            if (fadeCanvas != null) fadeCanvas.gameObject.SetActive(false);

            isSubmergedDrowning = false;
        }

        private void StepUnderwaterPassivePhysics(ref Vector3 vel, float dt)
        {
            if (player == null || playerController == null || !playerController.enabled) return;

            // Gravitasi vs Gaya Apung Archimedes + Hambatan Fluida Kuadratik & Linear
            float netGravity = -9.81f * (1f - submergedBuoyancyRatio);
            float vertDrag = -vel.y * Mathf.Abs(vel.y) * underwaterQuadraticDrag - vel.y * underwaterLinearDrag;
            vel.y += (netGravity + vertDrag) * dt;

            // Redaman horizontal fluida (momentum masuk melambat alami sampai diam)
            float hDamp = Mathf.Exp(-underwaterLinearDrag * dt);
            vel.x *= hDamp;
            vel.z *= hDamp;

            CollisionFlags col = playerController.Move(vel * dt);
            if ((col & CollisionFlags.Below) != 0 && vel.y < 0f)
            {
                vel.y = 0f;
            }
        }

        private void RespawnAtCheckpoint()
        {
            hasLastTrackedPos = false;
            wasFeetInWater = false;
            wasAirborneInWater = false;
            peakFallSpeedBeforeWater = 0f;

            Vector3 targetPos = player != null ? player.position : Vector3.zero;
            Quaternion targetRot = Quaternion.Euler(0f, 90f, 0f);

            string curScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (ZonaCheckpoint.TryResolveRespawn(curScene, out Vector3 cpPos, out Quaternion cpRot))
            {
                targetPos = cpPos;
                targetRot = cpRot;
            }
            else
            {
                GameObject sp = GameObject.Find("Map2_SpawnPoint");
                if (sp != null)
                {
                    targetPos = sp.transform.position;
                    targetRot = sp.transform.rotation;
                    if (ZonaCheckpoint.CariTinggiTanahAman(targetPos, out float safeY))
                    {
                        targetPos.y = safeY + 0.04f;
                    }
                }
            }

            if (player != null)
            {
                if (playerController != null) playerController.enabled = false;
                player.position = targetPos;
                player.rotation = targetRot;
                if (playerController != null) playerController.enabled = true;
            }

            if (playerMovement != null)
            {
                playerMovement.ResetFluidPhysicsState();
                playerMovement.ForceFallingState(false);
                playerMovement.enabled = true;
            }

            if (playerAnimator != null)
            {
                playerAnimator.SetBool("isFalling", false);
                playerAnimator.SetBool("isMoving", false);
                playerAnimator.SetFloat("runSpeed", 1f);
                playerAnimator.CrossFade("Idle_3", 0.05f);
            }

            if (cameraMove != null)
            {
                cameraMove.SnapToTargetImmediate();
            }
        }

        private Vector2 GetPlayerViewportCenter()
        {
            if (mainCamera == null || player == null) return new Vector2(0.5f, 0.5f);
            Vector3 vp = mainCamera.WorldToViewportPoint(player.position + Vector3.up * (measuredCharHeight * 0.55f));
            if (vp.z < 0f) return new Vector2(0.5f, 0.5f);
            return new Vector2(Mathf.Clamp(vp.x, 0.04f, 0.96f), Mathf.Clamp(vp.y, 0.04f, 0.96f));
        }

        private void PlayWaterSplash(float volumeScale)
        {
            if (playerAudio == null || playerAudio.waterClips == null || playerAudio.waterClips.Length == 0)
                return;
            if (playerAudio.foleySource == null) return;

            AudioClip clip = playerAudio.waterClips[Random.Range(0, playerAudio.waterClips.Length)];
            if (clip == null) return;

            playerAudio.foleySource.pitch = Random.Range(0.84f, 1.06f);
            playerAudio.foleySource.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * 0.85f);
        }
    }
}
