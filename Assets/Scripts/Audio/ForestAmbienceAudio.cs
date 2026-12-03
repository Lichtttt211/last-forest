using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Mengatur suasana ambient hutan malam (angin dingin + jangkrik malam tipis)
/// dengan efek teredam alami saat berada di dalam Rumah_Aru (Map 1),
/// hembusan angin lebih dalam saat di jurang jembatan (Map 1),
/// serta aliran air sungai alami saat berada di dekat sungai Map 2.
/// </summary>
public class ForestAmbienceAudio : MonoBehaviour
{
    [Header("Klip Ambient Hutan Malam")]
    public AudioClip forestWindLoop;
    public AudioClip nightCricketsLoop;

    [Header("Ambient Sungai Map 2 (Opsional — Real CC0 Clip)")]
    public AudioClip riverWaterLoop;
    public bool enableRiverAmbience = false;
    public float riverZoneMinX = -26f;
    public float riverZoneMaxX = 56f;
    public float riverFadeMargin = 22f;
    [Range(0f, 1f)] public float riverMaxVolume = 0.22f;

    [Header("Volume Luar Ruangan (Hutan)")]
    [Range(0f, 1f)] public float outdoorWindVolume = 0.032f;
    [Range(0f, 1f)] public float bridgeChasmWindVolume = 0.048f;
    [Range(0f, 1f)] public float outdoorCricketsVolume = 0.028f;

    [Header("Volume & Redaman Dalam Rumah")]
    [Range(0f, 1f)] public float indoorWindVolume = 0.008f;
    [Range(0f, 1f)] public float indoorCricketsVolume = 0.004f;
    public float indoorLowPassCutoff = 340f;
    public float outdoorLowPassCutoff = 22000f;
    public float transitionSpeed = 2.4f;

    [Header("Referensi (Otomatis Dicari Jika Kosong)")]
    public CameraMove cameraMove;
    public SlidingShojiDoor frontDoor;
    public Transform player;

    private AudioSource windSource;
    private AudioSource cricketsSource;
    private AudioSource riverSource;
    private AudioLowPassFilter windFilter;
    private AudioLowPassFilter cricketsFilter;
    private bool isMap2Scene;

    private void Awake()
    {
        isMap2Scene = SceneManager.GetActiveScene().name == "Map2_Showcase";
        if (isMap2Scene)
        {
            enableRiverAmbience = true;
            if (riverWaterLoop == null)
                riverWaterLoop = Resources.Load<AudioClip>("Audio/Map2/Ambience/river_water_loop");
        }

        ResolveReferences();
        SetupSources();
    }

    private void ResolveReferences()
    {
        if (cameraMove == null) cameraMove = FindFirstObjectByType<CameraMove>();
        if (frontDoor == null && !isMap2Scene) frontDoor = FindFirstObjectByType<SlidingShojiDoor>();
        if (player == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) player = pm.transform;
        }
    }

    private void SetupSources()
    {
        GameObject windChild = new GameObject("Ambience_ForestWind");
        windChild.transform.SetParent(transform, false);
        windSource = windChild.AddComponent<AudioSource>();
        windSource.clip = forestWindLoop;
        windSource.loop = true;
        windSource.playOnAwake = false;
        windSource.spatialBlend = 0f;
        windSource.volume = isMap2Scene ? outdoorWindVolume : indoorWindVolume;
        windFilter = windChild.AddComponent<AudioLowPassFilter>();
        windFilter.cutoffFrequency = isMap2Scene ? outdoorLowPassCutoff : indoorLowPassCutoff;

        GameObject cricketsChild = new GameObject("Ambience_NightCrickets");
        cricketsChild.transform.SetParent(transform, false);
        cricketsSource = cricketsChild.AddComponent<AudioSource>();
        cricketsSource.clip = nightCricketsLoop;
        cricketsSource.loop = true;
        cricketsSource.playOnAwake = false;
        cricketsSource.spatialBlend = 0f;
        cricketsSource.volume = isMap2Scene ? outdoorCricketsVolume : indoorCricketsVolume;
        cricketsSource.pitch = 0.92f;
        cricketsFilter = cricketsChild.AddComponent<AudioLowPassFilter>();
        cricketsFilter.cutoffFrequency = isMap2Scene ? outdoorLowPassCutoff : indoorLowPassCutoff;

        if (enableRiverAmbience && riverWaterLoop != null)
        {
            GameObject riverChild = new GameObject("Ambience_RiverWater");
            riverChild.transform.SetParent(transform, false);
            riverSource = riverChild.AddComponent<AudioSource>();
            riverSource.clip = riverWaterLoop;
            riverSource.loop = true;
            riverSource.playOnAwake = false;
            riverSource.spatialBlend = 0f;
            riverSource.volume = 0f;
            riverSource.pitch = 0.96f;
        }
    }

    private void Start()
    {
        if (windSource != null && windSource.clip != null && !windSource.isPlaying)
            windSource.Play();
        if (cricketsSource != null && cricketsSource.clip != null && !cricketsSource.isPlaying)
            cricketsSource.Play();
        if (riverSource != null && riverSource.clip != null && !riverSource.isPlaying)
            riverSource.Play();
    }

    private void Update()
    {
        if (player == null || cameraMove == null) ResolveReferences();

        if (windSource != null && windSource.clip != null && !windSource.isPlaying)
            windSource.Play();
        if (cricketsSource != null && cricketsSource.clip != null && !cricketsSource.isPlaying)
            cricketsSource.Play();
        if (riverSource != null && riverSource.clip != null && !riverSource.isPlaying)
            riverSource.Play();

        bool inHouse = !isMap2Scene && cameraMove != null && cameraMove.IsInHouseMode;
        float doorOpen = frontDoor != null ? Mathf.Clamp01(frontDoor.OpenProgress) : 1f;

        float playerX = player != null ? player.position.x : (isMap2Scene ? -120f : -68f);
        bool nearBridgeChasm = !isMap2Scene && !inHouse && playerX >= 10f && playerX <= 33f;

        float targetWindVol;
        float targetCricketsVol;
        float targetCutoff;
        float targetWindPitch = 1.0f;

        if (inHouse)
        {
            float openCurve = doorOpen * doorOpen * (3f - 2f * doorOpen);
            targetWindVol = Mathf.Lerp(indoorWindVolume, outdoorWindVolume * 0.72f, openCurve);
            targetCricketsVol = Mathf.Lerp(indoorCricketsVolume, outdoorCricketsVolume * 0.65f, openCurve);
            targetCutoff = Mathf.Lerp(indoorLowPassCutoff, 5200f, openCurve);
        }
        else if (nearBridgeChasm)
        {
            targetWindVol = bridgeChasmWindVolume;
            targetCricketsVol = outdoorCricketsVolume * 0.45f;
            targetCutoff = outdoorLowPassCutoff;
            targetWindPitch = 0.93f;
        }
        else
        {
            targetWindVol = outdoorWindVolume;
            targetCricketsVol = outdoorCricketsVolume;
            targetCutoff = outdoorLowPassCutoff;
        }

        float lerpT = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);

        if (windSource != null)
        {
            windSource.volume = Mathf.Lerp(windSource.volume, targetWindVol, lerpT);
            windSource.pitch = Mathf.Lerp(windSource.pitch, targetWindPitch, lerpT);
        }
        if (cricketsSource != null)
        {
            cricketsSource.volume = Mathf.Lerp(cricketsSource.volume, targetCricketsVol, lerpT);
        }
        if (windFilter != null)
        {
            windFilter.cutoffFrequency = Mathf.Lerp(windFilter.cutoffFrequency, targetCutoff, lerpT);
        }
        if (cricketsFilter != null)
        {
            cricketsFilter.cutoffFrequency = Mathf.Lerp(cricketsFilter.cutoffFrequency, targetCutoff, lerpT);
        }
        if (riverSource != null)
        {
            float distFromRiver = 0f;
            if (playerX < riverZoneMinX) distFromRiver = riverZoneMinX - playerX;
            else if (playerX > riverZoneMaxX) distFromRiver = playerX - riverZoneMaxX;
            float prox = 1f - Mathf.Clamp01(distFromRiver / Mathf.Max(1f, riverFadeMargin));
            float smoothProx = prox * prox * (3f - 2f * prox);
            riverSource.volume = Mathf.Lerp(riverSource.volume, riverMaxVolume * smoothProx, lerpT);
        }
    }
}
