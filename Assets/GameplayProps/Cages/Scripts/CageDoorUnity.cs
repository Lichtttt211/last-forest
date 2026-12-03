using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class CageDoorUnity : MonoBehaviour
{
    [Header("Pengaturan Animasi Smooth")]
    [Tooltip("Sudut negatif (-95) mendorong pintu lurus ke belakang/dalam kandang")]
    public float openAngle = -95f;

    [Tooltip("Waktu kehalusan ayunan pintu (semakin besar semakin pelan dan berat)")]
    [Range(0.15f, 2.0f)]
    public float smoothTime = 0.45f;

    [Tooltip("Kurva akselerasi dan deselerasi halus (Ease-In & Ease-Out)")]
    public AnimationCurve smoothCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Cara Memicu Pintu")]
    public KeyCode interactKey = KeyCode.E;
    public bool allowDirectKeyOpen = false;
    public bool allowMouseClick = false;
    public bool autoOpenNearPlayer = false;
    public float triggerDistance = 2.2f;

    private Transform doorPivot;
    private Transform doorLockTransform;
    private BoxCollider doorCollider;
    private Quaternion closedRotation;
    private bool isOpen = false;

    public bool IsOpen => isOpen;
    public Transform DoorPivot => doorPivot;
    public Transform DoorLockTransform => doorLockTransform;
    public Collider DoorCollider => doorCollider;
    public event System.Action<bool> OnDoorStateChanged;

    public Vector3 GetDoorInteractionPoint()
    {
        if (doorLockTransform != null)
        {
            Renderer r = doorLockTransform.GetComponent<Renderer>();
            if (r != null) return r.bounds.center;
            return doorLockTransform.position;
        }
        return transform.TransformPoint(new Vector3(0f, 0.92f, 0.98f));
    }

    public Vector3 GetDoorOutsideStandPoint(float distanceOutside = 0.72f)
    {
        // Titik berdiri aman tepat di LUAR depan pintu kurungan (pintu berada di lokal z = +0.97)
        return transform.TransformPoint(new Vector3(-0.08f, 0f, 0.97f + distanceOutside));
    }

    public Vector3 GetCageOutwardForward()
    {
        Vector3 f = transform.forward;
        f.y = 0f;
        return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
    }

    private float currentProgress = 0f;
    private float progressVelocity = 0f;

    private static readonly string[] DoorPartNames =
    {
        "Door_Hinges",
        "Door_Outer_Frame",
        "Door_Vertical_Bars",
        "Door_Horizontal_Bars",
        "Door_Lock"
    };

    private bool interactorEnsured = false;

    private void Awake()
    {
        SetupDoorPivot();
        SetupCageWallColliders();
    }

    private void Start()
    {
        EnsurePlayerInteractor();
    }

    private void EnsurePlayerInteractor()
    {
        if (interactorEnsured || allowDirectKeyOpen) return;
        PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
        if (pm != null)
        {
            if (pm.GetComponent<AruCageInteractor>() == null)
            {
                pm.gameObject.AddComponent<AruCageInteractor>();
            }
            interactorEnsured = true;
        }
    }

    private void SetupDoorPivot()
    {
        Transform hinges = FindChildRecursive(transform, "Door_Hinges");
        if (hinges == null)
        {
            Debug.LogError("[CageDoorUnity] Objek 'Door_Hinges' tidak ditemukan.");
            enabled = false;
            return;
        }

        // Buat pivot tegak lurus tepat di titik engsel pintu
        GameObject pivotObj = new GameObject("Cage_Door_Pivot");
        doorPivot = pivotObj.transform;
        doorPivot.SetParent(transform, false);
        doorPivot.position = hinges.position;
        doorPivot.localRotation = Quaternion.identity;

        Transform doorFrame = null;
        foreach (string partName in DoorPartNames)
        {
            Transform part = FindChildRecursive(transform, partName);
            if (part != null)
            {
                part.SetParent(doorPivot, true);
                if (partName == "Door_Lock") doorLockTransform = part;
                if (partName == "Door_Outer_Frame") doorFrame = part;
            }
        }

        // Hitung collider daun pintu TEPAT dari mesh Door_Outer_Frame agar pintu tertutup 100% padat (tidak tembus!)
        doorCollider = pivotObj.AddComponent<BoxCollider>();
        if (doorFrame != null && doorFrame.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
        {
            Bounds mb = mf.sharedMesh.bounds;
            Vector3 pMin = doorPivot.InverseTransformPoint(doorFrame.TransformPoint(mb.min));
            Vector3 pMax = doorPivot.InverseTransformPoint(doorFrame.TransformPoint(mb.max));
            Vector3 lo = Vector3.Min(pMin, pMax);
            Vector3 hi = Vector3.Max(pMin, pMax);
            doorCollider.center = (lo + hi) * 0.5f;
            doorCollider.size = new Vector3(
                Mathf.Max(hi.x - lo.x, 0.12f),
                Mathf.Max(hi.y - lo.y, 0.20f),
                Mathf.Max(hi.z - lo.z, 0.06f)
            );
        }
        else
        {
            doorCollider.center = new Vector3(-0.45f, 0.85f, -0.04f);
            doorCollider.size = new Vector3(0.90f, 1.70f, 0.06f);
        }

        closedRotation = doorPivot.localRotation;
    }

    private void SetupCageWallColliders()
    {
        if (transform.Find("Cage_Wall_Colliders") != null) return;

        // Tambahkan collider fisik padat pada seluruh dinding & atap jeruji besi agar Aru TIDAK bisa menembus dinding kurungan,
        // namun tetap bisa berjalan MASUK & KELUAR dengan mulus lewat bukaan pintu saat pintu sudah dibuka!
        GameObject wallsRoot = new GameObject("Cage_Wall_Colliders");
        wallsRoot.transform.SetParent(transform, false);

        void AddWall(string name, Vector3 center, Vector3 size)
        {
            GameObject w = new GameObject(name);
            w.transform.SetParent(wallsRoot.transform, false);
            BoxCollider bc = w.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
        }

        // Dinding belakang, kiri, kanan (100% padat, tinggi pas tepat di atap visual Y = 2.10m)
        AddWall("Wall_Rear",        new Vector3( 0.00f, 1.05f, -0.97f), new Vector3(2.42f, 2.10f, 0.12f));
        AddWall("Wall_Left",        new Vector3( 1.17f, 1.05f,  0.00f), new Vector3(0.12f, 2.10f, 2.06f));
        AddWall("Wall_Right",       new Vector3(-1.17f, 1.05f,  0.00f), new Vector3(0.12f, 2.10f, 2.06f));

        // Dinding depan kiri & kanan: bukaan pintu bersih selebar 1.00m (X = -0.50 .. +0.50) agar kapsul Aru masuk leluasa!
        AddWall("Wall_Front_Left",  new Vector3( 0.86f, 1.05f,  0.97f), new Vector3(0.72f, 2.10f, 0.12f));
        AddWall("Wall_Front_Right", new Vector3(-0.86f, 1.05f,  0.97f), new Vector3(0.72f, 2.10f, 0.12f));

        // Atap TEPAT rata dengan permukaan jeruji besi atas (topY = 2.10m, bottomY = 2.00m > puncak kapsul Aru 1.74m)
        // sehingga saat Aru naik ke atas kurungan telapak kakinya menempel pas (TIDAK melayang!) sekaligus bebas jalan di dalam!
        AddWall("Wall_Roof",        new Vector3( 0.00f, 2.05f,  0.00f), new Vector3(2.42f, 0.10f, 2.06f));
    }

    private void Update()
    {
        if (!interactorEnsured) EnsurePlayerInteractor();
        if (doorPivot == null) return;

        // 1. Pemicu tombol keyboard (E) langsung hanya jika allowDirectKeyOpen aktif (jika ada AruCageInteractor, Aru yang membuka!)
        if (allowDirectKeyOpen && IsKeyEPressed())
        {
            ToggleDoor();
        }

        // 2. Pemicu klik mouse pada daun pintu
        if (allowMouseClick && IsMouseClickedOnDoor())
        {
            ToggleDoor();
        }

        // 3. Pemicu otomatis jika karakter ber-tag "Player" mendekat
        if (autoOpenNearPlayer)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                float dist = Vector3.Distance(player.transform.position, doorPivot.position);
                if (dist <= triggerDistance && !isOpen)
                {
                    SetDoorOpen(true);
                }
                else if (dist > triggerDistance + 0.8f && isOpen)
                {
                    SetDoorOpen(false);
                }
            }
        }

        // Hitung progres buka/tutup secara kontinu agar tidak pernah patah walau dibalik di tengah jalan
        float targetProgress = isOpen ? 1f : 0f;
        currentProgress = Mathf.SmoothDamp(
            currentProgress,
            targetProgress,
            ref progressVelocity,
            smoothTime
        );

        // Terapkan kurva Ease-In-Out agar awalan dorongan dan berhentinya sangat halus
        float easedProgress = smoothCurve.Evaluate(Mathf.Clamp01(currentProgress));
        float currentAngle = openAngle * easedProgress;

        doorPivot.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
    }

    public void ToggleDoor()
    {
        SetDoorOpen(!isOpen);
    }

    public void SetDoorOpen(bool open)
    {
        if (isOpen == open) return;
        isOpen = open;
        OnDoorStateChanged?.Invoke(isOpen);
    }

    private bool IsKeyEPressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (interactKey == KeyCode.E && Keyboard.current.eKey.wasPressedThisFrame) return true;
            if (interactKey == KeyCode.F && Keyboard.current.fKey.wasPressedThisFrame) return true;
            if (System.Enum.TryParse(interactKey.ToString(), true, out Key inputKey))
            {
                var keyControl = Keyboard.current[inputKey];
                if (keyControl != null && keyControl.wasPressedThisFrame) return true;
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(interactKey))
            return true;
#endif
        return false;
    }

    private bool IsMouseClickedOnDoor()
    {
        bool clicked = false;
        Vector2 screenPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            clicked = true;
            screenPos = Mouse.current.position.ReadValue();
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!clicked && Input.GetMouseButtonDown(0))
        {
            clicked = true;
            screenPos = Input.mousePosition;
        }
#endif

        if (!clicked || Camera.main == null) return false;

        Ray ray = Camera.main.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            return hit.transform == doorPivot || hit.transform.IsChildOf(doorPivot);
        }
        return false;
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == targetName)
                return child;
        }
        return null;
    }
}