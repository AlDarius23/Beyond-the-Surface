using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BeyondTheSurface
{
    /// <summary>
    /// Anything in the shop you can pick up. It waits still on its shelf (kinematic) until grabbed;
    /// once you let go it becomes a normal physical object, unless you let go of it inside the basket.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class S2Grabbable : MonoBehaviour
    {
        [Tooltip("What it counts as on the shopping list: pâine, lapte, mere, or empty")]
        public string kind = "";
        public bool InBasket { get; set; }
        public static System.Action<S2Grabbable> Released;
        public static System.Action<S2Grabbable> Grabbed;

        XRGrabInteractable grab;
        Rigidbody rb;

        void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            rb = GetComponent<Rigidbody>();
            grab.selectEntered.AddListener(_ => { Grabbed?.Invoke(this); });
            grab.selectExited.AddListener(_ => StartCoroutine(AfterRelease()));
        }

        IEnumerator AfterRelease()
        {
            yield return null;                       // let XRI finish its own drop first (it restores the old physics state)
            if (grab.isSelected) yield break;
            var basket = S2Basket.Instance;
            if (basket != null && basket.Contains(transform.position)) { basket.Add(this); yield break; }
            if (InBasket && basket != null) basket.Remove(this);
            MakePhysical();
            Released?.Invoke(this);
        }

        public void MakePhysical()
        {
            InBasket = false;
            if (transform.parent != null && S2Basket.Instance != null && transform.parent == S2Basket.Instance.transform) transform.SetParent(null, true);
            if (rb != null) { rb.isKinematic = false; rb.useGravity = true; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.WakeUp(); }
        }
    }
}
