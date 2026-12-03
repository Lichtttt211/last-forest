using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class ShootableTarget : MonoBehaviour
{
    [Header("Health Target")]
    public bool instantKillOnHit = false;
    public float maxHealth = 100f;
    public float currentHealth = 100f;
    public bool autoRespawn = true;
    public float respawnDelay = 4.0f;

    [Header("Efek Tertembak")]
    public Color hitFlashColor = new Color(1f, 0.25f, 0.2f, 1f);
    public float flashDuration = 0.14f;
    public float knockbackDistance = 0.35f;

    [Header("Events (untuk dihubungkan ke karakter lain)")]
    public UnityEvent<float> onDamaged;
    public UnityEvent onDied;

    public bool IsAlive => !isDead;

    public void ResetTargetState()
    {
        if (flashRoutine != null) { StopCoroutine(flashRoutine); flashRoutine = null; }
        if (wobbleRoutine != null) { StopCoroutine(wobbleRoutine); wobbleRoutine = null; }
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child != null && child.name == "ShotgunPelletMark") Destroy(child.gameObject);
        }
        currentHealth = maxHealth;
        isDead = false;
        RestoreColors();
    }

    private bool isDead = false;
    private Vector3 initialPos;
    private Quaternion initialRot;
    private Renderer[] renderers;
    private Color[] originalColors;
    private Coroutine flashRoutine;
    private Coroutine wobbleRoutine;
    private WoodenCrateShatter crateShatter;
    private AruRagdollDeath ragdollDeath;
    private Vector3 lastHitPoint;

    private void Awake()
    {
        currentHealth = maxHealth;
        initialPos = transform.position;
        initialRot = transform.rotation;
        crateShatter = GetComponent<WoodenCrateShatter>();
        ragdollDeath = GetComponent<AruRagdollDeath>();

        renderers = GetComponentsInChildren<Renderer>(true);
        originalColors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            Material m = renderers[i].material;
            if (m.HasProperty("_BaseColor")) originalColors[i] = m.GetColor("_BaseColor");
            else if (m.HasProperty("_Color")) originalColors[i] = m.GetColor("_Color");
            else originalColors[i] = Color.white;
        }
    }

    public void TakeShotgunHit(float damage, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isDead) return;

        lastHitPoint = hitPoint;
        currentHealth = instantKillOnHit ? 0f : Mathf.Max(0f, currentHealth - damage);
        onDamaged?.Invoke(currentHealth);

        // Jika instantKillOnHit aktif (sekali tembak langsung mati, tanpa HP!)
        if (instantKillOnHit && crateShatter == null)
        {
            Vector3 flatKillDir = new Vector3(hitDirection.x, 0f, hitDirection.z);
            Die(flatKillDir);
            return;
        }

        // Jika objek ini adalah peti kayu dengan WoodenCrateShatter, langsung pecahkan saat HP habis!
        if (crateShatter != null)
        {
            if (currentHealth <= 0f)
            {
                isDead = true;
                onDied?.Invoke();
                crateShatter.Shatter(hitPoint, hitDirection);
            }
            return;
        }

        Vector3 flatDir = new Vector3(hitDirection.x, 0f, hitDirection.z);
        if (flatDir.sqrMagnitude > 0.001f)
        {
            CharacterController cc = GetComponent<CharacterController>();
            Rigidbody rb = GetComponent<Rigidbody>();
            if (cc != null && cc.enabled)
            {
                cc.Move(flatDir.normalized * (knockbackDistance * 0.25f));
            }
            else if (rb != null && !rb.isKinematic)
            {
                rb.AddForce(flatDir.normalized * (knockbackDistance * 12f), ForceMode.Impulse);
            }
            else
            {
                transform.position += flatDir.normalized * (knockbackDistance * 0.18f);
                if (wobbleRoutine == null) wobbleRoutine = StartCoroutine(HitWobbleRoutine(flatDir.normalized));
            }
        }

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(HitFlashRoutine());

        if (currentHealth <= 0f)
        {
            Die(flatDir);
        }
    }

    private void Die(Vector3 fallDir)
    {
        isDead = true;
        if (wobbleRoutine != null) { StopCoroutine(wobbleRoutine); wobbleRoutine = null; }
        onDied?.Invoke();

        // Jika karakter Aru punya AruRagdollDeath -> langsung jatuh bebas ragdoll, terbaring mati, lalu restart!
        if (ragdollDeath != null)
        {
            ragdollDeath.TriggerRagdollDeath(lastHitPoint, fallDir);
            return;
        }

        StartCoroutine(FallAndRespawnRoutine(fallDir));
    }

    private IEnumerator HitWobbleRoutine(Vector3 dir)
    {
        Quaternion baseRot = transform.rotation;
        Vector3 axis = Vector3.Cross(Vector3.up, dir);
        if (axis.sqrMagnitude < 0.001f) axis = transform.right;

        float duration = 0.26f;
        float t = 0f;
        while (t < duration && !isDead)
        {
            t += Time.deltaTime;
            float n = t / duration;
            float angle = Mathf.Sin(n * Mathf.PI * 2.5f) * Mathf.Exp(-n * 3.8f) * 16f;
            transform.rotation = Quaternion.AngleAxis(angle, axis.normalized) * baseRot;
            yield return null;
        }
        if (!isDead) transform.rotation = baseRot;
        wobbleRoutine = null;
    }

    private IEnumerator HitFlashRoutine()
    {
        SetColor(hitFlashColor);
        yield return new WaitForSeconds(flashDuration);
        RestoreColors();
    }

    private IEnumerator FallAndRespawnRoutine(Vector3 fallDir)
    {
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null)
        {
            // Karakter pemain (Aru): flash merah + jeda singkat lalu respawn rapi tanpa merusak rotasi controller
            SetColor(hitFlashColor);
            if (autoRespawn)
            {
                yield return new WaitForSeconds(Mathf.Min(respawnDelay, 1.8f));
                cc.enabled = false;
                transform.position = initialPos;
                transform.rotation = initialRot;
                cc.enabled = true;
                currentHealth = maxHealth;
                isDead = false;
                RestoreColors();
            }
            yield break;
        }

        Quaternion startRot = transform.rotation;
        Vector3 axis = Vector3.Cross(Vector3.up, fallDir.sqrMagnitude > 0.001f ? fallDir.normalized : transform.forward);
        if (axis.sqrMagnitude < 0.001f) axis = transform.right;
        Quaternion fallenRot = Quaternion.AngleAxis(86f, axis.normalized) * startRot;

        float t = 0f;
        while (t < 0.42f)
        {
            t += Time.deltaTime;
            float p = t / 0.42f;
            // Percepatan jatuh alami karena gravitasi (ease-in) + sedikit pantulan
            float ease = p < 0.82f ? (p / 0.82f) * (p / 0.82f) : 1f - Mathf.Sin(((p - 0.82f) / 0.18f) * Mathf.PI) * 0.045f;
            transform.rotation = Quaternion.SlerpUnclamped(startRot, fallenRot, ease);
            yield return null;
        }
        transform.rotation = fallenRot;

        if (autoRespawn)
        {
            yield return new WaitForSeconds(respawnDelay);

            // Bersihkan bekas lubang peluru sebelum respawn
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
            {
                if (child != null && child.name == "ShotgunPelletMark") Destroy(child.gameObject);
            }

            currentHealth = maxHealth;
            isDead = false;
            transform.position = initialPos;
            transform.rotation = initialRot;
            RestoreColors();
        }
    }

    private void SetColor(Color c)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            Material m = renderers[i].material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }

    private void RestoreColors()
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            Material m = renderers[i].material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", originalColors[i]);
            if (m.HasProperty("_Color")) m.SetColor("_Color", originalColors[i]);
        }
    }
}
