using System.Collections;
using UnityEngine;

namespace BeyondTheSurface
{
    /// <summary>
    /// Procedural life for the stand-in characters (Blender figures named CHR_&lt;Name&gt; with _Body, _Head, _ArmR children):
    /// breathing, head that turns to whoever matters, a nod while talking, the coin-counting arm, a slow walk.
    /// Swap for Mixamo animations later; the scenario only calls the public members.
    /// </summary>
    public class S2Npc : MonoBehaviour
    {
        public Transform lookTarget;
        [Tooltip("0 = upright, 1 = Elena's tired hunch")] public float age = 0f;
        public bool talking, counting;
        public bool IsWalking { get; private set; }

        Transform body, head, armR;
        Quaternion headRest, armRest;
        Vector3 bodyRest;
        float seed, nodAmp;
        Quaternion headLook;

        void Awake()
        {
            foreach (Transform c in GetComponentsInChildren<Transform>(true))
            {
                if (c.name.EndsWith("_Body")) body = c;
                else if (c.name.EndsWith("_Head")) head = c;
                else if (c.name.EndsWith("_ArmR")) armR = c;
            }
            if (head != null) headRest = head.localRotation;
            if (armR != null) armRest = armR.localRotation;
            if (body != null) bodyRest = body.localPosition;
            headLook = headRest;
            seed = Random.value * 10f;
        }

        void Update()
        {
            float t = Time.time + seed;
            float breathe = Mathf.Sin(t * (age > 0.5f ? 1.6f : 2.1f));
            if (body != null)
            {
                body.localScale = new Vector3(1f, 1f + 0.006f * breathe, 1f + 0.004f * breathe);
                float bob = IsWalking ? Mathf.Abs(Mathf.Sin(t * 5.5f)) * 0.025f : 0f;
                body.localPosition = bodyRest + new Vector3(0f, bob, 0f);
            }

            if (head != null)
            {
                Quaternion want = headRest;
                if (lookTarget != null)
                {
                    Vector3 d = transform.InverseTransformDirection(lookTarget.position - head.position);
                    float yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -65f, 65f);
                    float pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -25f, 30f);
                    want = Quaternion.Euler(pitch + age * 8f, yaw, 0f) * headRest;
                }
                else want = Quaternion.Euler(age * 10f, Mathf.Sin(t * 0.3f) * 6f, 0f) * headRest;
                headLook = Quaternion.Slerp(headLook, want, Time.deltaTime * 2.5f);
                nodAmp = Mathf.MoveTowards(nodAmp, talking ? 1f : 0f, Time.deltaTime * 3f);
                float nod = nodAmp * (Mathf.Sin(t * 6.3f) * 3.5f + Mathf.Sin(t * 2.1f) * 2f);
                head.localRotation = headLook * Quaternion.Euler(nod, nodAmp * Mathf.Sin(t * 1.7f) * 4f, 0f);
            }

            if (armR != null)
            {
                Quaternion want = counting
                    ? Quaternion.Euler(-48f + Mathf.Sin(t * 4.5f) * 6f, 0f, Mathf.Sin(t * 2.2f) * 4f) * armRest
                    : IsWalking ? Quaternion.Euler(Mathf.Sin(t * 5.5f * 0.5f) * 12f, 0f, 0f) * armRest
                    : armRest;
                armR.localRotation = Quaternion.Slerp(armR.localRotation, want, Time.deltaTime * 4f);
            }
        }

        /// <summary>The hand position (for the coin), in world space.</summary>
        public Vector3 HandPosition => armR != null ? armR.position + armR.rotation * new Vector3(0f, -0.5f, 0.15f) : transform.position + Vector3.up;

        public IEnumerator WalkTo(Vector3[] points, float speed)
        {
            IsWalking = true;
            foreach (var p in points)
            {
                Vector3 target = new Vector3(p.x, transform.position.y, p.z);
                while ((target - transform.position).sqrMagnitude > 0.0025f)
                {
                    Vector3 dir = target - transform.position;
                    Quaternion face = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z));
                    transform.rotation = Quaternion.Slerp(transform.rotation, face, Time.deltaTime * 4f);
                    transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
                    yield return null;
                }
            }
            IsWalking = false;
        }

        public IEnumerator TurnTo(Vector3 worldPoint, float seconds)
        {
            Vector3 d = worldPoint - transform.position; d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) yield break;
            Quaternion from = transform.rotation, to = Quaternion.LookRotation(d);
            for (float t = 0; t < seconds; t += Time.deltaTime) { transform.rotation = Quaternion.Slerp(from, to, t / seconds); yield return null; }
            transform.rotation = to;
        }
    }
}
