using System.Collections.Generic;
using UnityEngine;

namespace BeyondTheSurface
{
    /// <summary>
    /// The shopping basket. It hangs by its handle from the left controller (it follows as soon as that controller
    /// is tracked, even if it was not at the start), or sits at the lower left of the view without a headset.
    /// Anything let go inside it, or that falls into it, is caught and stacked.
    /// </summary>
    public class S2Basket : MonoBehaviour
    {
        public static S2Basket Instance { get; private set; }
        public static System.Action<S2Grabbable> ItemAdded;

        [Tooltip("Inner volume (local, metres) that counts as 'inside the basket'")]
        public Vector3 innerSize = new Vector3(0.42f, 0.22f, 0.3f);
        public Vector3 innerCenter = new Vector3(0f, -0.08f, 0f);
        [Tooltip("How far the handle hangs below the controller")]
        public float hangBelow = 0.19f;

        Transform leftCtrl, cam;
        readonly List<S2Grabbable> items = new List<S2Grabbable>();
        BoxCollider zone;

        void Awake()
        {
            Instance = this;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;   // the basket itself never pushes the player
            zone = gameObject.AddComponent<BoxCollider>();
            zone.isTrigger = true; zone.center = innerCenter; zone.size = innerSize;
            var rb = GetComponent<Rigidbody>(); if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
        }

        void Start()
        {
            leftCtrl = WristWatch.FindByName("Left Controller");
            var c = Camera.main; cam = c != null ? c.transform : null;
            transform.SetParent(null, true);
        }

        void LateUpdate()
        {
            bool tracked = leftCtrl != null && leftCtrl.gameObject.activeInHierarchy && leftCtrl.localPosition.sqrMagnitude > 1e-6f;
            if (tracked)
            {
                // hangs straight down from the hand, turning only with the hand's heading (like a real basket)
                Vector3 fwd = leftCtrl.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = leftCtrl.up; fwd.y = 0f;
                transform.SetPositionAndRotation(leftCtrl.position + Vector3.down * hangBelow, Quaternion.LookRotation(fwd.normalized, Vector3.up));
            }
            else if (cam != null)
            {
                // no headset / no left controller: lower left of the view, tilted so you can see inside
                Vector3 f = cam.forward; f.y = 0f; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
                Vector3 r = Vector3.Cross(Vector3.up, f);
                transform.SetPositionAndRotation(cam.position + f * 0.62f - r * 0.26f + Vector3.down * 0.33f, Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(-25f, 0f, 0f));
            }
        }

        public bool Contains(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world) - innerCenter;
            Vector3 h = innerSize * 0.5f + Vector3.one * 0.08f;   // a little forgiving: dropping onto the rim counts
            return Mathf.Abs(p.x) < h.x && Mathf.Abs(p.y) < h.y + 0.1f && Mathf.Abs(p.z) < h.z;
        }

        public void Add(S2Grabbable g)
        {
            if (g == null) return;
            if (!items.Contains(g)) items.Add(g);
            g.InBasket = true;
            var rb = g.GetComponent<Rigidbody>(); if (rb != null) { rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; }
            g.transform.SetParent(transform, true);
            int i = items.IndexOf(g);
            int col = i % 3, row = (i / 3) % 2, layer = i / 6;
            g.transform.localPosition = new Vector3((col - 1) * 0.12f, innerCenter.y - innerSize.y * 0.5f + 0.06f + layer * 0.07f, (row - 0.5f) * 0.14f);
            g.transform.localRotation = Quaternion.identity;
            ItemAdded?.Invoke(g);
        }

        public void Remove(S2Grabbable g) { items.Remove(g); if (g != null) g.InBasket = false; }

        // something dynamic falling into the basket (e.g. dropped from above)
        void OnTriggerEnter(Collider other)
        {
            var g = other.GetComponentInParent<S2Grabbable>();
            if (g == null || g.InBasket) return;
            var gi = g.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (gi != null && gi.isSelected) return;
            var rb = g.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) Add(g);
        }
    }
}
