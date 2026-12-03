using UnityEngine;

// Lampu sorot cahaya bulan halus ala Little Nightmares 2 yang mengikuti karakter di sepanjang jalur,
// otomatis meredup saat karakter di dalam rumah agar atap tidak tersorot dan menyala halus saat keluar.
public class PathMoonlightFollow : MonoBehaviour
{
    public Transform target;
    public CameraMove cameraMove;
    public Vector3 lightOffset = new Vector3(0.6f, 7.6f, -2.4f);
    public Vector3 lookOffset = new Vector3(0.4f, 0.2f, 0.2f);
    public float followSmoothSpeed = 6f;
    public float outdoorIntensity = 420f;
    public float indoorFadeSpeed = 3.5f;

    private Light spotLight;

    void Awake()
    {
        spotLight = GetComponent<Light>();
    }

    void Start()
    {
        if (spotLight == null) spotLight = GetComponent<Light>();
        if (cameraMove == null && Camera.main != null) cameraMove = Camera.main.GetComponent<CameraMove>();

        if (spotLight != null && cameraMove != null && cameraMove.IsInHouseMode)
        {
            spotLight.intensity = 0f;
        }
    }

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 desiredPos = target.position + lightOffset;
        transform.position = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-followSmoothSpeed * Time.deltaTime));
        transform.LookAt(target.position + lookOffset);

        if (spotLight != null && cameraMove != null)
        {
            float targetInt = cameraMove.IsInHouseMode ? 0f : outdoorIntensity;
            spotLight.intensity = Mathf.Lerp(spotLight.intensity, targetInt, 1f - Mathf.Exp(-indoorFadeSpeed * Time.deltaTime));
        }
    }
}
