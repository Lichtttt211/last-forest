using UnityEngine;
using UnityEngine.InputSystem;

namespace LastForest
{
    /// <summary>
    /// Sutradara atmosfer latar belakang Main Menu:
    /// - Gerakan kamera bernafas sinematik sangat halus + parallax mouse lembut.
    /// - Animasi denyut cahaya godrays & kedipan lentera hangat di hutan kabut.
    /// </summary>
    public class MainMenuBackdropDirector : MonoBehaviour
    {
        [Header("Kamera Bernafas & Parallax Halus")]
        public float breathAmplitudeX = 0.28f;
        public float breathAmplitudeY = 0.14f;
        public float breathSpeed = 0.24f;
        public float mouseParallaxX = 0.42f;
        public float mouseParallaxY = 0.18f;
        public float parallaxSmooth = 2.2f;
        public float subtleYawSway = 0.85f;

        [Header("Cahaya Lentera Hangat & Godrays")]
        public Light warmAccentLight;
        public float warmLightBaseIntensity = 18f;
        public float warmLightFlickerAmount = 2.4f;
        public Transform[] godrayShafts;

        private Vector3 basePos;
        private Quaternion baseRot;
        private Vector2 smoothedMouse;
        private float[] shaftBaseAlpha;
        private Material[] shaftMats;
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");

        private void Start()
        {
            basePos = transform.position;
            baseRot = transform.rotation;

            if (warmAccentLight != null && warmLightBaseIntensity <= 0.01f)
            {
                warmLightBaseIntensity = warmAccentLight.intensity;
            }

            if (godrayShafts != null && godrayShafts.Length > 0)
            {
                shaftMats = new Material[godrayShafts.Length];
                shaftBaseAlpha = new float[godrayShafts.Length];
                for (int i = 0; i < godrayShafts.Length; i++)
                {
                    if (godrayShafts[i] == null) continue;
                    Renderer r = godrayShafts[i].GetComponent<Renderer>();
                    if (r != null)
                    {
                        shaftMats[i] = r.material;
                        if (shaftMats[i].HasProperty(BaseColorProp))
                        {
                            shaftBaseAlpha[i] = shaftMats[i].GetColor(BaseColorProp).a;
                        }
                    }
                }
            }
        }

        private void LateUpdate()
        {
            float t = Time.unscaledTime;

            // Mouse parallax lembut (-1..+1)
            Vector2 targetMouse = Vector2.zero;
            if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mp = Mouse.current.position.ReadValue();
                targetMouse.x = Mathf.Clamp((mp.x / Screen.width - 0.5f) * 2f, -1f, 1f);
                targetMouse.y = Mathf.Clamp((mp.y / Screen.height - 0.5f) * 2f, -1f, 1f);
            }
            smoothedMouse = Vector2.Lerp(smoothedMouse, targetMouse, Time.unscaledDeltaTime * parallaxSmooth);

            // Gerakan kamera bernafas sinematik (lambat & tenang seperti video latar)
            float bx = Mathf.Sin(t * breathSpeed) * breathAmplitudeX;
            float by = Mathf.Sin(t * breathSpeed * 1.37f + 0.8f) * breathAmplitudeY;
            float bz = Mathf.Cos(t * breathSpeed * 0.72f) * (breathAmplitudeX * 0.5f);

            Vector3 localOffset = new Vector3(bx + smoothedMouse.x * mouseParallaxX, by + smoothedMouse.y * mouseParallaxY, bz);
            transform.position = basePos + baseRot * localOffset;

            float yaw = Mathf.Sin(t * breathSpeed * 0.85f) * subtleYawSway + smoothedMouse.x * 0.9f;
            float pitch = -smoothedMouse.y * 0.45f;
            transform.rotation = baseRot * Quaternion.Euler(pitch, yaw, 0f);

            // Kedipan halus cahaya hangat
            if (warmAccentLight != null)
            {
                float n = (Mathf.PerlinNoise(t * 1.85f, 0.31f) - 0.5f) * 2f;
                warmAccentLight.intensity = Mathf.Max(0f, warmLightBaseIntensity + n * warmLightFlickerAmount);
            }

            // Denyut kabut halus pada berkas godrays
            if (shaftMats != null)
            {
                for (int i = 0; i < shaftMats.Length; i++)
                {
                    if (shaftMats[i] == null || !shaftMats[i].HasProperty(BaseColorProp)) continue;
                    Color c = shaftMats[i].GetColor(BaseColorProp);
                    float pulse = 0.84f + 0.16f * Mathf.Sin(t * (0.42f + i * 0.09f) + i * 1.3f);
                    c.a = shaftBaseAlpha[i] * pulse;
                    shaftMats[i].SetColor(BaseColorProp, c);
                }
            }
        }
    }
}
