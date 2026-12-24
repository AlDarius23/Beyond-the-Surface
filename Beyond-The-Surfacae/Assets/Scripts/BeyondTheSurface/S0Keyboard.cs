using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace BeyondTheSurface
{
    /// <summary>
    /// A floating keyboard for VR, built from simple quads and text so it needs no extra package.
    /// Press a key by pointing at it with either controller and pulling the trigger, by poking it with the
    /// controller tip, or with the mouse (desktop). The physical keyboard is handled by the scenario.
    /// Keys lie in the local XY plane and face the player (-Z side), like TextFactory text.
    /// </summary>
    public class S0Keyboard : MonoBehaviour
    {
        public class Key
        {
            public string value, label;
            public Vector2 center, half;
            public Renderer quad;
            public TextMeshPro text;
            public float flash;
        }

        public event Action<string> Pressed;
        public TMP_FontAsset font;
        public Material textMaterial;
        public Color keyColor = new Color(0.24f, 0.21f, 0.2f, 0.97f);
        public Color hoverColor = new Color(0.5f, 0.4f, 0.26f, 0.98f);
        public Color pressColor = new Color(0.85f, 0.68f, 0.35f, 1f);

        readonly List<Key> keys = new List<Key>();
        Transform[] hands = new Transform[2];
        LineRenderer[] rays = new LineRenderer[2];
        Transform[] dots = new Transform[2];
        bool[] pokeInside = new bool[2];
        float[] cooldown = new float[2];
        InputAction trigL, trigR;
        Key[] hover = new Key[2];
        AudioSource click;
        Vector2 min, max;

        static AudioClip _click;
        static AudioClip Click()
        {
            if (_click != null) return _click;
            int n = 1100; var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / 22050f; d[i] = 0.35f * Mathf.Exp(-t * 90f) * Mathf.Sin(2f * Mathf.PI * 1600f * t); }
            _click = AudioClip.Create("key_click", n, 1, 22050, false); _click.SetData(d, 0); return _click;
        }

        /// <summary>rows: each key is "label|value|width" (value and width optional; width in key units).</summary>
        public void Build(string[][] rows, float unit = 0.052f, float gap = 0.006f)
        {
            foreach (Transform c in transform) Destroy(c.gameObject);
            keys.Clear();
            float y = 0f;
            min = new Vector2(float.MaxValue, float.MaxValue); max = new Vector2(float.MinValue, float.MinValue);
            foreach (var row in rows)
            {
                float total = 0f; var specs = new List<(string l, string v, float w)>();
                foreach (var k in row)
                {
                    var p = k.Split('|');
                    string l = p[0], v = p.Length > 1 && p[1].Length > 0 ? p[1] : p[0];
                    float w = p.Length > 2 ? float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) : 1f;
                    specs.Add((l, v, w)); total += w * unit + gap;
                }
                float x = -total * 0.5f;
                foreach (var sp in specs)
                {
                    float w = sp.w * unit;
                    var key = new Key { value = sp.v, label = sp.l, center = new Vector2(x + w * 0.5f, y), half = new Vector2(w * 0.5f, unit * 0.5f) };
                    var q = TextFactory.Panel("Key_" + sp.v, transform, new Vector3(key.center.x, key.center.y, 0f), Quaternion.identity, new Vector2(w, unit), keyColor);
                    key.quad = q.GetComponent<Renderer>();
                    key.quad.sharedMaterial.renderQueue = 2990;          // keys over the frame, labels (3000) over the keys
                    key.text = TextFactory.Create("KeyLabel", sp.l, transform, new Vector3(key.center.x, key.center.y, -0.002f), Quaternion.identity,
                        new Vector2(w * 0.86f, unit * 0.7f), new Color(1f, 0.97f, 0.9f), TextAlignmentOptions.Center, false, 0.32f);
                    if (font != null) key.text.font = font;
                    if (textMaterial != null) key.text.fontSharedMaterial = textMaterial;
                    keys.Add(key);
                    min = Vector2.Min(min, key.center - key.half); max = Vector2.Max(max, key.center + key.half);
                    x += w + gap;
                }
                y -= unit + gap;
            }
            // backplate
            Vector2 size = max - min + Vector2.one * 0.03f, mid = (min + max) * 0.5f;
            var back = TextFactory.Panel("KeyboardBack", transform, new Vector3(mid.x, mid.y, 0.006f), Quaternion.identity, size, new Color(0.55f, 0.42f, 0.22f, 0.9f));     // a thin gold frame around the keys
            back.GetComponent<Renderer>().sharedMaterial.renderQueue = 2980;
        }

        public void SetLabel(string value, string label)
        {
            foreach (var k in keys) if (k.value == value) { k.label = label; k.text.text = label; }
        }

        void Start()
        {
            hands[0] = WristWatch.FindByName("Left Controller");
            hands[1] = WristWatch.FindByName("Right Controller");
            trigL = new InputAction("KB TrigL", InputActionType.Button);
            trigL.AddBinding("<XRController>{LeftHand}/{TriggerButton}"); trigL.AddBinding("<XRController>{LeftHand}/triggerPressed");
            trigR = new InputAction("KB TrigR", InputActionType.Button);
            trigR.AddBinding("<XRController>{RightHand}/{TriggerButton}"); trigR.AddBinding("<XRController>{RightHand}/triggerPressed");
            trigL.Enable(); trigR.Enable();
            for (int i = 0; i < 2; i++)
            {
                var g = new GameObject("KeyboardRay" + i); g.transform.SetParent(transform, false);
                var lr = g.AddComponent<LineRenderer>(); lr.positionCount = 2; lr.widthMultiplier = 0.003f; lr.useWorldSpace = true;
                lr.material = TextFactory.NewSpriteMaterial(new Color(1f, 0.85f, 0.55f, 0.7f)); lr.enabled = false;
                rays[i] = lr;
                var d = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(d.GetComponent<Collider>());
                d.transform.SetParent(transform, false); d.transform.localScale = Vector3.one * 0.012f;
                d.GetComponent<Renderer>().sharedMaterial = TextFactory.NewSpriteMaterial(new Color(1f, 0.9f, 0.6f, 1f)); d.SetActive(false);
                dots[i] = d.transform;
            }
            click = gameObject.AddComponent<AudioSource>(); click.spatialBlend = 1f; click.playOnAwake = false; click.maxDistance = 6f;
        }

        void OnDestroy() { trigL?.Dispose(); trigR?.Dispose(); }

        Key KeyAt(Vector3 local)
        {
            foreach (var k in keys)
                if (Mathf.Abs(local.x - k.center.x) <= k.half.x && Mathf.Abs(local.y - k.center.y) <= k.half.y) return k;
            return null;
        }

        bool RayHit(Ray r, out Vector3 local, out Vector3 world)
        {
            local = world = Vector3.zero;
            var plane = new Plane(-transform.forward, transform.position);
            if (!plane.Raycast(r, out float d) || d > 4f) return false;
            world = r.GetPoint(d); local = transform.InverseTransformPoint(world);
            return local.x > min.x - 0.05f && local.x < max.x + 0.05f && local.y > min.y - 0.05f && local.y < max.y + 0.05f;
        }

        void Press(Key k, int hand)
        {
            if (k == null) return;
            k.flash = 1f;
            if (click != null) click.PlayOneShot(Click(), 0.7f);
            if (hand >= 0 && hands[hand] != null) { var h = hands[hand].GetComponent<HapticImpulsePlayer>(); if (h != null) h.SendHapticImpulse(0.25f, 0.04f); }
            Pressed?.Invoke(k.value);
        }

        void Update()
        {
            for (int i = 0; i < 2; i++) { hover[i] = null; cooldown[i] -= Time.deltaTime; }
            for (int i = 0; i < 2; i++)
            {
                var h = hands[i];
                if (h == null || !h.gameObject.activeInHierarchy || h.localPosition.sqrMagnitude < 1e-6f) { rays[i].enabled = false; dots[i].gameObject.SetActive(false); continue; }
                // poke with the controller tip
                Vector3 tip = h.position + h.forward * 0.07f;
                Vector3 lt = transform.InverseTransformPoint(tip);
                var pk = (lt.z > -0.012f && lt.z < 0.04f) ? KeyAt(lt) : null;
                if (pk != null) { hover[i] = pk; if (!pokeInside[i] && cooldown[i] <= 0f) { Press(pk, i); cooldown[i] = 0.3f; } pokeInside[i] = true; }
                else pokeInside[i] = false;
                // point and pull the trigger
                bool hit = RayHit(new Ray(h.position, h.forward), out var local, out var world);
                rays[i].enabled = hit; dots[i].gameObject.SetActive(hit);
                if (hit)
                {
                    rays[i].SetPosition(0, h.position); rays[i].SetPosition(1, world); dots[i].position = world;
                    var k = KeyAt(local); if (k != null) hover[i] = k;
                    var trig = i == 0 ? trigL : trigR;
                    if (k != null && trig.WasPressedThisFrame()) Press(k, i);
                }
            }
            // desktop: mouse click
            var mouse = Mouse.current; var cam = Camera.main;
            if (mouse != null && cam != null && mouse.leftButton.wasPressedThisFrame)
            {
                var r = cam.ScreenPointToRay(mouse.position.ReadValue());
                if (RayHit(r, out var local, out _)) Press(KeyAt(local), -1);
            }
            foreach (var k in keys)
            {
                k.flash = Mathf.MoveTowards(k.flash, 0f, Time.deltaTime * 5f);
                bool hv = k == hover[0] || k == hover[1];
                var c = Color.Lerp(hv ? hoverColor : keyColor, pressColor, k.flash);
                k.quad.sharedMaterial.color = c;
            }
        }
    }
}
