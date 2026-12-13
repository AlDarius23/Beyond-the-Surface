using UnityEngine;

namespace BeyondTheSurface
{
    /// <summary>
    /// An object in Elena's apartment that carries one of her thoughts (V02..V07).
    /// It glows faintly while you look at it; looking for a moment or picking it up plays the line once.
    /// </summary>
    public class S2Interactable : MonoBehaviour
    {
        public string lineId = "V02";
        [Tooltip("Gaze radius around the object's centre, metres")] public float radius = 0.25f;
        public bool Triggered { get; set; }
        public float GazeTime { get; set; }
        public float SecondsSpent { get; set; }

        Renderer[] rends;
        Material[] mats;
        float glow;

        public Vector3 Center
        {
            get
            {
                if (rends == null || rends.Length == 0) return transform.position;
                var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds); return b.center;
            }
        }

        void Start()
        {
            rends = GetComponentsInChildren<Renderer>();
            mats = new Material[rends.Length];
            for (int i = 0; i < rends.Length; i++) { mats[i] = rends[i].material; mats[i].EnableKeyword("_EMISSION"); }
        }

        /// <summary>0..1 how much the object should glow this frame (set by the scenario).</summary>
        public void SetGlow(float target)
        {
            glow = Mathf.MoveTowards(glow, target, Time.deltaTime * 2f);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 3f);
            Color c = new Color(1f, 0.78f, 0.5f) * (0.18f * glow * pulse);
            if (mats != null) foreach (var m in mats) if (m != null) m.SetColor("_EmissionColor", c);
        }
    }
}
