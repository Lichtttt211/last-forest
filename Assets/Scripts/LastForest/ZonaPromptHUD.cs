using UnityEngine;
using UnityEngine.InputSystem;

namespace LastForest
{
    /// <summary>
    /// Zona trigger ringan untuk memunculkan prompt UI LastForest (HUDPromptsUI) saat pemain masuk ke area ini.
    /// Contoh: "Press (Space) to Jump" tepat sebelum jebakan tali di Map 1.
    /// Bisa digeser & diubah ukuran BoxCollider-nya langsung di Scene View.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(BoxCollider))]
    public class ZonaPromptHUD : MonoBehaviour
    {
        [Header("Teks Prompt (Menggunakan HUDPromptsUI Asli)")]
        public string prefixText = "Press";
        public string keyLabel = "Space";
        public string actionText = "to Jump";

        [Header("Tombol Pemicu Animasi Klik")]
        public Key triggerKey = Key.Space;
        public Key alternateTriggerKey = Key.None;
        [Tooltip("Jika aktif, setelah pemain menekan tombolnya sekali di zona ini, prompt tidak muncul ulang.")]
        public bool sekaliSajaSetelahDitekan = true;

        [Header("Visual Gizmo di Scene View")]
        public Color warnaGizmo = new Color(0.25f, 0.85f, 1.0f, 0.25f);

        private bool playerInside = false;
        private bool promptActive = false;
        private bool completed = false;

        private void Reset()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(4.8f, 4.5f, 7.5f);
            col.center = Vector3.zero;
        }

        private void Awake()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnValidate()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null && !col.isTrigger) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!Application.isPlaying || other == null || completed) return;
            if (other.GetComponentInParent<PlayerMovement>() == null) return;

            playerInside = true;
            if (!promptActive && HUDPromptsUI.Instance != null)
            {
                promptActive = true;
                HUDPromptsUI.Instance.ShowPrompt(keyLabel, actionText, prefixText);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!Application.isPlaying || other == null) return;
            if (other.GetComponentInParent<PlayerMovement>() == null) return;

            playerInside = false;
            if (promptActive)
            {
                promptActive = false;
                HUDPromptsUI.Instance?.HidePrompt();
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || !playerInside || !promptActive || completed) return;

            var kb = Keyboard.current;
            bool pressed = kb != null && (
                (triggerKey != Key.None && kb[triggerKey].wasPressedThisFrame) ||
                (alternateTriggerKey != Key.None && kb[alternateTriggerKey].wasPressedThisFrame));
            if (pressed)
            {
                promptActive = false;
                if (sekaliSajaSetelahDitekan) completed = true;
                HUDPromptsUI.Instance?.TriggerPressFeedback(true);
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying && promptActive)
            {
                promptActive = false;
                HUDPromptsUI.Instance?.HidePrompt();
            }
        }

        private void OnDrawGizmos()
        {
            BoxCollider col = GetComponent<BoxCollider>();
            if (col == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = warnaGizmo;
            Gizmos.DrawCube(col.center, col.size);
            Gizmos.color = new Color(warnaGizmo.r, warnaGizmo.g, warnaGizmo.b, 0.85f);
            Gizmos.DrawWireCube(col.center, col.size);
        }
    }
}
