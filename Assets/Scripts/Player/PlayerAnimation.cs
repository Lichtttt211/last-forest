using UnityEngine;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerAnimation : MonoBehaviour
{
    [Header("Pengaturan Animasi Sprint Realistis (Shift)")]
    public float sudutCondongSprint = 22f;
    public float turunkanPinggulSprint = 0.05f;
    public float tambahanLebarLangkah = 0.42f;
    public float tambahanAyunanTangan = 0.55f;
    public float tekukLututPersiapanLoncat = 0.18f; // Merendahkan pinggul secara alami di atas langkah kaki

    [Header("Pengaturan Tempelan Tangan & Kaki Saat Dorong")]
    public float jarakTelapakDariDinding = 0.03f;
    public float turunkanKakiSaatDorong = 0.06f;

    [Header("Pengaturan Animasi Panjat Box (Little Nightmares)")]
    public float lebarTanganPanjat = 0.15f;
    public float kedalamanJongkokPanjat = 0.22f;
    public float sudutCondongPanjat = 26f;

    [Header("Pengaturan Pivot Alami (Little Nightmares)")]
    public float sudutAngkatTanganPivot = 10f;
    public float tinggiLangkahPivotDiam = 0.04f;
    public float tinggiLangkahPivotLari = 0.06f;
    public float lututMerendahSaatRem = 0.05f;

    private Animator animator;
    private PlayerMovement movement;

    private Transform tulangBahuKiri;
    private Transform tulangBahuKanan;
    private float currentPushIKWeight;
    private float currentSprintBlend;
    private float trappedSitBlend;
    private bool punyaParamRunSpeed;
    private bool punyaParamIsClimbing;

    // Data patokan telapak kaki rata di lantai (direkam otomatis saat Idle_3)
    private bool dataKakiIdleTersimpan;
    private Vector3 lokalKakiKiriIdle = new Vector3(-0.08f, 0.07f, 0f);
    private Vector3 lokalKakiKananIdle = new Vector3(0.08f, 0.07f, 0f);
    private Quaternion rotLokalKakiKiriIdle = Quaternion.identity;
    private Quaternion rotLokalKakiKananIdle = Quaternion.identity;

    // Data awal saat mulai Pivot
    private bool pivotSudahDisimpan;
    private Quaternion rotasiAwalBadan;
    private Quaternion rotasiAkhirBadan;
    private float totalSudutPutar;

    private Vector3 posAwalKakiPoros;
    private Vector3 posAwalKakiLangkah;
    private Quaternion rotAwalKakiPoros;
    private Quaternion rotAwalKakiLangkah;

    public bool SudahMasukIdle
    {
        get
        {
            if (animator == null) return true;
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            return info.IsName("Idle_3") && !animator.IsInTransition(0);
        }
    }

    public bool SudahDiPushLoop
    {
        get
        {
            if (animator == null) return true;
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            return info.IsName("Push_Loop");
        }
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        movement = GetComponent<PlayerMovement>();
    }

    void Start()
    {
        if (animator != null)
        {
            animator.applyRootMotion = false;
            tulangBahuKiri = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            tulangBahuKanan = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);

            foreach (AnimatorControllerParameter param in animator.parameters)
            {
                if (param.name == "runSpeed") punyaParamRunSpeed = true;
                else if (param.name == "isClimbing") punyaParamIsClimbing = true;
            }
        }

        if (movement != null)
        {
            movement.OnJumpTriggered += MainkanAnimasiLoncat;
            movement.OnClimbStarted += MulaiAnimasiPanjat;
            movement.OnStumbleStarted += MulaiAnimasiKesandung;
        }
    }

    void OnDestroy()
    {
        if (movement != null)
        {
            movement.OnJumpTriggered -= MainkanAnimasiLoncat;
            movement.OnClimbStarted -= MulaiAnimasiPanjat;
            movement.OnStumbleStarted -= MulaiAnimasiKesandung;
        }
    }

    private void MainkanAnimasiLoncat()
    {
        if (animator == null) return;
        animator.ResetTrigger("Jump");
        AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
        if (st.IsName("Jump_Over_Obstacle_2") || st.IsName("Regular_Jump"))
        {
            string targetState = movement != null && movement.IsMoving ? "Jump_Over_Obstacle_2" : "Regular_Jump";
            animator.CrossFadeInFixedTime(targetState, 0.08f, 0, 0f);
        }
        else
        {
            animator.SetTrigger("Jump");
        }
    }

    private void MulaiAnimasiPanjat()
    {
        if (animator == null) return;
        animator.ResetTrigger("Jump");
        if (punyaParamIsClimbing)
        {
            animator.SetBool("isClimbing", true);
        }
        else
        {
            animator.CrossFade("Idle_3", 0.14f);
        }
    }

    private void MulaiAnimasiKesandung()
    {
        if (animator == null) return;
        animator.ResetTrigger("Jump");
        animator.CrossFade("Idle_3", 0.08f);
    }

    void Update()
    {
        if (animator == null || movement == null) return;

        animator.SetBool("isMoving", movement.IsMoving);
        animator.SetBool("isFalling", movement.IsFalling);
        animator.SetBool("isCrouching", movement.IsCrouching);
        animator.SetBool("isPushing", movement.IsPushing);
        animator.SetFloat("pushSpeed", movement.PushAnimSpeed);

        if (punyaParamRunSpeed)
        {
            animator.SetFloat("runSpeed", movement.RunAnimSpeed);
        }

        if (punyaParamIsClimbing)
        {
            animator.SetBool("isClimbing", movement.IsClimbing);
        }

        // Saat diam jongkok Animator masuk ke state Crouch_Idle sehingga crouchSpeed tidak perlu di-freeze ke 0
        float horizSpd = new Vector2(movement.CurrentWorldVelocity.x, movement.CurrentWorldVelocity.z).magnitude;
        float targetCrouchSpeed = movement.IsMoving
            ? Mathf.Clamp(horizSpd / Mathf.Max(0.4f, movement.crouchMoveSpeed), 0.75f, 1.15f)
            : 1f;
        animator.SetFloat("crouchSpeed", targetCrouchSpeed);

        if (!movement.IsPivoting)
        {
            pivotSudahDisimpan = false;
        }
    }

    // ================= ANIMASI PROSEDURAL =================

    void OnAnimatorIK(int layerIndex)
    {
        if (animator == null || movement == null) return;

        if (!dataKakiIdleTersimpan && SudahMasukIdle && !movement.IsPivoting && !movement.IsPushing && !movement.IsClimbing)
        {
            Quaternion invRot = Quaternion.Inverse(transform.rotation);
            lokalKakiKiriIdle = invRot * (animator.GetIKPosition(AvatarIKGoal.LeftFoot) - transform.position);
            lokalKakiKananIdle = invRot * (animator.GetIKPosition(AvatarIKGoal.RightFoot) - transform.position);
            rotLokalKakiKiriIdle = invRot * animator.GetIKRotation(AvatarIKGoal.LeftFoot);
            rotLokalKakiKananIdle = invRot * animator.GetIKRotation(AvatarIKGoal.RightFoot);
            dataKakiIdleTersimpan = true;
        }

        // -1. Terperangkap di dalam Kurungan: duduk merosot menunduk pasrah
        float targetSit = movement.IsTrappedSitting ? 1f : 0f;
        trappedSitBlend = Mathf.MoveTowards(trappedSitBlend, targetSit, Time.deltaTime * (targetSit > 0.5f ? 3.6f : 8f));
        if (trappedSitBlend > 0.005f)
        {
            currentSprintBlend = 0f;
            JalankanAnimasiDudukMenunduk(trappedSitBlend);
            return;
        }

        // 0. Interaksi Buka/Tutup Pintu Geser Shoji (Kedua tangan menempel gagang pintu)
        SlidingShojiDoor activeDoor = SlidingShojiDoor.ActiveInteractingDoor;
        if (activeDoor != null && activeDoor.IsAnimatingHandInteraction && activeDoor.HandIKWeight > 0.001f)
        {
            currentSprintBlend = 0f;
            JalankanIKBukaPintu(activeDoor);
            return;
        }

        // 1. Panjat Ledge & Gantung Jembatan (murni dijalankan oleh klip .anim hasil rekaman 1:1 di Animator — tanpa override kode IK!)
        if (movement.IsClimbing)
        {
            currentSprintBlend = 0f;
            if (punyaParamIsClimbing)
            {
                ResetSemuaIK();
                return;
            }
            if (movement.IsBridgeLedgeClimb)
                JalankanAnimasiGantungJembatan();
            else
                JalankanAnimasiPanjatLN();
            return;
        }

        // 1B. Kesandung Tali Jebakan (Terhuyung ke depan lalu menahan keseimbangan tanpa jatuh)
        if (movement.IsStumbling)
        {
            currentSprintBlend = 0f;
            JalankanAnimasiKesandung();
            return;
        }

        // 2. Hand IK Dorong/Tarik Kotak
        float targetPushWeight = (movement.IsPushing && movement.CurrentPushObject != null) ? 1f : 0f;
        float speedIK = targetPushWeight > 0.5f ? 2.5f : 5f;
        currentPushIKWeight = Mathf.MoveTowards(currentPushIKWeight, targetPushWeight, Time.deltaTime * speedIK);

        if (currentPushIKWeight > 0.001f && movement.CurrentPushObject != null)
        {
            currentSprintBlend = 0f;
            JalankanIKDorongKotak();
            return;
        }

        // 3. Pivot 180° Alami
        if (movement.IsPivoting)
        {
            currentSprintBlend = 0f;
            JalankanAnimasiPivotAlami();
            return;
        }

        // 4. Persiapan Loncat Sprint Alami (Tanpa mengunci/mengakukan kaki!)
        if (movement.IsSprintJumpWindup)
        {
            JalankanPersiapanLoncatSprint();
            return;
        }

        // 5. Hentakan Lepas Landas Loncat Sprint
        if (movement.SprintLaunchTimer > 0f)
        {
            JalankanHentakanLoncatSprint();
            return;
        }

        // 6. Sprint Realistis: Langkah lebar, ayunan tangan lebar, badan condong, kepala agak menunduk
        float targetSprintBlend = (movement.IsMoving && !movement.IsFalling && movement.SprintIntensity > 0.01f)
            ? movement.SprintIntensity
            : 0f;
        currentSprintBlend = Mathf.MoveTowards(currentSprintBlend, targetSprintBlend, Time.deltaTime * 4f);

        if (currentSprintBlend > 0.005f)
        {
            JalankanSprintRealistis();
            return;
        }

        // 7. Normal: Matikan semua IK
        ResetSemuaIK();
    }

    private void JalankanPersiapanLoncatSprint()
    {
        float p = movement.SprintJumpWindupProgress; // 0.0 -> 1.0 selama 0.22 detik

        // Kurva menekuk halus: merendah di 0%-70%, mulai melenting naik di 70%-100%
        float kurvaMasuk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.70f, p));
        float kurvaMelenting = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1.0f, p));
        float bobotTekuk = kurvaMasuk * (1f - kurvaMelenting * 0.45f);

        // 1. BEBASKAN KEDUA KAKI (Foot IK = 0): Biarkan kedua kaki melangkah alami tanpa kaku!
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);

        // 2. PINGGUL & LUTUT MERENDAH ALAMI + BADAN CONDONG MENGUMPULKAN TENAGA
        animator.bodyPosition += Vector3.down * (tekukLututPersiapanLoncat * bobotTekuk);
        Quaternion rotCondong = Quaternion.AngleAxis(28f * bobotTekuk, transform.right);
        animator.bodyRotation = rotCondong * animator.bodyRotation;

        // 3. KEDUA TANGAN MENARIK KE BELAKANG SECARA LEMBUT (relatif terhadap posisi tangan animasi, tidak kaku)
        Vector3 posTanganKiri = animator.GetIKPosition(AvatarIKGoal.LeftHand);
        Vector3 posTanganKanan = animator.GetIKPosition(AvatarIKGoal.RightHand);

        Vector3 tarikBelakang = (-transform.forward * 0.22f + Vector3.down * 0.04f) * bobotTekuk;

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotTekuk * 0.65f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotTekuk * 0.65f);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, posTanganKiri + tarikBelakang - transform.right * (0.05f * bobotTekuk));
        animator.SetIKPosition(AvatarIKGoal.RightHand, posTanganKanan + tarikBelakang + transform.right * (0.05f * bobotTekuk));

        // 4. KEPALA MENUNDUK FOKUS KE DEPAN-BAWAH
        animator.SetLookAtWeight(bobotTekuk * 0.75f, 0.2f, 0.85f, 0.5f, 0.5f);
        animator.SetLookAtPosition(transform.position + transform.forward * 2.5f + Vector3.up * 0.25f);
    }

    private void JalankanHentakanLoncatSprint()
    {
        float t = Mathf.Clamp01(movement.SprintLaunchTimer / 0.25f);
        float bobotHentak = Mathf.SmoothStep(0f, 1f, t);

        // Hentakan melesat memanjang ke depan-atas sehabis tekukan ancang-ancang
        animator.bodyPosition += (Vector3.up * 0.06f + transform.forward * 0.05f) * bobotHentak;
        Quaternion rotHentak = Quaternion.AngleAxis(16f * bobotHentak, transform.right);
        animator.bodyRotation = rotHentak * animator.bodyRotation;

        // Kedua tangan mengayun ringan ke depan-atas mengikuti hentakan loncatan
        Vector3 posTanganKiri = animator.GetIKPosition(AvatarIKGoal.LeftHand);
        Vector3 posTanganKanan = animator.GetIKPosition(AvatarIKGoal.RightHand);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotHentak * 0.6f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotHentak * 0.6f);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, posTanganKiri + (transform.forward * 0.18f + Vector3.up * 0.14f) * bobotHentak);
        animator.SetIKPosition(AvatarIKGoal.RightHand, posTanganKanan + (transform.forward * 0.18f + Vector3.up * 0.14f) * bobotHentak);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetLookAtWeight(0f);
    }

    private void JalankanSprintRealistis()
    {
        float bobot = Mathf.SmoothStep(0f, 1f, currentSprintBlend);

        // 1. BADAN CONDONG KE DEPAN & PINGGUL MERENDAH
        animator.bodyPosition += Vector3.down * (turunkanPinggulSprint * bobot);
        Quaternion rotCondong = Quaternion.AngleAxis(sudutCondongSprint * bobot, transform.right);
        animator.bodyRotation = rotCondong * animator.bodyRotation;

        // 2. KEPALA SEDIKIT MENENGOK KE BAWAH
        animator.SetLookAtWeight(bobot * 0.75f, 0.15f, 0.85f, 0.5f, 0.5f);
        animator.SetLookAtPosition(transform.position + transform.forward * 2.4f + Vector3.up * 0.25f);

        // 3. LANGKAH KAKI LEBIH LEBAR
        Vector3 posKakiKiri = animator.GetIKPosition(AvatarIKGoal.LeftFoot);
        Vector3 posKakiKanan = animator.GetIKPosition(AvatarIKGoal.RightFoot);

        float majuKiri = Vector3.Dot(posKakiKiri - transform.position, transform.forward);
        float majuKanan = Vector3.Dot(posKakiKanan - transform.position, transform.forward);

        float lantaiMinY = transform.position.y + Mathf.Min(lokalKakiKiriIdle.y, lokalKakiKananIdle.y);

        float extraAngkatKiri = (posKakiKiri.y > lantaiMinY + 0.04f) ? (0.04f * bobot) : 0f;
        float extraAngkatKanan = (posKakiKanan.y > lantaiMinY + 0.04f) ? (0.04f * bobot) : 0f;

        Vector3 targetKakiKiri = posKakiKiri + transform.forward * (majuKiri * tambahanLebarLangkah * bobot) + Vector3.up * extraAngkatKiri;
        Vector3 targetKakiKanan = posKakiKanan + transform.forward * (majuKanan * tambahanLebarLangkah * bobot) + Vector3.up * extraAngkatKanan;

        targetKakiKiri.y = Mathf.Max(targetKakiKiri.y, lantaiMinY);
        targetKakiKanan.y = Mathf.Max(targetKakiKanan.y, lantaiMinY);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, bobot * 0.85f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, bobot * 0.85f);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, targetKakiKiri);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, targetKakiKanan);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);

        // 4. AYUNAN TANGAN LEBIH LEBAR
        Vector3 posTanganKiri = animator.GetIKPosition(AvatarIKGoal.LeftHand);
        Vector3 posTanganKanan = animator.GetIKPosition(AvatarIKGoal.RightHand);

        Vector3 refBahuKiri = tulangBahuKiri != null ? tulangBahuKiri.position : (transform.position + Vector3.up * 0.7f);
        Vector3 refBahuKanan = tulangBahuKanan != null ? tulangBahuKanan.position : (transform.position + Vector3.up * 0.7f);

        float ayunKiri = Vector3.Dot(posTanganKiri - refBahuKiri, transform.forward);
        float ayunKanan = Vector3.Dot(posTanganKanan - refBahuKanan, transform.forward);

        Vector3 targetTanganKiri = posTanganKiri
            + transform.forward * (ayunKiri * tambahanAyunanTangan * bobot)
            + Vector3.up * (Mathf.Abs(ayunKiri) * 0.22f * bobot);

        Vector3 targetTanganKanan = posTanganKanan
            + transform.forward * (ayunKanan * tambahanAyunanTangan * bobot)
            + Vector3.up * (Mathf.Abs(ayunKanan) * 0.22f * bobot);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobot * 0.85f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobot * 0.85f);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, targetTanganKiri);
        animator.SetIKPosition(AvatarIKGoal.RightHand, targetTanganKanan);

        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
    }

    private void JalankanAnimasiPanjatLN()
    {
        float p = movement.ClimbProgress;
        Vector3 ujungKotak = movement.ClimbLedgeEdge;
        Vector3 arahMasuk = movement.ClimbInwardDir;
        Vector3 titikAtas = movement.ClimbEndStandPos;
        Vector3 arahKanan = Vector3.Cross(Vector3.up, arahMasuk).normalized;
        Quaternion rotasiMenghadapKotak = Quaternion.LookRotation(arahMasuk, Vector3.up);

        float tanganMasuk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.12f, p));
        float tanganLepas = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 0.92f, p));
        float bobotTangan = tanganMasuk * tanganLepas;

        Vector3 targetTanganKiri = ujungKotak - arahKanan * lebarTanganPanjat + arahMasuk * 0.07f + Vector3.up * 0.02f;
        Vector3 targetTanganKanan = ujungKotak + arahKanan * lebarTanganPanjat + arahMasuk * 0.07f + Vector3.up * 0.02f;

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotTangan);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotTangan);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, targetTanganKiri);
        animator.SetIKPosition(AvatarIKGoal.RightHand, targetTanganKanan);

        Vector3 hintSikuKiri = transform.position + Vector3.up * 0.85f + arahMasuk * 0.35f - arahKanan * 0.25f;
        Vector3 hintSikuKanan = transform.position + Vector3.up * 0.85f + arahMasuk * 0.35f + arahKanan * 0.25f;
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, bobotTangan);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, bobotTangan);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, hintSikuKiri);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, hintSikuKanan);

        float masukJongkok = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.68f, p));
        float perlahanBerdiri = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 1.0f, p));
        float bobotJongkok = masukJongkok * perlahanBerdiri;

        float masukCondong = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.45f, p));
        float bobotCondong = masukCondong * perlahanBerdiri;

        animator.bodyPosition += Vector3.down * (kedalamanJongkokPanjat * bobotJongkok);
        Quaternion rotCondong = Quaternion.AngleAxis(sudutCondongPanjat * bobotCondong, arahKanan);
        animator.bodyRotation = rotCondong * animator.bodyRotation;

        float bobotLihat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.15f, p)) *
                           (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 1.0f, p)));
        Vector3 targetPandangan = Vector3.Lerp(
            ujungKotak + arahMasuk * 0.5f + Vector3.up * 0.2f,
            titikAtas + arahMasuk * 2.5f + Vector3.up * 0.9f,
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.95f, p))
        );
        animator.SetLookAtWeight(bobotLihat * 0.8f, 0.25f, 0.8f, 0.5f, 0.5f);
        animator.SetLookAtPosition(targetPandangan);

        float kakiMasuk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.14f, p));
        float kakiKeluar = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 1.0f, p));
        float bobotKaki = kakiMasuk * kakiKeluar;

        Vector3 posAkhirKanan = titikAtas + (rotasiMenghadapKotak * lokalKakiKananIdle);
        Vector3 posAkhirKiri = titikAtas + (rotasiMenghadapKotak * lokalKakiKiriIdle);
        Quaternion rotAkhirKanan = rotasiMenghadapKotak * rotLokalKakiKananIdle;
        Quaternion rotAkhirKiri = rotasiMenghadapKotak * rotLokalKakiKiriIdle;

        Vector3 posGantungKanan = transform.position + arahKanan * 0.09f - arahMasuk * 0.04f + Vector3.up * 0.10f;
        Vector3 posGantungKiri = transform.position - arahKanan * 0.09f - arahMasuk * 0.08f + Vector3.up * 0.06f;

        float tKanan = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.62f, p));
        Vector3 posKakiKanan = Vector3.Lerp(posGantungKanan, posAkhirKanan, tKanan) +
                               Vector3.up * (Mathf.Sin(tKanan * Mathf.PI) * 0.22f);

        float tKiri = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f, 0.78f, p));
        Vector3 posKakiKiri = Vector3.Lerp(posGantungKiri, posAkhirKiri, tKiri) +
                              Vector3.up * (Mathf.Sin(tKiri * Mathf.PI) * 0.20f);

        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, bobotKaki);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, bobotKaki);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, posKakiKanan);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, posKakiKiri);

        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, bobotKaki * tKanan);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, bobotKaki * tKiri);
        animator.SetIKRotation(AvatarIKGoal.RightFoot, rotAkhirKanan);
        animator.SetIKRotation(AvatarIKGoal.LeftFoot, rotAkhirKiri);
    }

    private void JalankanAnimasiGantungJembatan()
    {
        float p = movement.ClimbProgress;
        Vector3 ujungJembatan = movement.ClimbLedgeEdge;
        Vector3 arahMasuk = movement.ClimbInwardDir;
        Vector3 titikAtas = movement.ClimbEndStandPos;
        Vector3 arahKanan = Vector3.Cross(Vector3.up, arahMasuk).normalized;
        Quaternion rotasiMenghadap = Quaternion.LookRotation(arahMasuk, Vector3.up);

        // 1. KEDUA TANGAN MENCENGKERAM ERAT BIBIR PAPAN KAYU JEMBATAN
        float tanganMasuk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.08f, p));
        float tanganLepas = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.84f, 0.96f, p));
        float bobotTangan = tanganMasuk * tanganLepas;

        // Geser sedikit lebih masuk ke atas papan saat mulai mendorong naik (mantle)
        float tMantle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.54f, 0.78f, p));
        float majuTangan = Mathf.Lerp(0.03f, 0.13f, tMantle);

        Vector3 targetTanganKiri = ujungJembatan - arahKanan * lebarTanganPanjat + arahMasuk * majuTangan + Vector3.up * 0.01f;
        Vector3 targetTanganKanan = ujungJembatan + arahKanan * lebarTanganPanjat + arahMasuk * majuTangan + Vector3.up * 0.01f;

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotTangan);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotTangan);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, targetTanganKiri);
        animator.SetIKPosition(AvatarIKGoal.RightHand, targetTanganKanan);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);

        // Hint siku: saat bergelantungan mengarah ke depan-atas di bawah tangan; saat tarik-naik melebar ke samping-bawah
        float tPull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 0.68f, p));
        Vector3 hintSikuGantungL = transform.position + Vector3.up * 1.05f + arahMasuk * 0.18f - arahKanan * 0.22f;
        Vector3 hintSikuGantungR = transform.position + Vector3.up * 1.05f + arahMasuk * 0.18f + arahKanan * 0.22f;
        Vector3 hintSikuTarikL = transform.position + Vector3.up * 0.84f - arahMasuk * 0.14f - arahKanan * 0.36f;
        Vector3 hintSikuTarikR = transform.position + Vector3.up * 0.84f - arahMasuk * 0.14f + arahKanan * 0.36f;

        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, bobotTangan * 0.85f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, bobotTangan * 0.85f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, Vector3.Lerp(hintSikuGantungL, hintSikuTarikL, tPull));
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, Vector3.Lerp(hintSikuGantungR, hintSikuTarikR, tPull));

        // 2. AYUNAN TUBUH SAAT BERGELANTUNGAN & CONDONG MENARIK DIRI KE ATAS
        float bobotGantung = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.38f, 0.54f, p));
        // Efek momentum tersambar: badan sempat mengayun maju ke bawah kolong jembatan lalu kembali mereda
        float ayunMomentum = Mathf.Sin(Mathf.InverseLerp(0f, 0.42f, p) * Mathf.PI * 1.6f) * (1f - p * 1.6f);
        float sudutAyunGantung = Mathf.Clamp(ayunMomentum, -0.5f, 1f) * 14f * bobotGantung;

        float masukJongkok = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.78f, p));
        float perlahanBerdiri = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1.0f, p));
        float bobotJongkok = masukJongkok * perlahanBerdiri;

        float masukCondong = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.64f, p));
        float bobotCondong = masukCondong * perlahanBerdiri;

        animator.bodyPosition += Vector3.down * (kedalamanJongkokPanjat * 1.05f * bobotJongkok);
        float sudutBadan = sudutAyunGantung + (sudutCondongPanjat + 4f) * bobotCondong;
        animator.bodyRotation = Quaternion.AngleAxis(sudutBadan, arahKanan) * animator.bodyRotation;

        // 3. PANDANGAN MATA: MENENGADAH KE UJUNG JEMBATAN SAAT GANTUNG -> MENATAP KE DEPAN SAAT NAIK
        float bobotLihat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.10f, p)) *
                           (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 1.0f, p)));
        Vector3 targetPandangan = Vector3.Lerp(
            ujungJembatan + arahMasuk * 0.45f + Vector3.up * 0.25f,
            titikAtas + arahMasuk * 3.0f + Vector3.up * 0.95f,
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.94f, p))
        );
        animator.SetLookAtWeight(bobotLihat * 0.85f, 0.25f, 0.85f, 0.5f, 0.5f);
        animator.SetLookAtPosition(targetPandangan);

        // 4. KAKI BERGELANTUNGAN BERAYUN DI ATAS JURANG -> MENAIK SATU PER SATU KE PAPAN JEMBATAN
        float kakiMasuk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.10f, p));
        float kakiKeluar = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.0f, p));
        float bobotKaki = kakiMasuk * kakiKeluar;

        Vector3 posAkhirKanan = titikAtas + (rotasiMenghadap * lokalKakiKananIdle);
        Vector3 posAkhirKiri = titikAtas + (rotasiMenghadap * lokalKakiKiriIdle);
        Quaternion rotAkhirKanan = rotasiMenghadap * rotLokalKakiKananIdle;
        Quaternion rotAkhirKiri = rotasiMenghadap * rotLokalKakiKiriIdle;

        // Kaki berayun/menendang ringan secara alami saat bergelantungan di udara
        float phase = p * Mathf.PI * 5.2f;
        float kickR = Mathf.Sin(phase) * 0.11f * bobotGantung;
        float kickL = Mathf.Sin(phase + 2.4f) * 0.11f * bobotGantung;
        float bendR = Mathf.Lerp(0.14f, 0.30f, tPull);
        float bendL = Mathf.Lerp(0.09f, 0.22f, tPull);

        Vector3 posGantungKanan = transform.position + arahKanan * 0.09f - arahMasuk * (0.06f - kickR) + Vector3.up * bendR;
        Vector3 posGantungKiri = transform.position - arahKanan * 0.09f - arahMasuk * (0.10f - kickL) + Vector3.up * bendL;

        float tKanan = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.78f, p));
        Vector3 posKakiKanan = Vector3.Lerp(posGantungKanan, posAkhirKanan, tKanan) +
                               Vector3.up * (Mathf.Sin(tKanan * Mathf.PI) * 0.24f);

        float tKiri = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.88f, p));
        Vector3 posKakiKiri = Vector3.Lerp(posGantungKiri, posAkhirKiri, tKiri) +
                              Vector3.up * (Mathf.Sin(tKiri * Mathf.PI) * 0.22f);

        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, bobotKaki);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, bobotKaki);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, posKakiKanan);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, posKakiKiri);

        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, bobotKaki * tKanan);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, bobotKaki * tKiri);
        animator.SetIKRotation(AvatarIKGoal.RightFoot, rotAkhirKanan);
        animator.SetIKRotation(AvatarIKGoal.LeftFoot, rotAkhirKiri);
    }

    private void JalankanAnimasiKesandung()
    {
        float p = movement.StumbleProgress; // 0.0 -> 1.0 (~0.98 detik)
        Vector3 fwd = movement.StumbleDirection.sqrMagnitude > 0.01f ? movement.StumbleDirection : transform.forward;
        fwd.y = 0f;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Quaternion faceRot = Quaternion.LookRotation(fwd, Vector3.up);

        float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.10f, p));
        float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.80f, 1.0f, p));
        float masterW = fadeIn * fadeOut;

        // 1. BADAN TERHUYUNG KUAT KE DEPAN (TIDAK SAMPAI JATUH) + 2 HENTAKAN MENAHAN KESEIMBANGAN
        float surgeFwd = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.18f, p))
                       * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.94f, p)));
        float catchWobble = Mathf.Sin(Mathf.InverseLerp(0.18f, 0.78f, p) * Mathf.PI * 2.5f) * 0.26f
                          * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.96f, p)));

        float pitchDeg = (34f * surgeFwd) + (10f * catchWobble);
        float rollDeg = Mathf.Sin(p * Mathf.PI * 2.8f) * 9.0f * masterW;
        float hipDrop = (0.16f * surgeFwd) + (0.05f * Mathf.Max(0f, -catchWobble));

        animator.bodyPosition += Vector3.down * hipDrop + fwd * (0.08f * surgeFwd);
        Quaternion rotPitch = Quaternion.AngleAxis(pitchDeg, right);
        Quaternion rotRoll = Quaternion.AngleAxis(rollDeg, fwd);
        animator.bodyRotation = rotRoll * rotPitch * animator.bodyRotation;

        // 2. KEDUA TANGAN REFLEKS TERLEMPAR KE DEPAN-SAMPING UNTUK MENAHAN KESEIMBANGAN
        float armW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.10f, p))
                   * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.98f, p)));
        float flailWave = Mathf.Sin(Mathf.Clamp01(p / 0.75f) * Mathf.PI * 3.0f);

        Vector3 basePos = transform.position;
        Vector3 targetLeftHand = basePos
            + Vector3.up * (0.86f + 0.16f * surgeFwd + 0.06f * flailWave)
            + fwd * (0.34f * surgeFwd + 0.08f)
            - right * (0.28f + 0.10f * surgeFwd);

        Vector3 targetRightHand = basePos
            + Vector3.up * (0.78f + 0.14f * surgeFwd - 0.06f * flailWave)
            + fwd * (0.38f * surgeFwd + 0.10f)
            + right * (0.30f + 0.10f * surgeFwd);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, armW * 0.92f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, armW * 0.92f);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, targetLeftHand);
        animator.SetIKPosition(AvatarIKGoal.RightHand, targetRightHand);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);

        Vector3 hintLeftElbow = basePos + Vector3.up * 0.84f - right * 0.44f - fwd * 0.10f;
        Vector3 hintRightElbow = basePos + Vector3.up * 0.82f + right * 0.44f - fwd * 0.10f;
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, armW * 0.70f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, armW * 0.70f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, hintLeftElbow);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, hintRightElbow);

        // 3. KEPALA MENUNDUK KAGET KE TANAH LALU MENGANGKAT KEMBALI
        float lookDownT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.20f, p))
                        * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.92f, p)));
        Vector3 lookTarget = Vector3.Lerp(
            basePos + fwd * 3.0f + Vector3.up * 1.05f,
            basePos + fwd * 1.35f + Vector3.up * 0.10f,
            lookDownT
        );
        animator.SetLookAtWeight(masterW * 0.85f, 0.25f, 0.85f, 0.4f, 0.5f);
        animator.SetLookAtPosition(lookTarget);

        // 4. DUA LANGKAH CEPAT KESANDUNG KE DEPAN:
        //    - Langkah 1 (0.08..0.34): Kaki kanan melesat maju menahan tubuh saat kaki kiri tersangkut di belakang
        //    - Langkah 2 (0.34..0.62): Kaki kiri melangkah cepat ke depan mengerem momentum, kanan ikut merapat (0.62..0.90)
        Vector3 restRightFoot = basePos + (faceRot * lokalKakiKananIdle);
        Vector3 restLeftFoot = basePos + (faceRot * lokalKakiKiriIdle);
        Quaternion rotRightFoot = faceRot * rotLokalKakiKananIdle;
        Quaternion rotLeftFoot = faceRot * rotLokalKakiKiriIdle;

        float rStep1 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.32f, p));
        float rTrail = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.62f, p));
        float rRecover = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.64f, 0.92f, p));
        float rOffset = Mathf.Lerp(0f, 0.28f, rStep1) - Mathf.Lerp(0f, 0.44f, rTrail) + Mathf.Lerp(0f, 0.16f, rRecover);
        float rLift = (p >= 0.06f && p <= 0.32f ? Mathf.Sin(Mathf.InverseLerp(0.06f, 0.32f, p) * Mathf.PI) * 0.15f : 0f)
                    + (p >= 0.64f && p <= 0.92f ? Mathf.Sin(Mathf.InverseLerp(0.64f, 0.92f, p) * Mathf.PI) * 0.09f : 0f);
        Vector3 posRightFoot = restRightFoot + fwd * rOffset + Vector3.up * rLift;

        float lSnag = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.14f, p))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.45f, p)));
        float lStep2 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.60f, p));
        float lSettle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.94f, p));
        float lOffset = (-0.24f * lSnag) + Mathf.Lerp(0f, 0.24f, lStep2) * (1f - lSettle);
        float lLift = (p < 0.22f ? Mathf.Sin(Mathf.Clamp01(p / 0.22f) * Mathf.PI) * 0.09f : 0f)
                    + (p >= 0.32f && p <= 0.60f ? Mathf.Sin(Mathf.InverseLerp(0.32f, 0.60f, p) * Mathf.PI) * 0.14f : 0f);
        Vector3 posLeftFoot = restLeftFoot + fwd * lOffset + Vector3.up * lLift;

        float footW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.06f, p))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 1.0f, p)));
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, footW);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, footW);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, posRightFoot);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, posLeftFoot);

        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, footW * 0.85f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, footW * 0.85f);
        animator.SetIKRotation(AvatarIKGoal.RightFoot, rotRightFoot);
        animator.SetIKRotation(AvatarIKGoal.LeftFoot, rotLeftFoot);
    }

    private void JalankanAnimasiDudukMenunduk(float blend)
    {
        float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blend));
        Vector3 basePos = transform.position;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.right;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Quaternion faceRot = Quaternion.LookRotation(fwd, Vector3.up);

        // 1. Pinggul turun duduk di tanah & punggung membungkuk/menunduk pasrah
        float breathe = Mathf.Sin(Time.time * 2.2f) * 0.012f * w;
        animator.bodyPosition += Vector3.down * (0.48f * w) - fwd * (0.06f * w) + Vector3.up * breathe;
        Quaternion slumpPitch = Quaternion.AngleAxis((34f + breathe * 60f) * w, right);
        animator.bodyRotation = slumpPitch * animator.bodyRotation;

        // 2. Kepala menunduk dalam menatap tanah di depan lutut
        Vector3 bowedLookPos = basePos + fwd * 0.42f + Vector3.up * 0.04f;
        animator.SetLookAtWeight(w * 0.96f, 0.35f, 1.0f, 0.5f, 0.5f);
        animator.SetLookAtPosition(bowedLookPos);

        // 3. Kedua kaki menekuk duduk rapi di tanah (tidak melayang)
        Vector3 rightFootPos = basePos + (faceRot * lokalKakiKananIdle) + fwd * (0.20f * w) + right * (0.04f * w);
        Vector3 leftFootPos  = basePos + (faceRot * lokalKakiKiriIdle)  + fwd * (0.17f * w) - right * (0.04f * w);
        Quaternion rightFootRot = faceRot * rotLokalKakiKananIdle;
        Quaternion leftFootRot  = faceRot * rotLokalKakiKiriIdle;

        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, w);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, w);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, rightFootPos);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, leftFootPos);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, w * 0.85f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, w * 0.85f);
        animator.SetIKRotation(AvatarIKGoal.RightFoot, rightFootRot);
        animator.SetIKRotation(AvatarIKGoal.LeftFoot, leftFootRot);

        // Lutut mengarah ke depan-samping secara alami saat duduk
        Vector3 leftKneeHint  = basePos + Vector3.up * 0.44f + fwd * 0.46f - right * 0.16f;
        Vector3 rightKneeHint = basePos + Vector3.up * 0.44f + fwd * 0.46f + right * 0.16f;
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, w * 0.85f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightKnee, w * 0.85f);
        animator.SetIKHintPosition(AvatarIKHint.LeftKnee, leftKneeHint);
        animator.SetIKHintPosition(AvatarIKHint.RightKnee, rightKneeHint);

        // 4. Kedua tangan terkulai pasrah di depan lutut / pangkuan
        Vector3 leftHandPos  = basePos + Vector3.up * 0.28f + fwd * 0.24f - right * 0.16f;
        Vector3 rightHandPos = basePos + Vector3.up * 0.28f + fwd * 0.24f + right * 0.16f;
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, w * 0.90f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w * 0.90f);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandPos);
        animator.SetIKPosition(AvatarIKGoal.RightHand, rightHandPos);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);

        Vector3 leftElbowHint  = basePos + Vector3.up * 0.45f + fwd * 0.04f - right * 0.30f;
        Vector3 rightElbowHint = basePos + Vector3.up * 0.45f + fwd * 0.04f + right * 0.30f;
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, w * 0.70f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, w * 0.70f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, leftElbowHint);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightElbowHint);
    }

    private void JalankanIKDorongKotak()
    {
        float bobotHalus = Mathf.SmoothStep(0f, 1f, currentPushIKWeight);

        animator.bodyPosition += Vector3.down * (turunkanKakiSaatDorong * bobotHalus);

        Collider boxCol = movement.CurrentPushObject.AmbilCollider();
        Vector3 arahDorong = movement.PushDirection;

        animator.SetLookAtWeight(bobotHalus * 0.5f, 0.2f, 0.6f, 0.5f, 0.5f);
        animator.SetLookAtPosition(transform.position + Vector3.up * 1.15f + arahDorong * 1.0f);

        Vector3 posBahuKiri = tulangBahuKiri != null ? tulangBahuKiri.position : (transform.position + Vector3.up * 0.7f - transform.right * 0.13f);
        Vector3 posBahuKanan = tulangBahuKanan != null ? tulangBahuKanan.position : (transform.position + Vector3.up * 0.7f + transform.right * 0.13f);

        Vector3 titikTempelKiri = CariTitikPermukaanKotak(posBahuKiri + Vector3.down * 0.03f, arahDorong, boxCol);
        Vector3 titikTempelKanan = CariTitikPermukaanKotak(posBahuKanan + Vector3.down * 0.03f, arahDorong, boxCol);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotHalus);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotHalus);
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);

        animator.SetIKPosition(AvatarIKGoal.LeftHand, titikTempelKiri);
        animator.SetIKPosition(AvatarIKGoal.RightHand, titikTempelKanan);
    }

    private void JalankanAnimasiPivotAlami()
    {
        float p = movement.PivotProgress;
        float turnSign = movement.PivotTurnSign;

        bool porosAdalahKanan = (turnSign > 0f);
        AvatarIKGoal kakiPoros = porosAdalahKanan ? AvatarIKGoal.RightFoot : AvatarIKGoal.LeftFoot;
        AvatarIKGoal kakiLangkah = porosAdalahKanan ? AvatarIKGoal.LeftFoot : AvatarIKGoal.RightFoot;

        Vector3 lokalPorosLantai = porosAdalahKanan ? lokalKakiKananIdle : lokalKakiKiriIdle;
        Vector3 lokalLangkahLantai = porosAdalahKanan ? lokalKakiKiriIdle : lokalKakiKananIdle;
        Quaternion rotLokalPorosLantai = porosAdalahKanan ? rotLokalKakiKananIdle : rotLokalKakiKiriIdle;
        Quaternion rotLokalLangkahLantai = porosAdalahKanan ? rotLokalKakiKiriIdle : rotLokalKakiKananIdle;

        if (!pivotSudahDisimpan)
        {
            rotasiAwalBadan = Quaternion.LookRotation(movement.PivotStartForward, Vector3.up);
            rotasiAkhirBadan = Quaternion.LookRotation(movement.PivotTargetDir, Vector3.up);

            totalSudutPutar = Vector3.SignedAngle(movement.PivotStartForward, movement.PivotTargetDir, Vector3.up);
            if (Mathf.Abs(totalSudutPutar) > 175f)
            {
                totalSudutPutar = 180f * turnSign;
            }

            posAwalKakiPoros = animator.GetIKPosition(kakiPoros);
            posAwalKakiLangkah = animator.GetIKPosition(kakiLangkah);
            rotAwalKakiPoros = animator.GetIKRotation(kakiPoros);
            rotAwalKakiLangkah = animator.GetIKRotation(kakiLangkah);

            pivotSudahDisimpan = true;
        }

        float fadeIn = Mathf.Clamp01(p / 0.12f);
        float fadeOut = Mathf.Clamp01((1f - p) / 0.14f);
        float bobotKaki = Mathf.SmoothStep(0f, 1f, Mathf.Min(fadeIn, fadeOut));
        float kurvaPuncak = Mathf.Sin(p * Mathf.PI);

        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);

        if (sudutAngkatTanganPivot > 0.1f && tulangBahuKiri != null && tulangBahuKanan != null)
        {
            float sudutSekarang = sudutAngkatTanganPivot * kurvaPuncak;

            Vector3 posTanganKiriAsli = animator.GetIKPosition(AvatarIKGoal.LeftHand);
            Vector3 posTanganKananAsli = animator.GetIKPosition(AvatarIKGoal.RightHand);

            Vector3 targetKiri = tulangBahuKiri.position + Quaternion.AngleAxis(-sudutSekarang, transform.forward) * (posTanganKiriAsli - tulangBahuKiri.position);
            Vector3 targetKanan = tulangBahuKanan.position + Quaternion.AngleAxis(sudutSekarang, transform.forward) * (posTanganKananAsli - tulangBahuKanan.position);

            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, bobotKaki);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, bobotKaki);
            animator.SetIKPosition(AvatarIKGoal.LeftHand, targetKiri);
            animator.SetIKPosition(AvatarIKGoal.RightHand, targetKanan);
        }
        else
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
        }

        animator.SetLookAtWeight(bobotKaki * 0.7f, 0.2f, 0.8f, 0.5f, 0.5f);
        animator.SetLookAtPosition(transform.position + Vector3.up * 0.9f + movement.PivotTargetDir * 3f);

        if (movement.PivotFromRun)
        {
            animator.bodyPosition += Vector3.down * (lututMerendahSaatRem * kurvaPuncak);

            float sudutCondong = Mathf.Lerp(-7f, 8f, Mathf.SmoothStep(0f, 1f, p)) * bobotKaki;
            float sudutMiring = -turnSign * 7f * kurvaPuncak;
            Quaternion rotCondong = Quaternion.AngleAxis(sudutCondong, transform.right);
            Quaternion rotMiring = Quaternion.AngleAxis(sudutMiring, transform.forward);
            animator.bodyRotation = rotMiring * rotCondong * animator.bodyRotation;
        }

        float tinggiAngkat = movement.PivotFromRun ? tinggiLangkahPivotLari : tinggiLangkahPivotDiam;

        Vector3 posAkhirKakiLangkah = transform.position + (rotasiAkhirBadan * lokalLangkahLantai);
        Vector3 posAkhirKakiPoros = transform.position + (rotasiAkhirBadan * lokalPorosLantai);

        Quaternion rotAkhirKakiLangkah = rotasiAkhirBadan * rotLokalLangkahLantai;
        Quaternion rotAkhirKakiPoros = rotasiAkhirBadan * rotLokalPorosLantai;

        Vector3 titikAwalPoros = movement.PivotFromRun
            ? (transform.position + (rotasiAwalBadan * lokalPorosLantai) + movement.PivotStartForward * 0.08f)
            : posAwalKakiPoros;

        Vector3 titikAwalLangkah = movement.PivotFromRun
            ? (transform.position + (rotasiAwalBadan * lokalLangkahLantai) - movement.PivotStartForward * 0.06f)
            : posAwalKakiLangkah;

        Quaternion rotStartPoros = movement.PivotFromRun ? (rotasiAwalBadan * rotLokalPorosLantai) : rotAwalKakiPoros;
        Quaternion rotStartLangkah = movement.PivotFromRun ? (rotasiAwalBadan * rotLokalLangkahLantai) : rotAwalKakiLangkah;

        float tLangkah = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.55f, p));
        float angkatLangkah = Mathf.Sin(tLangkah * Mathf.PI) * tinggiAngkat;
        Vector3 posKakiLangkah = Vector3.Lerp(titikAwalLangkah, posAkhirKakiLangkah, tLangkah) + Vector3.up * angkatLangkah;
        Quaternion rotKakiLangkah = Quaternion.AngleAxis(totalSudutPutar * tLangkah, Vector3.up) * rotStartLangkah;

        float tPoros = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.95f, p));
        float angkatPoros = Mathf.Sin(tPoros * Mathf.PI) * tinggiAngkat;
        Vector3 posKakiPoros = Vector3.Lerp(titikAwalPoros, posAkhirKakiPoros, tPoros) + Vector3.up * angkatPoros;
        Quaternion rotKakiPoros = Quaternion.AngleAxis(totalSudutPutar * tPoros, Vector3.up) * rotStartPoros;

        if (tLangkah >= 0.99f) rotKakiLangkah = rotAkhirKakiLangkah;
        if (tPoros >= 0.99f) rotKakiPoros = rotAkhirKakiPoros;

        animator.SetIKPositionWeight(kakiLangkah, bobotKaki);
        animator.SetIKRotationWeight(kakiLangkah, bobotKaki);
        animator.SetIKPosition(kakiLangkah, posKakiLangkah);
        animator.SetIKRotation(kakiLangkah, rotKakiLangkah);

        animator.SetIKPositionWeight(kakiPoros, bobotKaki);
        animator.SetIKRotationWeight(kakiPoros, bobotKaki);
        animator.SetIKPosition(kakiPoros, posKakiPoros);
        animator.SetIKRotation(kakiPoros, rotKakiPoros);
    }

    private void JalankanIKBukaPintu(SlidingShojiDoor door)
    {
        float wHand = Mathf.SmoothStep(0f, 1f, door.HandIKWeight);
        float wFoot = Mathf.SmoothStep(0f, 1f, door.FootIKWeight);

        // Turunkan pinggul sangat tipis & condongkan tubuh sedikit saat mendorong (kaki tetap dikunci rata di lantai!)
        if (door.BodyDipOffset > 0.0001f)
        {
            animator.bodyPosition += Vector3.down * (door.BodyDipOffset * wFoot);
        }
        if (door.TorsoLeanAngle > 0.01f)
        {
            Quaternion rotCondong = Quaternion.AngleAxis(door.TorsoLeanAngle * wHand, transform.right);
            animator.bodyRotation = rotCondong * animator.bodyRotation;
        }

        // Pandangan mata mengikuti gagang / arah pintu terbuka
        animator.SetLookAtWeight(wHand * 0.72f, 0.2f, 0.8f, 0.4f, 0.5f);
        animator.SetLookAtPosition(door.LookAtIKTarget);

        // Kedua tangan menempel erat pada gagang besi / tepi panel pintu (tanpa rotasi pergelangan yang kaku)
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, wHand);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, wHand);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, door.LeftHandIKTarget);
        animator.SetIKPosition(AvatarIKGoal.RightHand, door.RightHandIKTarget);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);

        // Hint siku turun & melebar alami agar lengan menekuk luwes (tidak lurus kaku)
        Vector3 facing = door.DoorFacingDirection.sqrMagnitude > 0.01f ? door.DoorFacingDirection : transform.forward;
        Vector3 hintKiri = transform.position + Vector3.up * 0.80f - transform.right * 0.34f - facing * 0.22f;
        Vector3 hintKanan = transform.position + Vector3.up * 0.80f + transform.right * 0.34f - facing * 0.22f;
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, wHand * 0.75f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, wHand * 0.75f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, hintKiri);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, hintKanan);

        // Kunci kedua kaki rata menapak di lantai kayu & ikuti animasi langkah maju (anti melayang!)
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, wFoot);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, wFoot);
        animator.SetIKPosition(AvatarIKGoal.LeftFoot, door.LeftFootIKTarget);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, door.RightFootIKTarget);

        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, wFoot);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, wFoot);
        animator.SetIKRotation(AvatarIKGoal.LeftFoot, door.LeftFootIKRot * rotLokalKakiKiriIdle);
        animator.SetIKRotation(AvatarIKGoal.RightFoot, door.RightFootIKRot * rotLokalKakiKananIdle);
    }

    private void ResetSemuaIK()
    {
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
        animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, 0f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightKnee, 0f);
        animator.SetLookAtWeight(0f);
    }

    private Vector3 CariTitikPermukaanKotak(Vector3 titikBahu, Vector3 arahDorong, Collider boxCol)
    {
        Ray ray = new Ray(titikBahu - arahDorong * 0.4f, arahDorong);
        if (boxCol.Raycast(ray, out RaycastHit hit, 2f))
        {
            return hit.point - arahDorong * jarakTelapakDariDinding;
        }

        Vector3 terdekat = boxCol.ClosestPoint(titikBahu + arahDorong * 0.5f);
        terdekat.y = titikBahu.y;
        return terdekat - arahDorong * jarakTelapakDariDinding;
    }
}