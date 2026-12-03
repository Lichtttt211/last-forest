using System.Collections;
using UnityEngine;

namespace HangingCageTrap
{
    /// <summary>
    /// Mengatur efek suara (tali putus, derit tali menggantung, hempasan angin jatuh, dentuman keras kandang),
    /// ledakan asap debu tanah saat kandang menghantam tanah, serta memicu Game Over ala Little Nightmares 2
    /// begitu Aru terperangkap di dalam kurungan.
    /// </summary>
    [DisallowMultipleComponent]
    public class HangingCageTrapEffects : MonoBehaviour
    {
        [Header("Referensi Jebakan & Player (Otomatis Dicari)")]
        public HangingCageDropTrap dropTrap;
        public TripwireTrigger tripwire;
        public Transform player;
        public BridgeDeathManager deathManager;

        [Header("Audio Jebakan (Dari OpenGameArt)")]
        public AudioClip ropeCreakLoopClip;
        public AudioClip tripwireSnapClip;
        public AudioClip woodCrackClip;
        public AudioClip cageDropWhooshClip;
        public AudioClip cageCrashHeavyClip;
        public AudioClip cageMetalSlamClip;
        public AudioClip cageWoodSlamClip;

        [Header("Volume Audio")]
        [Range(0f, 1f)] public float creakLoopVolume = 0.10f;
        [Range(0f, 2f)] public float snapVolume = 0.90f;
        [Range(0f, 2f)] public float whooshVolume = 0.65f;
        [Range(0f, 2f)] public float slamVolume = 1.0f;

        [Header("Efek Asap Debu Tanah (Particle System)")]
        public ParticleSystem dustSmokePS;
        public ParticleSystem dustWaveRingPS;
        public ParticleSystem dirtGritPS;

        [Header("Game Over (Respawn Otomatis Mengikuti Kotak ZonaCheckpoint)")]
        [Tooltip("Radius horizontal dalam kandang untuk mendeteksi Aru terperangkap")]
        public float trapCaptureHalfExtent = 0.96f;
        [Tooltip("Jeda sebelum layar meredup mati (0 = langsung tepat saat kurungan menghantam tanah)")]
        public float deathTriggerDelay = 0f;

        private AudioSource sfxSource;
        private AudioSource whooshSource;
        private AudioSource creakLoopSource;
        private bool deathTriggeredForThisDrop;

        private void Awake()
        {
            if (dropTrap == null) dropTrap = GetComponent<HangingCageDropTrap>();
            if (tripwire == null && transform.parent != null)
                tripwire = transform.parent.GetComponentInChildren<TripwireTrigger>();
            if (tripwire == null)
                tripwire = FindFirstObjectByType<TripwireTrigger>();
            if (deathManager == null)
                deathManager = FindFirstObjectByType<BridgeDeathManager>();
            if (player == null)
            {
                PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
                if (pm != null) player = pm.transform;
            }

            SetupAudioSources();
        }

        private void SetupAudioSources()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0.15f;
            sfxSource.minDistance = 8f;
            sfxSource.maxDistance = 35f;

            // Source terpisah khusus whoosh jatuh agar LANGSUNG berhenti tepat saat kandang menghantam tanah (tidak mendesis 5 detik!)
            whooshSource = gameObject.AddComponent<AudioSource>();
            whooshSource.playOnAwake = false;
            whooshSource.loop = false;
            whooshSource.spatialBlend = 0.15f;
            whooshSource.minDistance = 8f;
            whooshSource.maxDistance = 35f;

            // Child object terpisah untuk loop derit tali + LowPassFilter agar bebas noise desis rekaman
            GameObject creakObj = new GameObject("CageRopeCreakAudio");
            creakObj.transform.SetParent(transform, false);
            creakLoopSource = creakObj.AddComponent<AudioSource>();
            creakLoopSource.playOnAwake = false;
            creakLoopSource.loop = true;
            creakLoopSource.spatialBlend = 0.95f;
            creakLoopSource.rolloffMode = AudioRolloffMode.Linear;
            creakLoopSource.minDistance = 1.5f;
            creakLoopSource.maxDistance = 8.5f;
            creakLoopSource.volume = creakLoopVolume;
            creakLoopSource.pitch = 0.88f;
            creakLoopSource.clip = ropeCreakLoopClip;

            AudioLowPassFilter creakFilter = creakObj.AddComponent<AudioLowPassFilter>();
            creakFilter.cutoffFrequency = 1500f;
        }

        private void OnEnable()
        {
            if (tripwire != null)
                tripwire.onTripwireSnapped.AddListener(OnTripwireSnapped);
            if (dropTrap != null)
            {
                dropTrap.onDropStarted.AddListener(OnCageDropStarted);
                dropTrap.onTrapLanded.AddListener(OnCageSlammedGround);
            }
        }

        private void OnDisable()
        {
            if (tripwire != null)
                tripwire.onTripwireSnapped.RemoveListener(OnTripwireSnapped);
            if (dropTrap != null)
            {
                dropTrap.onDropStarted.RemoveListener(OnCageDropStarted);
                dropTrap.onTrapLanded.RemoveListener(OnCageSlammedGround);
            }
        }

        private void Start()
        {
            if (creakLoopSource != null && creakLoopSource.clip != null && (dropTrap == null || !dropTrap.IsTriggered))
            {
                creakLoopSource.Play();
            }
        }

        private void OnTripwireSnapped()
        {
            deathTriggeredForThisDrop = false;

            if (creakLoopSource != null && creakLoopSource.isPlaying)
                creakLoopSource.Stop();

            if (sfxSource != null)
            {
                if (tripwireSnapClip != null)
                {
                    sfxSource.pitch = 1.05f;
                    sfxSource.PlayOneShot(tripwireSnapClip, snapVolume);
                }
                if (woodCrackClip != null)
                {
                    sfxSource.pitch = 0.94f;
                    sfxSource.PlayOneShot(woodCrackClip, snapVolume * 0.70f);
                }
            }
        }

        private void OnCageDropStarted()
        {
            if (creakLoopSource != null && creakLoopSource.isPlaying)
                creakLoopSource.Stop();

            if (whooshSource != null && cageDropWhooshClip != null)
            {
                whooshSource.Stop();
                whooshSource.clip = cageDropWhooshClip;
                whooshSource.volume = whooshVolume;
                whooshSource.pitch = 0.92f;
                whooshSource.time = 0f;
                whooshSource.Play();
            }
        }

        private void OnCageSlammedGround()
        {
            // Hentikan segera suara whoosh jatuh tepat saat kandang menyentuh tanah agar tidak tersisa desis panjang!
            if (whooshSource != null && whooshSource.isPlaying)
                whooshSource.Stop();

            // 1. Layer 3 suara hantaman berat (Crash + Besi Berkarat + Rangka Kayu Berat)
            if (sfxSource != null)
            {
                if (cageCrashHeavyClip != null)
                {
                    sfxSource.pitch = 0.82f;
                    sfxSource.PlayOneShot(cageCrashHeavyClip, slamVolume);
                }
                if (cageMetalSlamClip != null)
                {
                    sfxSource.pitch = 0.88f;
                    sfxSource.PlayOneShot(cageMetalSlamClip, slamVolume * 0.95f);
                }
                if (cageWoodSlamClip != null)
                {
                    sfxSource.pitch = 0.76f;
                    sfxSource.PlayOneShot(cageWoodSlamClip, slamVolume * 0.95f);
                }
            }

            // 2. Ledakan asap debu tanah & serpihan tanah di sekeliling bingkai bawah kurungan
            PlayGroundDustBurst();

            // 3. Cek apakah Aru terperangkap di dalam kurungan -> LANGSUNG duduk menunduk & animasi mati tanpa jeda!
            if (!deathTriggeredForThisDrop && IsPlayerInsideCage())
            {
                deathTriggeredForThisDrop = true;
                PlayerMovement pm = player != null ? player.GetComponent<PlayerMovement>() : null;
                if (pm != null) pm.SetTrappedSitting(true);

                if (deathTriggerDelay <= 0.001f)
                {
                    if (deathManager == null)
                        deathManager = FindFirstObjectByType<BridgeDeathManager>();
                    if (deathManager != null)
                        deathManager.TriggerTrapDeath(ResetAllTrapState);
                }
                else
                {
                    StartCoroutine(TriggerTrappedGameOverRoutine());
                }
            }
        }

        private void PlayGroundDustBurst()
        {
            Vector3 impactCenter = new Vector3(transform.position.x, transform.position.y + 0.08f, transform.position.z);

            if (dustSmokePS != null)
            {
                dustSmokePS.transform.position = impactCenter;
                dustSmokePS.Clear();
                dustSmokePS.Play();
            }
            if (dustWaveRingPS != null)
            {
                dustWaveRingPS.transform.position = impactCenter;
                dustWaveRingPS.Clear();
                dustWaveRingPS.Play();
            }
            if (dirtGritPS != null)
            {
                dirtGritPS.transform.position = impactCenter;
                dirtGritPS.Clear();
                dirtGritPS.Play();
            }
        }

        private bool IsPlayerInsideCage()
        {
            if (player == null) return false;
            Vector3 cagePos = transform.position;
            Vector3 p = player.position;

            float dx = Mathf.Abs(p.x - cagePos.x);
            float dz = Mathf.Abs(p.z - cagePos.z);
            bool withinFootprint = dx <= trapCaptureHalfExtent && dz <= trapCaptureHalfExtent;
            bool underRoof = p.y <= cagePos.y + 1.55f && p.y >= cagePos.y - 1.0f;
            return withinFootprint && underRoof;
        }

        private IEnumerator TriggerTrappedGameOverRoutine()
        {
            if (deathTriggerDelay > 0f)
                yield return new WaitForSeconds(deathTriggerDelay);

            if (deathManager == null)
                deathManager = FindFirstObjectByType<BridgeDeathManager>();

            if (deathManager != null)
            {
                deathManager.TriggerTrapDeath(ResetAllTrapState);
            }
        }

        private void ResetAllTrapState()
        {
            deathTriggeredForThisDrop = false;

            if (whooshSource != null && whooshSource.isPlaying) whooshSource.Stop();
            if (sfxSource != null && sfxSource.isPlaying) sfxSource.Stop();
            if (dustSmokePS != null) dustSmokePS.Clear();
            if (dustWaveRingPS != null) dustWaveRingPS.Clear();
            if (dirtGritPS != null) dirtGritPS.Clear();

            if (tripwire != null)
                tripwire.ResetTripwire();
            else if (dropTrap != null)
                dropTrap.ResetTrap();

            if (creakLoopSource != null && creakLoopSource.clip != null && !creakLoopSource.isPlaying)
                creakLoopSource.Play();
        }
    }
}
