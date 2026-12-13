using UnityEngine;

namespace BeyondTheSurface
{
    /// <summary>
    /// A light that lives: a candle that breathes, or a tired fluorescent tube that stutters.
    /// "powered" switches it off smoothly (used by the Context Shift and the ending).
    /// </summary>
    public class S2Flicker : MonoBehaviour
    {
        public enum Mode { Candle, Fluorescent, Steady }
        public Mode mode = Mode.Candle;
        public Light targetLight;
        public Renderer glowRenderer;
        [ColorUsage(false, true)] public Color glowColor = Color.white;
        public bool powered = true;
        [Tooltip("Extra brightness multiplier the scenario animates (0..1)")] [Range(0, 1)] public float dim = 1f;
        [Tooltip("Fluorescent: average seconds between stutters")] public float stutterEvery = 4f;
        public AudioSource buzz;

        float baseIntensity, level = 1f, seed, nextStutter, stutterEnd;
        Material mat;

        void Start()
        {
            if (targetLight == null) targetLight = GetComponentInChildren<Light>();
            if (targetLight != null) baseIntensity = targetLight.intensity;
            if (glowRenderer != null)
            {
                mat = glowRenderer.material;
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            seed = Random.value * 100f;
            nextStutter = Time.time + Random.Range(1f, stutterEvery * 2f);
        }

        void Update()
        {
            float t = Time.time;
            level = Mathf.MoveTowards(level, powered ? 1f : 0f, Time.deltaTime * (mode == Mode.Candle ? 0.8f : 6f));
            float k = 1f;
            switch (mode)
            {
                case Mode.Candle:
                    k = 0.78f + 0.16f * Mathf.PerlinNoise(seed, t * 2.3f) + 0.08f * Mathf.PerlinNoise(seed + 7f, t * 9f);
                    break;
                case Mode.Fluorescent:
                    if (t > nextStutter) { stutterEnd = t + Random.Range(0.05f, 0.35f); nextStutter = t + Random.Range(stutterEvery * 0.4f, stutterEvery * 1.8f); }
                    if (t < stutterEnd) k = Mathf.PerlinNoise(seed, t * 40f) > 0.5f ? 1f : 0.08f;
                    break;
            }
            float v = k * level * dim;
            if (targetLight != null) { targetLight.intensity = baseIntensity * v; targetLight.enabled = v > 0.001f; }
            if (mat != null) mat.SetColor("_EmissionColor", glowColor * v);
            if (buzz != null) buzz.volume = Mathf.Lerp(0f, 0.35f, level) * (k > 0.5f ? 1f : 0.2f);
        }
    }
}
