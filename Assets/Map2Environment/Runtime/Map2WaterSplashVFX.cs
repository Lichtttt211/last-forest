using UnityEngine;

namespace Map2Environment
{
    /// <summary>
    /// Sistem partikel air berbasis Energi Kinetik (E_k = 0.5 * v^2) untuk Map 2:
    /// - Jalan pelan (E_k kecil): TIDAK ada kabut besar / semburan jet; hanya riak permukaan tipis + 1-2 butiran air kecil di mata kaki.
    /// - Lari cepat (E_k sedang): butiran percikan halus sedikit lebih aktif mengikuti arah langkah.
    /// - Loncat / Jatuh dari ketinggian (E_k tinggi): mahkota percikan butiran air tajam + semprotan tipis + cincin riak konsentris yang menjalar.
    /// - Tanpa gelembung balon/sabun yang melayang ke udara.
    /// </summary>
    public class Map2WaterSplashVFX : MonoBehaviour
    {
        [Header("Kalibrasi Visual Halus & Natural (Map 2 Moonlit Water)")]
        public Color dropletColor = new Color(0.68f, 0.84f, 0.94f, 0.78f);
        public Color sprayMistColor = new Color(0.45f, 0.68f, 0.80f, 0.22f);
        public Color rippleRingColor = new Color(0.55f, 0.78f, 0.90f, 0.36f);

        private ParticleSystem dropletsPS;
        private ParticleSystem mistSprayPS;
        private ParticleSystem rippleRingsPS;

        private Texture2D dropletTex;
        private Texture2D mistTex;
        private Texture2D ringTex;

        private Material dropletMat;
        private Material mistMat;
        private Material ringMat;

        private bool isInitialized;
        private float walkDropAccumulator;
        private float walkRingCooldown;

        private void Awake()
        {
            InitializeSystems();
        }

        private void OnDestroy()
        {
            DestroySafe(dropletMat);
            DestroySafe(mistMat);
            DestroySafe(ringMat);
            DestroySafe(dropletTex);
            DestroySafe(mistTex);
            DestroySafe(ringTex);
        }

        private static void DestroySafe(Object obj)
        {
            if (obj != null) Destroy(obj);
        }

        public void InitializeSystems()
        {
            if (isInitialized) return;

            Shader splashShader = Shader.Find("Map2/Water Splash Particle");
            if (splashShader == null) splashShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (splashShader == null) splashShader = Shader.Find("Sprites/Default");

            dropletTex = CreateRadialSoftTex(64, 2.2f);
            mistTex = CreateRadialSoftTex(64, 1.3f);
            ringTex = CreateThinRingTex(128);

            dropletMat = CreateParticleMat(splashShader, dropletTex, "Map2_WaterDroplet_Mat");
            mistMat = CreateParticleMat(splashShader, mistTex, "Map2_WaterMist_Mat");
            ringMat = CreateParticleMat(splashShader, ringTex, "Map2_WaterRing_Mat");

            dropletsPS = CreateDropletsSystem();
            mistSprayPS = CreateMistSpraySystem();
            rippleRingsPS = CreateRippleRingsSystem();

            isInitialized = true;
        }

        private Material CreateParticleMat(Shader shader, Texture2D tex, string matName)
        {
            Material m = new Material(shader);
            m.name = matName;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            m.renderQueue = 3020;
            return m;
        }

        private ParticleSystem CreateDropletsSystem()
        {
            GameObject go = new GameObject("VFX_WaterDroplets");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1.85f;
            main.maxParticles = 240;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.055f);
            main.startColor = dropletColor;

            var emission = ps.emission;
            emission.enabled = false;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.9f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.75f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sc = new AnimationCurve(
                new Keyframe(0f, 0.8f),
                new Keyframe(0.25f, 1.0f),
                new Keyframe(1f, 0.2f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.material = dropletMat;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.045f;
            pr.lengthScale = 1.05f;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            return ps;
        }

        private ParticleSystem CreateMistSpraySystem()
        {
            GameObject go = new GameObject("VFX_WaterMistSpray");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.35f;
            main.maxParticles = 60;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = sprayMistColor;

            var emission = ps.emission;
            emission.enabled = false;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.65f, 0.82f, 0.92f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.70f, 0.20f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sc = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(1f, 1.55f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.material = mistMat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            return ps;
        }

        private ParticleSystem CreateRippleRingsSystem()
        {
            GameObject go = new GameObject("VFX_SurfaceRippleRings");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            main.maxParticles = 60;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startColor = rippleRingColor;

            var emission = ps.emission;
            emission.enabled = false;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.55f, 0.78f, 0.90f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.12f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(g);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sc = new AnimationCurve(
                new Keyframe(0f, 0.30f),
                new Keyframe(0.5f, 1.75f),
                new Keyframe(1f, 3.40f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.material = ringMat;
            pr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;

            return ps;
        }

        // ==================== KINETIC-ENERGY DRIVEN EMISSION API (E_k = 0.5 * v^2) ====================

        /// <summary>
        /// Jalan/lari di air dangkal: murni proporsional terhadap Energi Kinetik E_k ~ v^2.
        /// Jalan pelan hanya memunculkan cincin riak permukaan tipis & 1-2 titik air halus (NOL kabut besar / jet!).
        /// </summary>
        public void EmitVelocityWade(Vector3 worldPos, float waterY, Vector3 horizontalVel, float submerged01, float dt)
        {
            if (!isInitialized) InitializeSystems();

            float speed = new Vector2(horizontalVel.x, horizontalVel.z).magnitude;
            if (speed < 0.25f)
            {
                walkDropAccumulator = 0f;
                return;
            }

            // Energi kinetik ternormalisasi: jalan pelan (1.8 m/s) -> ~0.09, lari cepat (5.5 m/s) -> ~0.84
            float kinetic01 = Mathf.Clamp01((speed * speed) / 36.0f);
            Vector3 surfaceOrigin = new Vector3(worldPos.x, waterY + 0.02f, worldPos.z);

            // 1. Cincin riak permukaan halus tiap beberapa langkah
            walkRingCooldown -= dt;
            if (walkRingCooldown <= 0f)
            {
                float ringSize = Mathf.Lerp(0.32f, 0.58f, kinetic01);
                EmitRippleRing(surfaceOrigin, ringSize, Mathf.Lerp(0.95f, 1.45f, kinetic01), Mathf.Lerp(0.24f, 0.48f, kinetic01));
                walkRingCooldown = Mathf.Lerp(0.42f, 0.18f, kinetic01);
            }

            // 2. Butiran air kecil HANYA jika bergerak cukup cepat (skala kuadratik v^2, tidak ada semburan besar saat jalan!)
            if (speed < 1.25f) return;

            float dropRate = Mathf.Lerp(2.5f, 18.0f, kinetic01);
            walkDropAccumulator += dropRate * dt;
            int count = Mathf.FloorToInt(walkDropAccumulator);
            if (count <= 0) return;
            walkDropAccumulator -= count;
            count = Mathf.Min(count, 4);

            Vector3 moveDir = new Vector3(horizontalVel.x, 0f, horizontalVel.z).normalized;
            Vector3 sideDir = Vector3.Cross(Vector3.up, moveDir);

            for (int i = 0; i < count; i++)
            {
                float sideSign = (Random.value < 0.5f) ? -1f : 1f;
                Vector3 vel = moveDir * (speed * Random.Range(0.15f, 0.35f))
                            + sideDir * (sideSign * Random.Range(0.18f, 0.55f) * (0.4f + kinetic01))
                            + Vector3.up * (Random.Range(0.45f, 1.35f) * (0.35f + kinetic01 * 0.85f));

                var ep = new ParticleSystem.EmitParams();
                ep.position = surfaceOrigin + new Vector3(Random.Range(-0.18f, 0.18f), 0.01f, Random.Range(-0.18f, 0.18f));
                ep.velocity = vel;
                ep.startSize = Random.Range(0.018f, 0.036f) * Mathf.Lerp(0.8f, 1.25f, kinetic01);
                ep.startLifetime = Random.Range(0.18f, 0.36f);
                ep.startColor = new Color(dropletColor.r, dropletColor.g, dropletColor.b, Mathf.Lerp(0.35f, 0.72f, kinetic01));
                dropletsPS.Emit(ep, 1);
            }
        }

        /// <summary>
        /// Percikan halus saat meloncat keluar dari air.
        /// </summary>
        public void EmitJumpTakeoffSplash(Vector3 worldPos, float waterY, Vector3 takeoffVel)
        {
            if (!isInitialized) InitializeSystems();

            Vector3 origin = new Vector3(worldPos.x, waterY + 0.02f, worldPos.z);
            float vy = Mathf.Clamp(Mathf.Abs(takeoffVel.y), 2.0f, 9.0f);
            float energy = Mathf.Clamp01((vy * vy) / 64.0f);

            int count = Mathf.RoundToInt(Mathf.Lerp(8f, 18f, energy));
            for (int i = 0; i < count; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float radial = Random.Range(0.25f, 0.95f) * (0.5f + energy * 0.6f);
                Vector3 vel = new Vector3(Mathf.Cos(ang) * radial, Random.Range(0.95f, 2.5f) * (0.5f + energy * 0.6f), Mathf.Sin(ang) * radial);
                vel.x += takeoffVel.x * 0.25f;
                vel.z += takeoffVel.z * 0.25f;

                var ep = new ParticleSystem.EmitParams();
                ep.position = origin + new Vector3(Mathf.Cos(ang) * 0.18f, 0.02f, Mathf.Sin(ang) * 0.18f);
                ep.velocity = vel;
                ep.startSize = Random.Range(0.024f, 0.048f);
                ep.startLifetime = Random.Range(0.24f, 0.45f);
                dropletsPS.Emit(ep, 1);
            }

            EmitRippleRing(origin, Mathf.Lerp(0.45f, 0.75f, energy), 1.35f, Mathf.Lerp(0.35f, 0.60f, energy));
        }

        /// <summary>
        /// Percikan tumbukan jatuh/terjun ke air — murni mengikuti Energi Kinetik E_k = 0.5 * v_y^2!
        /// </summary>
        public void EmitImpactSplash(Vector3 worldPos, float waterY, float downwardImpactSpeed, Vector3 horizontalVel)
        {
            if (!isInitialized) InitializeSystems();

            Vector3 origin = new Vector3(worldPos.x, waterY + 0.03f, worldPos.z);
            // Energi kinetik kuadratik: jatuh pelan (2.5 m/s) -> 0.06, jatuh tinggi dari tebing (10 m/s) -> 1.0
            float energy = Mathf.Clamp01((downwardImpactSpeed * downwardImpactSpeed) / 100.0f);
            float eCurve = Mathf.Pow(energy, 0.75f);

            int dropCount = Mathf.RoundToInt(Mathf.Lerp(10f, 52f, eCurve));
            for (int i = 0; i < dropCount; i++)
            {
                float ang = (i / (float)dropCount) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                bool centralJet = (i % 5 == 0);
                float radialSpd = centralJet
                    ? Random.Range(0.15f, 0.65f)
                    : Random.Range(0.55f, 2.45f) * Mathf.Lerp(0.40f, 1.25f, eCurve);
                float upSpd = centralJet
                    ? Random.Range(1.8f, 4.4f) * Mathf.Lerp(0.45f, 1.25f, eCurve)
                    : Random.Range(1.1f, 3.3f) * Mathf.Lerp(0.40f, 1.20f, eCurve);

                Vector3 vel = new Vector3(
                    Mathf.Cos(ang) * radialSpd + horizontalVel.x * 0.20f,
                    upSpd,
                    Mathf.Sin(ang) * radialSpd + horizontalVel.z * 0.20f);

                var ep = new ParticleSystem.EmitParams();
                ep.position = origin + new Vector3(Mathf.Cos(ang) * Random.Range(0.05f, 0.26f), 0.02f, Mathf.Sin(ang) * Random.Range(0.05f, 0.26f));
                ep.velocity = vel;
                ep.startSize = Random.Range(0.028f, 0.068f) * Mathf.Lerp(0.75f, 1.25f, eCurve);
                ep.startLifetime = Random.Range(0.30f, 0.65f);
                dropletsPS.Emit(ep, 1);
            }

            // Kabut semprotan tipis HANYA muncul pada tumbukan sedang–tinggi (bukan langkah biasa!)
            if (energy > 0.16f)
            {
                int mistCount = Mathf.RoundToInt(Mathf.Lerp(3f, 9f, eCurve));
                for (int i = 0; i < mistCount; i++)
                {
                    float ang = Random.Range(0f, Mathf.PI * 2f);
                    var mp = new ParticleSystem.EmitParams();
                    mp.position = origin + new Vector3(Mathf.Cos(ang) * 0.20f, 0.08f, Mathf.Sin(ang) * 0.20f);
                    mp.velocity = new Vector3(Mathf.Cos(ang) * Random.Range(0.25f, 0.85f), Random.Range(0.75f, 1.95f) * eCurve, Mathf.Sin(ang) * Random.Range(0.25f, 0.85f));
                    mp.startSize = Random.Range(0.24f, 0.48f) * (0.7f + eCurve * 0.5f);
                    mistSprayPS.Emit(mp, 1);
                }
            }

            // Cincin riak konsentris halus yang melebar di permukaan air
            EmitRippleRing(origin, Mathf.Lerp(0.50f, 1.05f, eCurve), Mathf.Lerp(1.15f, 1.85f, eCurve), Mathf.Lerp(0.32f, 0.68f, eCurve));
            if (energy > 0.22f)
            {
                EmitRippleRing(origin + Vector3.up * 0.004f, Mathf.Lerp(0.32f, 0.68f, eCurve), Mathf.Lerp(0.95f, 1.45f, eCurve), Mathf.Lerp(0.25f, 0.50f, eCurve));
            }
        }

        public void EmitRippleRing(Vector3 surfacePos, float startSize, float lifetime, float alphaScale = 0.45f)
        {
            if (!isInitialized) InitializeSystems();
            var rp = new ParticleSystem.EmitParams();
            rp.position = new Vector3(surfacePos.x, surfacePos.y + 0.012f, surfacePos.z);
            rp.velocity = Vector3.zero;
            rp.startSize = startSize;
            rp.startLifetime = lifetime;
            rp.startColor = new Color(rippleRingColor.r, rippleRingColor.g, rippleRingColor.b, Mathf.Clamp01(alphaScale));
            rippleRingsPS.Emit(rp, 1);
        }

        // ==================== PROCEDURAL SOFT PARTICLE TEXTURES ====================

        private static Texture2D CreateRadialSoftTex(int size, float power)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float inv = 2f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), power);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateThinRingTex(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[size * size];
            float inv = 2f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    // Cincin tipis elegan seperti riak tegangan permukaan air sungguhan
                    float ring1 = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.055f, 2f));
                    float ring2 = Mathf.Exp(-Mathf.Pow((r - 0.56f) / 0.045f, 2f)) * 0.35f;
                    float edgeFade = 1f - Mathf.SmoothStep(0.88f, 1.0f, r);
                    float a = Mathf.Clamp01((ring1 + ring2) * edgeFade);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
