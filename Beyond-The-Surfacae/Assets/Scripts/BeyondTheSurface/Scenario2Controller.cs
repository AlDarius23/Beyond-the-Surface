using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BeyondTheSurface
{
    /// <summary>
    /// Scenario 2 ("Coada"): a slow queue behind an old woman -> she leaves -> Context Shift into her empty apartment,
    /// where her objects carry her thoughts and the player's own words come back -> reflection + replay.
    /// Script, lines and branches: see S2Script and the "Scenariul 2" doc.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class Scenario2Controller : MonoBehaviour
    {
        [Header("Places (filled by Beyond The Surface > Build Scenario 2)")]
        public Transform storeSpawn;
        public Transform queueSpot;
        public Transform apartmentSpawn;
        public Transform reflectionAnchor;
        public Transform windowTextAnchor;
        public Transform[] elenaExitPath;
        public Transform manStart, manQueue;
        public Transform doorL, doorR;

        [Header("People and things")]
        public S2Npc elena;
        public S2Npc ioana;
        public S2Npc man;
        public Transform coin;
        public Transform elenaBread;
        public Transform basket;
        public XRGrabInteractable[] products;
        public S2Flicker[] storeLights;
        public S2Flicker lamp, candle;
        public S2Interactable[] memories;
        public Transform wallClock;
        public Transform fridges;
        public TMP_FontAsset font;
        [Tooltip("Unlit, ZTest Always: subtitles and choices are never hidden behind people or shelves")]
        public Material hudPanelMaterial;
        public Material hudTextMaterial;
        [Tooltip("Glowing disc on the floor of the Casa 1 lane, shown once the shopping is done")]
        public Transform queueMarker;

        [Header("Audio")]
        public AudioClip rainLoop;
        public AudioClip stringsMusic;
        public float stringsStart = 66f;

        [Header("Tuning")]
        public float secondsPerChar = 0.06f;
        public float gapBetweenLines = 0.9f;
        public float choiceWindow = 9f;
        public int itemsNeeded = 3;
        public bool autoStart = true;
        [Tooltip("Seconds on the watch in the apartment. When they run out the evening ends.")]
        public float apartmentSeconds = 100f;
        [Tooltip("Show the old reflection panel here. Off: go back to the Retrospective room (Scenario 0).")]
        public bool showLocalReflection = false;
        public string retrospectiveScene = "Scenario0";

        // ---------------------------------------------------------------- runtime
        XROrigin rig; Camera cam; VRWalkLocomotion walker; WristWatch watch; GameManager gm;
        Transform leftCtrl, rightCtrl, watchT;
        GameObject fadeQuad; Material fadeMat;
        Vignette vignette; ColorAdjustments colorAdj; Bloom bloom;
        TextMeshPro subtitle; GameObject subtitlePanel;
        TextMeshPro toast; GameObject toastPanel;
        TextMeshPro listText; GameObject listPanel;
        AudioSource rain, music, voice2D, sfx, tick;
        InputAction optA, optB, replay, grabKey;

        enum Phase { Intro, Shopping, Queue, Leaving, Shift, Apartment, Ending, Reflection }
        Phase phase;
        double clockSeconds = 19 * 3600 + 46 * 60; // double: at high editor frame rates a float would stop advancing
        readonly HashSet<string> collected = new HashSet<string>();
        bool speaking;

        // metrics
        int impatience, empathy, tapCount, gestureCount, proximityHits, beltPushes;
        float quietSeconds, watchSeconds, lastImpatientAt = -99f;
        bool coinPicked, paid, watchPenalty;
        string harshLine;
        readonly List<string> playerLines = new List<string>();
        int choice; // 0 none, 1 = option A, 2 = option B, 3 = coin
        bool coinLanded;

        static readonly Color ElenaCol = new Color(1f, 0.86f, 0.62f), IoanaCol = new Color(0.65f, 0.95f, 0.75f),
                              ManCol = new Color(0.8f, 0.82f, 0.9f), PlayerCol = new Color(0.7f, 0.85f, 1f);

        // ---------------------------------------------------------------- setup
        void Awake()
        {
            gm = GetComponent<GameManager>(); if (gm == null) gm = gameObject.AddComponent<GameManager>();
            watch = GetComponent<WristWatch>(); if (watch == null) watch = gameObject.AddComponent<WristWatch>();
        }

        void Start()
        {
            rig = FindFirstObjectByType<XROrigin>();
            cam = rig != null ? rig.Camera : Camera.main;
            if (cam == null) { Debug.LogError("[BTS S2] No camera."); return; }
            leftCtrl = WristWatch.FindByName("Left Controller");
            rightCtrl = WristWatch.FindByName("Right Controller");
            var w = GameObject.Find("Watch"); if (w != null) watchT = w.transform;

            walker = rig != null ? rig.GetComponent<VRWalkLocomotion>() : null;
            if (walker == null && rig != null) walker = rig.gameObject.AddComponent<VRWalkLocomotion>();
            if (walker != null) walker.hospitalMinX = -100000f; // tile/parquet steps everywhere indoors

            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.015f, 0.02f, 0.03f);
            var ud = cam.GetUniversalAdditionalCameraData(); if (ud != null) ud.renderPostProcessing = true;
            var bg = cam.GetComponent("ARCameraBackground") as Behaviour; if (bg != null) bg.enabled = false;

            BuildFade(); BuildVolume(); BuildAudio(); BuildInput();
            StoreAtmosphere();
            if (man != null) man.gameObject.SetActive(false);
            if (coin != null) coin.gameObject.SetActive(false);
            HookProducts(); HookCoin(); HookMemories();
            if (elena != null) { elena.age = 1f; elena.lookTarget = ioana != null ? HeadOf(ioana) : null; }
            if (ioana != null) ioana.lookTarget = elena != null ? HeadOf(elena) : null;

            PlaceRig(storeSpawn != null ? storeSpawn.position : new Vector3(-12f, 0f, -1.3f), storeSpawn != null ? storeSpawn.eulerAngles.y : 180f);
            if (autoStart) StartCoroutine(Flow());
        }

        void OnDestroy()
        {
            S2Basket.ItemAdded -= OnBasketItem;
            S2Grabbable.Released -= OnReleased;
            foreach (var a in new[] { optA, optB, replay, grabKey }) if (a != null) { a.Disable(); a.Dispose(); }
        }

        Transform HeadOf(S2Npc n)
        {
            foreach (Transform t in n.GetComponentsInChildren<Transform>()) if (t.name.EndsWith("_Head")) return t;
            return n.transform;
        }

        void BuildInput()
        {
            optA = new InputAction("S2 OptA", InputActionType.Button);
            optA.AddBinding("<XRController>{RightHand}/primaryButton"); optA.AddBinding("<Keyboard>/1");
            optB = new InputAction("S2 OptB", InputActionType.Button);
            optB.AddBinding("<XRController>{RightHand}/secondaryButton"); optB.AddBinding("<Keyboard>/2");
            replay = new InputAction("S2 Replay", InputActionType.Button);
            replay.AddBinding("<XRController>{RightHand}/primaryButton"); replay.AddBinding("<Keyboard>/r");
            replay.performed += _ => { if (phase == Phase.Reflection) SceneManager.LoadScene(SceneManager.GetActiveScene().name); };
            grabKey = new InputAction("S2 Grab (desktop)", InputActionType.Button);
            grabKey.AddBinding("<Keyboard>/g");
            optA.Enable(); optB.Enable(); grabKey.Enable();
        }

        void PlaceRig(Vector3 floorPos, float yaw)
        {
            if (rig == null) { cam.transform.position = floorPos + Vector3.up * 1.65f; cam.transform.rotation = Quaternion.Euler(0, yaw, 0); return; }
            var cc = rig.GetComponent<CharacterController>();
            bool had = cc != null && cc.enabled; if (had) cc.enabled = false;
            rig.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            rig.MoveCameraToWorldLocation(new Vector3(floorPos.x, floorPos.y + rig.CameraInOriginSpaceHeight, floorPos.z));
            if (had) cc.enabled = true;
        }

        void Lock(bool on) { if (walker != null) walker.movementLocked = on; }

        // ---------------------------------------------------------------- visuals
        void BuildFade()
        {
            fadeMat = TextFactory.NewSpriteMaterial(new Color(0, 0, 0, 0));
            fadeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fadeQuad.name = "FadeQuad"; Destroy(fadeQuad.GetComponent<Collider>());
            fadeQuad.transform.SetParent(cam.transform, false);
            fadeQuad.transform.localPosition = new Vector3(0, 0, cam.nearClipPlane + 0.12f);
            fadeQuad.transform.localScale = new Vector3(3f, 3f, 1f);
            fadeQuad.GetComponent<Renderer>().sharedMaterial = fadeMat;
            fadeMat.renderQueue = 4000;
            SetFade(1f);
        }

        void SetFade(float a) { fadeQuad.SetActive(a > 0.001f); fadeMat.color = new Color(0, 0, 0, a); }

        IEnumerator Fade(float from, float to, float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime) { SetFade(Mathf.Lerp(from, to, t / seconds)); yield return null; }
            SetFade(to);
        }

        void BuildVolume()
        {
            var go = new GameObject("S2_EmotionVolume");
            var v = go.AddComponent<Volume>(); v.isGlobal = true; v.priority = 100f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            vignette = p.Add<Vignette>(true); vignette.color.Override(new Color(0.55f, 0f, 0f)); vignette.intensity.Override(0.12f); vignette.smoothness.Override(0.55f);
            colorAdj = p.Add<ColorAdjustments>(true); colorAdj.saturation.Override(0f); colorAdj.postExposure.Override(0f); colorAdj.contrast.Override(5f);
            bloom = p.Add<Bloom>(true); bloom.intensity.Override(0.45f); bloom.threshold.Override(1.15f); bloom.scatter.Override(0.65f);
            var tone = p.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            v.profile = p;
        }

        void StoreAtmosphere()
        {
            // less flat fill, more light from the tubes: shadows under the shelves, a real sense of the ceiling lights
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.2f, 0.21f, 0.23f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.25f, 0.26f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.37f, 0.38f);     // light bounced off the white floor lights the ceiling
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.name.StartsWith("Light_SM_Fluo"))
                {
                    l.intensity *= 1.45f; l.range = 10f;
                    l.shadows = LightShadows.Soft; l.shadowStrength = 0.8f;
                }
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.045f);
            RenderSettings.fogStartDistance = 16f; RenderSettings.fogEndDistance = 48f;
        }

        void ApartmentAtmosphere()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.062f, 0.08f);
            RenderSettings.fog = false;
        }

        TextMeshPro Txt(string name, string text, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, Color c,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool world = false, float maxFont = 10f)
        {
            var t = TextFactory.Create(name, "", parent, pos, rot, size, c, align, world, maxFont);
            if (font != null) t.font = font;
            t.text = Clean(text);
            return t;
        }

        // TMP's default atlas may miss Romanian letters; the builder makes a dynamic font with them.
        // If it is missing, fall back to plain letters instead of empty boxes.
        string Clean(string s)
        {
            if (font != null) return s;
            return s.Replace('ă', 'a').Replace('â', 'a').Replace('î', 'i').Replace('ș', 's').Replace('ş', 's').Replace('ț', 't').Replace('ţ', 't')
                    .Replace('Ă', 'A').Replace('Â', 'A').Replace('Î', 'I').Replace('Ș', 'S').Replace('Ț', 'T').Replace('„', '"').Replace('”', '"');
        }

        void OnTop(GameObject panel, TextMeshPro t, Color panelColor)
        {
            if (hudPanelMaterial != null && panel != null)
            {
                var m = new Material(hudPanelMaterial); m.color = panelColor; m.renderQueue = 4050;
                panel.GetComponent<Renderer>().sharedMaterial = m;
            }
            if (hudTextMaterial != null && t != null)
            {
                var fm = new Material(hudTextMaterial); fm.renderQueue = 4060;
                t.fontSharedMaterial = fm;
            }
        }

        void Subtitle(string speaker, string text, Color c, float seconds)
        {
            if (subtitlePanel != null) Destroy(subtitlePanel);
            if (subtitle != null) Destroy(subtitle.gameObject);
            string who = speaker == S2Script.Man ? "Bărbatul" : speaker;
            subtitlePanel = TextFactory.Panel("SubtitlePanel", cam.transform, new Vector3(0, -0.36f, 1.61f), Quaternion.identity, new Vector2(1.36f, 0.24f), new Color(0, 0, 0, 0.5f));
            subtitle = Txt("Subtitle", (who.Length > 0 ? "<b>" + who + ":</b> " : "") + text, cam.transform, new Vector3(0, -0.36f, 1.6f), Quaternion.identity,
                new Vector2(1.28f, 0.2f), c, TextAlignmentOptions.Center, false, 4.2f);
            OnTop(subtitlePanel, subtitle, new Color(0, 0, 0, 0.5f));
            StartCoroutine(Expire(subtitlePanel, subtitle, seconds));
        }

        void Toast(string text, float seconds)
        {
            if (toastPanel != null) Destroy(toastPanel);
            if (toast != null) Destroy(toast.gameObject);
            toastPanel = TextFactory.Panel("ToastPanel", cam.transform, new Vector3(0.36f, 0.22f, 1.31f), Quaternion.identity, new Vector2(0.56f, 0.15f), new Color(0.02f, 0.02f, 0.03f, 0.85f));
            toast = Txt("Toast", text, cam.transform, new Vector3(0.36f, 0.22f, 1.3f), Quaternion.identity, new Vector2(0.52f, 0.12f), new Color(0.85f, 0.92f, 1f), TextAlignmentOptions.Left, false, 0.6f);
            OnTop(toastPanel, toast, new Color(0.02f, 0.02f, 0.03f, 0.85f));
            StartCoroutine(Expire(toastPanel, toast, seconds));
        }

        IEnumerator Expire(GameObject p, TextMeshPro t, float s)
        {
            yield return new WaitForSeconds(s);
            if (p != null) Destroy(p); if (t != null) Destroy(t.gameObject);
        }

        // ---------------------------------------------------------------- audio
        AudioSource Src(string n, Transform parent, bool spatial, float vol = 1f)
        {
            var g = new GameObject(n); g.transform.SetParent(parent != null ? parent : transform, false);
            var a = g.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = spatial ? 1f : 0f; a.volume = vol;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1f; a.maxDistance = 14f; a.dopplerLevel = 0f;
            return a;
        }

        void BuildAudio()
        {
            rain = Src("S2_Rain", null, false, 0f); rain.clip = rainLoop; rain.loop = true;
            var lp = rain.gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 1100f;
            if (rain.clip != null) { rain.Play(); StartCoroutine(FadeAudio(rain, 0.22f, 3f)); }
            music = Src("S2_Music", null, false, 0f); music.clip = stringsMusic;
            voice2D = Src("S2_VoiceOver", null, false, 1f);
            var rv = voice2D.gameObject.AddComponent<AudioReverbFilter>(); rv.reverbPreset = AudioReverbPreset.Room;
            sfx = Src("S2_Sfx", null, false, 0.8f);
            if (fridges != null) { var h = Src("S2_FridgeHum", fridges, true, 0.25f); h.clip = S2Audio.Hum(); h.loop = true; h.maxDistance = 12f; h.Play(); }
            if (wallClock != null) { tick = Src("S2_ClockTick", wallClock, true, 0.0f); tick.maxDistance = 6f; }
        }

        IEnumerator FadeAudio(AudioSource a, float to, float s)
        {
            if (a == null) yield break;
            float from = a.volume;
            for (float t = 0; t < s; t += Time.deltaTime) { a.volume = Mathf.Lerp(from, to, t / s); yield return null; }
            a.volume = to;
        }

        void Haptic(float amp, float dur)
        {
            var h = leftCtrl != null ? leftCtrl.GetComponent<HapticImpulsePlayer>() : null;
            if (h != null) h.SendHapticImpulse(amp, dur);
        }

        // ---------------------------------------------------------------- shopping
        void IgnorePlayer(Transform t)
        {
            var cc = rig != null ? rig.GetComponent<CharacterController>() : null;
            if (cc == null || t == null) return;
            foreach (var c in t.GetComponentsInChildren<Collider>(true)) Physics.IgnoreCollision(cc, c, true);
        }

        S2Grabbable[] allGrabbables = new S2Grabbable[0];

        void HookProducts()
        {
            // every product in the shop can be picked up; bread, milk and apples count once they are in the basket
            allGrabbables = FindObjectsByType<S2Grabbable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var g in allGrabbables) IgnorePlayer(g.transform);
            S2Basket.ItemAdded += OnBasketItem;
            S2Grabbable.Released += OnReleased;
        }

        void OnBasketItem(S2Grabbable g) { if (g != null) Collect(g); }

        void Collect(S2Grabbable g)
        {
            string k = g.kind;
            Haptic(0.15f, 0.05f);
            if (string.IsNullOrEmpty(k) || collected.Contains(k)) return;
            collected.Add(k);
            sfx.PlayOneShot(S2Audio.Beep(), 0.12f);
            UpdateList();
        }

        // the shopping list stays in the corner of the view until the three things are in the basket
        void UpdateList()
        {
            if (phase >= Phase.Shift) return;          // the list belongs to the shop only
            string Row(string k) => (collected.Contains(k) ? "<color=#7fd08a>[x]</color> <s>" : "[  ] ") + k + (collected.Contains(k) ? "</s>" : "");
            string txt = "<b>LISTA</b>\n" + Row("pâine") + "\n" + Row("lapte") + "\n" + Row("mere");
            if (collected.Count >= itemsNeeded) txt = "<b>LISTA</b>  <color=#7fd08a>gata</color>\nMergi la <b>Casa 1</b>\n<size=80%>cercul verde de pe jos</size>";
            if (listPanel == null)
            {
                listPanel = TextFactory.Panel("ListPanel", cam.transform, new Vector3(-0.5f, 0.22f, 1.31f), Quaternion.identity, new Vector2(0.46f, 0.3f), new Color(0.02f, 0.02f, 0.03f, 0.85f));
                listText = Txt("ListText", txt, cam.transform, new Vector3(-0.5f, 0.22f, 1.3f), Quaternion.identity, new Vector2(0.4f, 0.26f), new Color(0.92f, 0.95f, 1f), TextAlignmentOptions.TopLeft, false, 0.6f);
                OnTop(listPanel, listText, new Color(0.02f, 0.02f, 0.03f, 0.85f));
            }
            else listText.text = Clean(txt);
            if (collected.Count >= itemsNeeded && queueMarker != null) queueMarker.gameObject.SetActive(true);
            if (collected.Count >= itemsNeeded) ClearToast();
        }

        void ClearToast()
        {
            if (toastPanel != null) Destroy(toastPanel);
            if (toast != null) Destroy(toast.gameObject);
        }

        void HideList()
        {
            ClearToast();
            if (listPanel != null) Destroy(listPanel);
            if (listText != null) Destroy(listText.gameObject);
            if (queueMarker != null) queueMarker.gameObject.SetActive(false);
        }

        readonly Dictionary<Transform, Material> productMats = new Dictionary<Transform, Material>();

        void GlowProducts()
        {
            if (products == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            foreach (var p in products)
            {
                if (p == null) continue;
                var t = p.transform;
                if (!productMats.TryGetValue(t, out var m))
                {
                    var r = t.GetComponentInChildren<Renderer>(); if (r == null) continue;
                    m = r.material; m.EnableKeyword("_EMISSION"); productMats[t] = m;
                }
                var sg = p.GetComponent<S2Grabbable>();
                bool wanted = sg != null && !collected.Contains(sg.kind) && !sg.InBasket;
                m.SetColor("_EmissionColor", wanted ? new Color(1f, 0.85f, 0.5f) * (0.04f + 0.14f * pulse) : Color.black);
            }
            if (queueMarker != null && queueMarker.gameObject.activeSelf)
                queueMarker.localScale = new Vector3(1f + 0.08f * pulse, 1f, 1f + 0.08f * pulse);
        }

        void OnReleased(S2Grabbable g)
        {
            // putting your things on the belt on top of hers counts as pushing
            if (g == null || phase != Phase.Queue || elenaBread == null) return;
            if (Vector3.Distance(g.transform.position, elenaBread.position) < 0.45f) { beltPushes++; Impatient(1, "belt"); }
        }

        void DesktopGrab()
        {
            // keyboard fallback for testing without a headset: G picks up what you look at (product, coin, memory)
            if (!grabKey.WasPressedThisFrame()) return;
            Transform best = null; float bestA = 14f;
            var cands = new List<Transform>();
            foreach (var g in allGrabbables) if (g != null && !g.InBasket && (g.transform.position - cam.transform.position).sqrMagnitude < 7f) cands.Add(g.transform);
            if (coin != null && coin.gameObject.activeInHierarchy) cands.Add(coin);
            foreach (var c in cands)
            {
                Vector3 d = c.position - cam.transform.position;
                if (d.magnitude > 2.6f) continue;
                float a = Vector3.Angle(cam.transform.forward, d);
                if (a < bestA) { bestA = a; best = c; }
            }
            if (phase == Phase.Apartment && memories != null)
                foreach (var m in memories)
                {
                    if (m == null || m.Triggered) continue;
                    Vector3 d = m.Center - cam.transform.position;
                    if (d.magnitude < 2.6f && Vector3.Angle(cam.transform.forward, d) < 14f) { TriggerMemory(m); return; }
                }
            if (best == null) return;
            if (best == coin) { PickCoin(); return; }
            var bg = best.GetComponent<S2Grabbable>();
            if (bg != null && S2Basket.Instance != null) S2Basket.Instance.Add(bg);
        }

        // ---------------------------------------------------------------- impatience
        Vector3 lastL, lastR; float tapCd, gestCd, proxTimer, proxCd;

        void Impatient(int amount, string why)
        {
            impatience += amount; lastImpatientAt = Time.time;
            if (vignette != null) vignette.intensity.value = Mathf.Min(0.38f, 0.12f + impatience * 0.05f);
        }

        void TrackBehaviour()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            // looking at the watch
            if (watchT != null)
            {
                Vector3 to = watchT.position - cam.transform.position;
                if (to.magnitude < 0.8f && Vector3.Angle(cam.transform.forward, to) < 30f) watchSeconds += dt;
                if (!watchPenalty && watchSeconds > 4f) { watchPenalty = true; Impatient(1, "watch"); }
            }
            // hands: drumming on the counter, agitated gestures
            tapCd -= dt; gestCd -= dt;
            foreach (var hand in new[] { leftCtrl, rightCtrl })
            {
                if (hand == null) continue;
                bool isL = hand == leftCtrl;
                Vector3 last = isL ? lastL : lastR;
                Vector3 local = rig != null ? rig.transform.InverseTransformPoint(hand.position) : hand.position;
                if (last != Vector3.zero)
                {
                    float v = (local - last).magnitude / dt;
                    bool nearCounter = elenaBread != null && Mathf.Abs(hand.position.y - 0.9f) < 0.18f &&
                                       new Vector2(hand.position.x - elenaBread.position.x, hand.position.z - elenaBread.position.z).magnitude < 1.8f;
                    if (nearCounter && v > 1.4f && tapCd <= 0f) { tapCd = 0.6f; tapCount++; if (tapCount <= 3) Impatient(1, "tap"); }
                    else if (v > 3f && gestCd <= 0f) { gestCd = 0.8f; gestureCount++; if (gestureCount <= 2) Impatient(1, "gesture"); }
                }
                if (isL) lastL = local; else lastR = local;
            }
            // crowding Elena
            if (elena != null)
            {
                Vector3 d = elena.transform.position - cam.transform.position; d.y = 0f;
                proxCd -= dt;
                if (d.magnitude < 0.6f) proxTimer += dt; else proxTimer = 0f;
                if (proxTimer > 1f && proxCd <= 0f && proximityHits < 2) { proximityHits++; proxCd = 4f; Impatient(1, "close"); }
            }
            if (Time.time - lastImpatientAt > 3f) quietSeconds += dt;
        }

        // ---------------------------------------------------------------- the coin
        void HookCoin()
        {
            if (coin == null) return;
            IgnorePlayer(coin);
            var gi = coin.GetComponent<XRGrabInteractable>();
            if (gi != null) gi.selectEntered.AddListener(_ => PickCoin());
        }

        void PickCoin()
        {
            if (coinPicked || !coinLanded) return;
            coinPicked = true; empathy += 2; Haptic(0.3f, 0.08f);
            if (choice == 0) choice = 3;
            StartCoroutine(GiveCoinBack());
        }

        IEnumerator GiveCoinBack()
        {
            yield return new WaitForSeconds(1.2f);
            if (coin != null) coin.gameObject.SetActive(false);
            sfx.PlayOneShot(S2Audio.Clink(), 0.4f);
        }

        IEnumerator DropCoin()
        {
            if (coin == null || elena == null || queueSpot == null) yield break;
            var rb = coin.GetComponent<Rigidbody>(); if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            coin.gameObject.SetActive(true);
            Vector3 from = elena.HandPosition;
            Vector3 toElena = elena.transform.position - queueSpot.position; toElena.y = 0f;
            Vector3 land = queueSpot.position + toElena.normalized * 0.45f + Vector3.up * 0.002f;
            sfx.PlayOneShot(S2Audio.Clink(), 0.5f);
            float dur = 1.1f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                Vector3 p = Vector3.Lerp(from, land, k);
                p.y = Mathf.Lerp(from.y, land.y, k * k) + Mathf.Abs(Mathf.Sin(k * Mathf.PI * 3f)) * 0.06f * (1f - k);
                coin.position = p;
                coin.rotation = Quaternion.Euler(90f * (1f - k), t * 900f, 0f);
                yield return null;
            }
            coin.position = land; coin.rotation = Quaternion.identity;
            sfx.PlayOneShot(S2Audio.Clink(), 0.35f);
            coinLanded = true;
            StartCoroutine(CoinGlint());
        }

        // a 2 cm coin on a grey floor is easy to miss in the headset: a faint glint until someone picks it up
        IEnumerator CoinGlint()
        {
            var r = coin != null ? coin.GetComponentInChildren<Renderer>() : null;
            if (r == null) yield break;
            var m = r.material; m.EnableKeyword("_EMISSION");
            while (coin != null && coin.gameObject.activeInHierarchy && !coinPicked && phase <= Phase.Leaving)
            {
                float k = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Time.time * 2.2f)), 8f);
                m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.45f) * (0.15f + 1.6f * k));
                yield return null;
            }
            if (m != null) m.SetColor("_EmissionColor", Color.black);
        }

        // ---------------------------------------------------------------- dialogue
        // the clipboard names: the old lady is the player's own neighbour, Radu is their friend
        string Neighbour => gm != null && !string.IsNullOrEmpty(gm.neighbourName) ? GameManager.FirstName(gm.neighbourName) : "Elena";
        string Friend => gm != null && !string.IsNullOrEmpty(gm.friendName) ? GameManager.FirstName(gm.friendName) : "Radu";
        string Names(string t) => Neighbour == "Elena" ? t : t.Replace("Elena", Neighbour);

        S2Npc NpcOf(string speaker) => speaker == S2Script.Elena ? elena : speaker == S2Script.Ioana ? ioana : man;
        Color ColorOf(string speaker) => speaker == S2Script.Elena ? ElenaCol : speaker == S2Script.Ioana ? IoanaCol : ManCol;

        IEnumerator Say(string id, float gapAfter = -1f)
        {
            while (speaking) yield return null;
            if (!S2Script.L.TryGetValue(id, out var line)) yield break;
            speaking = true;
            // a recorded line that says "Elena" would contradict a custom name: show it as a subtitle only
            var clip = Neighbour != "Elena" && line.text.Contains("Elena") ? null : Resources.Load<AudioClip>(line.File);
            float dur = clip != null ? clip.length : Mathf.Clamp(line.text.Length * secondsPerChar, 1.6f, 9f);
            var npc = line.voiceOver ? null : NpcOf(line.speaker);
            if (npc != null) npc.talking = true;
            string spk = line.speaker == S2Script.Elena ? Neighbour : line.speaker, txt = Names(line.text);
            Subtitle(line.voiceOver ? "" : spk, line.voiceOver ? "<i>" + txt + "</i>" : txt, ColorOf(line.speaker), dur + 0.6f);
            if (clip != null)
            {
                if (line.voiceOver) voice2D.PlayOneShot(clip, 1f);
                else
                {
                    var head = HeadOf(npc);
                    var a = head.GetComponentInChildren<AudioSource>();
                    if (a == null) a = Src("Voice", head, true, 1f);
                    a.maxDistance = 16f; a.PlayOneShot(clip, 1f);
                }
            }
            yield return new WaitForSeconds(dur);
            if (npc != null) npc.talking = false;
            speaking = false;
            yield return new WaitForSeconds(gapAfter >= 0f ? gapAfter : gapBetweenLines);
        }

        IEnumerator Choice(string a, string b, string idA, string idB, float window, bool coinCounts)
        {
            choice = 0;
            if (coinCounts && coinPicked) { choice = 3; yield break; }
            // lower right of the view, over the belt; follows the head so it is always readable
            var panel = TextFactory.Panel("ChoicePanel", cam.transform, new Vector3(0.3f, -0.1f, 1.41f), Quaternion.identity, new Vector2(0.84f, 0.3f), new Color(0, 0, 0, 0.62f));
            var txt = Txt("ChoiceText",
                "<size=75%><color=#9fb3c8>Ce faci?</color></size>\n<b>[A / tasta 1]</b> „" + a + "”\n<b>[B / tasta 2]</b> „" + b + "”\n<size=70%><color=#9fb3c8>sau nu apăsa nimic și așteaptă</color></size>",
                cam.transform, new Vector3(0.3f, -0.1f, 1.4f), Quaternion.identity, new Vector2(0.78f, 0.27f), Color.white, TextAlignmentOptions.Left, false, 2.2f);
            OnTop(panel, txt, new Color(0, 0, 0, 0.62f));
            optA.Enable(); optB.Enable();
            float t = 0f;
            while (t < window && choice == 0)
            {
                if (optA.WasPressedThisFrame()) choice = 1;
                else if (optB.WasPressedThisFrame()) choice = 2;
                else if (coinCounts && coinPicked) choice = 3;
                t += Time.deltaTime; yield return null;
            }
            Destroy(panel); Destroy(txt.gameObject);
            string said = choice == 1 ? a : choice == 2 ? b : null;
            if (said != null)
            {
                playerLines.Add(said);
                // the player's own voice (S2_P01_Jucator ... S2_P04_Jucator), dry, as if from inside your head
                var clip = Resources.Load<AudioClip>("Voice/Scenario2/S2_" + (choice == 1 ? idA : idB) + "_Jucator");
                float dur = clip != null ? clip.length : 2.2f;
                Subtitle("Tu", "„" + said + "”", PlayerCol, dur + 0.6f);
                if (clip != null) sfx.PlayOneShot(clip, 1f);
                yield return new WaitForSeconds(dur);
            }
        }

        // ---------------------------------------------------------------- flow
        IEnumerator Flow()
        {
            phase = Phase.Intro; Lock(true);
            yield return TitleCard("CAPITOLUL 2", "Coada", 3.2f);
            yield return Fade(1f, 0f, 1.4f);
            sfx.PlayOneShot(S2Audio.Chime(), 0.35f);
            StartCoroutine(OpenDoors(true)); StartCoroutine(OpenDoorsLater(false, 1.6f));
            Subtitle("", "Ia <b>pâine, lapte și mere</b> (sunt chiar lângă intrare), apoi plătește la <b>Casa 1</b>.\n" +
                     "<size=80%><color=#c8d2dc>Apucă: butonul grip (VR) · Tastatură: privește produsul și apasă G</color></size>", Color.white, 7f);
            UpdateList();
            Lock(false);
            yield return new WaitForSeconds(2.5f);
            Haptic(0.5f, 0.15f); yield return new WaitForSeconds(0.25f); Haptic(0.5f, 0.15f);
            Toast("<b>" + Friend + ":</b> Unde ești? Filmul începe la 8.", 5f);

            phase = Phase.Shopping;
            float shopT = 0f; bool hinted = false;
            while (true)
            {
                shopT += Time.deltaTime;
                GlowProducts();
                bool atQueue = queueSpot != null && Flat(cam.transform.position - queueSpot.position) < 1.8f;
                if (atQueue && (collected.Count >= itemsNeeded || shopT > 60f)) break;
                if (shopT > 40f && collected.Count < itemsNeeded && !hinted)
                { hinted = true; Toast("Produsele care strălucesc: pâinea și laptele pe frigiderul mic, merele pe taraba de lângă intrare.", 6f); }
                yield return null;
            }
            HideList(); GlowProductsOff();
            yield return QueueScene();
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        void GlowProductsOff() { foreach (var m in productMats.Values) if (m != null) m.SetColor("_EmissionColor", Color.black); }

        IEnumerator TitleCard(string top, string title, float seconds)
        {
            SetFade(1f);
            var t = Txt("ChapterTitle", "<size=45%><color=#9fb3c8>" + top + "</color></size>\n" + title, cam.transform, new Vector3(0, 0.02f, 1.5f), Quaternion.identity,
                new Vector2(1.1f, 0.4f), new Color(0.95f, 0.93f, 0.88f, 0f), TextAlignmentOptions.Center, false, 9f);
            OnTop(null, t, Color.clear);
            for (float k = 0; k < 1f; k += Time.deltaTime) { t.color = new Color(0.95f, 0.93f, 0.88f, k); yield return null; }
            yield return new WaitForSeconds(Mathf.Max(0.5f, seconds - 2f));
            for (float k = 1; k > 0f; k -= Time.deltaTime) { t.color = new Color(0.95f, 0.93f, 0.88f, k); yield return null; }
            Destroy(t.gameObject);
        }

        IEnumerator QueueScene()
        {
            phase = Phase.Queue;
            // the man joins the queue behind you
            if (man != null && manStart != null && manQueue != null)
            {
                man.transform.position = manStart.position; man.gameObject.SetActive(true);
                man.lookTarget = elena != null ? HeadOf(elena) : null;
                // round the end of the shelf, then step into the lane behind you
                var corner = new Vector3(manStart.position.x, 0f, manQueue.position.z + 0.15f);
                StartCoroutine(man.WalkTo(new[] { corner, manQueue.position }, 1.1f));
            }
            yield return new WaitForSeconds(1.5f);
            yield return Say("E01");
            yield return Say("E02");
            yield return Say("E03");
            yield return Say("E04");
            yield return Say("E05", 2.2f);
            yield return Say("M01", 1.5f);

            // ---- moment A
            yield return Choice(S2Script.A1, S2Script.A2, "P01", "P02", choiceWindow, false);
            if (choice == 1) { Impatient(1, "A1"); yield return ElenaGlance(); }
            else if (choice == 2) { Impatient(2, "A2"); harshLine = S2Script.A2; yield return ElenaGlance(); }

            yield return Say("E06");
            yield return Say("E07");
            if (elena != null) elena.lookTarget = null;        // she looks down, at the empty place beside her
            yield return Say("E08", 1.8f);
            if (elena != null) elena.lookTarget = ioana != null ? HeadOf(ioana) : null;
            for (int i = 0; i < 3; i++) { if (ioana != null) PlayAt(S2Audio.Beep(), ioana.transform.position + Vector3.up, 0.5f); yield return new WaitForSeconds(0.55f); }
            yield return Say("I01");
            if (elena != null) elena.counting = true;
            yield return Say("E09", 1.4f);
            StartCoroutine(DropCoin());
            yield return Say("E10", 1.6f);
            if (elena != null) elena.counting = false;
            if (man != null) man.lookTarget = elena != null ? HeadOf(elena) : null;
            yield return Say("M02", 0.4f);

            // ---- moment B
            yield return Choice(S2Script.B1, S2Script.B2, "P03", "P04", choiceWindow + 2f, true);
            if (choice == 1) { Impatient(2, "B1"); harshLine = S2Script.B1; yield return ElenaGlance(); }
            else if (choice == 2) { paid = true; empathy += 2; yield return Say("E10c"); }
            else if (choice == 3) { yield return Say("E10b"); }
            if (coin != null && coin.gameObject.activeSelf && !coinPicked) { /* it stays on the floor */ }

            // ---- she leaves
            phase = Phase.Leaving;
            yield return new WaitForSeconds(1.2f);
            string branch = Branch();
            if (elena != null) elena.lookTarget = branch == "c" ? cam.transform : null;
            yield return Say("E11" + branch, 0.6f);
            if (elena != null) StartCoroutine(ElenaExit());
            if (branch == "a") { if (ioana != null) ioana.lookTarget = cam.transform; yield return new WaitForSeconds(1.5f); yield return Say("I02a"); }
            else if (branch == "c") { if (ioana != null) ioana.lookTarget = cam.transform; yield return new WaitForSeconds(1.2f); yield return Say("I02c"); }
            while (elenaWalking) yield return null;
            yield return Say("E12", 0.4f);
            yield return ContextShift();
        }

        /// <summary>a = impatient (3+ points, or any harsh line said out loud), c = kind (coin / paid), b = neutral.</summary>
        string Branch() => impatience >= 3 || !string.IsNullOrEmpty(harshLine) ? "a" : empathy >= 2 ? "c" : "b";

        IEnumerator ElenaGlance()
        {
            if (elena == null) yield break;
            var keep = elena.lookTarget;
            Quaternion facing = elena.transform.rotation;
            elena.lookTarget = cam.transform;
            yield return elena.TurnTo(cam.transform.position, 0.8f);   // she turns round, slowly
            yield return new WaitForSeconds(1.5f);
            elena.lookTarget = keep;
            Quaternion from = elena.transform.rotation;
            for (float t = 0; t < 0.9f; t += Time.deltaTime) { elena.transform.rotation = Quaternion.Slerp(from, facing, t / 0.9f); yield return null; }
            elena.transform.rotation = facing;
            yield return new WaitForSeconds(0.4f);
        }

        bool elenaWalking;
        IEnumerator ElenaExit()
        {
            elenaWalking = true;
            if (elena.lookTarget == cam.transform) yield return new WaitForSeconds(1.5f);
            elena.lookTarget = null;
            var pts = new List<Vector3>();
            if (elenaExitPath != null) foreach (var p in elenaExitPath) if (p != null) pts.Add(p.position);
            if (pts.Count == 0) { elenaWalking = false; yield break; }
            var last = pts[pts.Count - 1]; pts.RemoveAt(pts.Count - 1);
            yield return elena.WalkTo(pts.ToArray(), 0.7f);
            sfx.PlayOneShot(S2Audio.Chime(), 0.35f);
            yield return OpenDoors(true);
            yield return elena.WalkTo(new[] { last }, 0.7f);
            elenaWalking = false;
            yield return OpenDoors(false);
            elena.gameObject.SetActive(false);
        }

        Vector3 doorLClosed, doorRClosed; bool doorsInit;
        IEnumerator OpenDoors(bool open)
        {
            if (doorL == null || doorR == null) yield break;
            if (!doorsInit) { doorsInit = true; doorLClosed = doorL.localPosition; doorRClosed = doorR.localPosition; }
            Vector3 lTo = open ? doorLClosed + doorL.parent.InverseTransformVector(Vector3.right * 0.9f) : doorLClosed;
            Vector3 rTo = open ? doorRClosed + doorR.parent.InverseTransformVector(Vector3.left * 0.9f) : doorRClosed;
            Vector3 l0 = doorL.localPosition, r0 = doorR.localPosition;
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 1.1f);
                doorL.localPosition = Vector3.Lerp(l0, lTo, k); doorR.localPosition = Vector3.Lerp(r0, rTo, k);
                yield return null;
            }
            doorL.localPosition = lTo; doorR.localPosition = rTo;
        }

        IEnumerator OpenDoorsLater(bool open, float delay) { yield return new WaitForSeconds(delay); yield return OpenDoors(open); }

        void PlayAt(AudioClip c, Vector3 p, float vol)
        {
            var g = new GameObject("OneShot"); g.transform.position = p;
            var a = g.AddComponent<AudioSource>(); a.spatialBlend = 1f; a.clip = c; a.volume = vol; a.maxDistance = 14f; a.rolloffMode = AudioRolloffMode.Linear; a.Play();
            Destroy(g, c.length + 0.2f);
        }

        // ---------------------------------------------------------------- the context shift
        IEnumerator ContextShift()
        {
            phase = Phase.Shift; Lock(true);
            HideList(); GlowProductsOff(); ClearToast();      // nothing from the shop follows you into her flat
            SaveMetrics();
            StartCoroutine(FadeAudio(rain, 0.12f, 3f));
            // scanner beeps that slow down and turn into a wall clock
            StartCoroutine(BeepsToTicks());
            // lights go out one by one, from the door towards you
            var lights = new List<S2Flicker>(storeLights ?? new S2Flicker[0]);
            Vector3 door = doorL != null ? doorL.position : cam.transform.position;
            lights.Sort((x, y) => Flat(x.transform.position - door).CompareTo(Flat(y.transform.position - door)));
            StartCoroutine(Desaturate(-70f, 4.5f));
            StartCoroutine(Dust());
            float step = 3f / Mathf.Max(1, lights.Count);
            yield return new WaitForSeconds(1.5f);
            foreach (var l in lights) { l.powered = false; yield return new WaitForSeconds(step); }
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, Color.black, 0.6f);
            yield return new WaitForSeconds(1.0f);
            yield return Fade(0f, 1f, 1.6f);

            // ---- Elena's living room
            if (ioana != null) ioana.gameObject.SetActive(false);
            if (man != null) man.gameObject.SetActive(false);
            ApartmentAtmosphere();
            PlaceRig(apartmentSpawn != null ? apartmentSpawn.position : new Vector3(-40.85f, 0f, -0.5f), apartmentSpawn != null ? apartmentSpawn.eulerAngles.y : 180f);
            if (basket != null) basket.gameObject.SetActive(false);
            if (lamp != null) { lamp.dim = 0f; }
            vignette.color.value = Color.black; vignette.intensity.value = 0.34f;
            var lp = rain.GetComponent<AudioLowPassFilter>(); if (lp != null) lp.cutoffFrequency = 2600f;
            StartCoroutine(FadeAudio(rain, 0.3f, 3f));
            sfx.PlayOneShot(S2Audio.Keys(), 0.5f);
            yield return new WaitForSeconds(1.0f);
            StartCoroutine(Dim(lamp, 1f, 2.5f));
            yield return Fade(1f, 0f, 2.2f);
            Lock(false);
            yield return Apartment();
        }

        IEnumerator BeepsToTicks()
        {
            float interval = 0.45f;
            for (int i = 0; i < 9; i++)
            {
                sfx.PlayOneShot(i < 5 ? S2Audio.Beep() : ProceduralAudio.Tick(), i < 5 ? 0.35f : 0.6f);
                yield return new WaitForSeconds(interval); interval = Mathf.Min(1f, interval * 1.18f);
            }
        }

        IEnumerator Desaturate(float to, float s)
        {
            float from = colorAdj.saturation.value;
            for (float t = 0; t < s; t += Time.deltaTime) { colorAdj.saturation.value = Mathf.Lerp(from, to, t / s); yield return null; }
            colorAdj.saturation.value = to;
        }

        IEnumerator Dim(S2Flicker f, float to, float s)
        {
            if (f == null) yield break;
            float from = f.dim;
            for (float t = 0; t < s; t += Time.deltaTime) { f.dim = Mathf.Lerp(from, to, t / s); yield return null; }
            f.dim = to;
        }

        IEnumerator Dust()
        {
            var g = new GameObject("S2_ShiftDust");
            g.transform.position = cam.transform.position;
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.duration = 5f; main.loop = false; main.startLifetime = 4f; main.startSpeed = 0.15f;
            main.startSize = 0.025f; main.startColor = new Color(0.85f, 0.85f, 0.8f, 0.55f); main.gravityModifier = -0.01f; main.maxParticles = 1500;
            var em = ps.emission; em.rateOverTime = 300f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 3.5f;
            var r = g.GetComponent<ParticleSystemRenderer>(); r.material = TextFactory.NewSpriteMaterial(Color.white);
            ps.Play();
            yield return new WaitForSeconds(9f);
            Destroy(g);
        }

        // ---------------------------------------------------------------- apartment
        void HookMemories()
        {
            if (memories == null) return;
            foreach (var m in memories)
            {
                if (m == null) continue;
                IgnorePlayer(m.transform);
                var gi = m.GetComponent<XRGrabInteractable>();
                var mem = m;
                if (gi != null) gi.selectEntered.AddListener(_ => TriggerMemory(mem));
            }
        }

        readonly Queue<string> pending = new Queue<string>();
        int explored;

        void TriggerMemory(S2Interactable m)
        {
            if (phase != Phase.Apartment || m.Triggered) return;
            m.Triggered = true; explored++;
            pending.Enqueue(m.lineId);
        }

        IEnumerator Apartment()
        {
            phase = Phase.Apartment;
            yield return new WaitForSeconds(1.0f);
            yield return Say("V01", 2.5f);
            float t = 0f, tickT = 0f;
            bool expired = false;
            System.Action onExpire = () => expired = true;
            if (watch != null) { watch.Expired += onExpire; watch.StartCountdown(apartmentSeconds); }
            int total = memories != null ? memories.Length : 6;
            while (true)
            {
                t += Time.deltaTime;
                tickT += Time.deltaTime;
                if (tick != null && tickT >= 1f) { tickT = 0f; tick.volume = 0.55f; tick.PlayOneShot(ProceduralAudio.Tick(), 0.9f); }
                GazeAtMemories();
                if (!speaking && pending.Count > 0) StartCoroutine(Say(pending.Dequeue(), 0.8f));
                // the evening ends when the watch runs out (or everything in the room has been seen)
                if (!speaking && pending.Count == 0 && (expired || explored >= total || t > apartmentSeconds + 30f)) break;
                yield return null;
            }
            if (watch != null) watch.Expired -= onExpire;
            yield return new WaitForSeconds(2f);
            yield return Ending();
        }

        void GazeAtMemories()
        {
            if (memories == null) return;
            foreach (var m in memories)
            {
                if (m == null) continue;
                Vector3 d = m.Center - cam.transform.position;
                float dist = d.magnitude;
                float allowed = Mathf.Max(7f, Mathf.Atan2(m.radius, dist) * Mathf.Rad2Deg + 5f);
                bool looking = dist < 2.6f && Vector3.Angle(cam.transform.forward, d) < allowed;
                if (looking) m.SecondsSpent += Time.deltaTime;
                if (m.Triggered) { m.SetGlow(0f); continue; }
                m.GazeTime = looking ? m.GazeTime + Time.deltaTime : Mathf.Max(0f, m.GazeTime - Time.deltaTime);
                m.SetGlow(looking ? 1f : 0.25f);
                if (m.GazeTime > 1.1f) TriggerMemory(m);
            }
        }

        IEnumerator Ending()
        {
            phase = Phase.Ending;
            if (memories != null) foreach (var m in memories) if (m != null) m.SetGlow(0f);
            yield return Dim(lamp, 0.15f, 3f);
            if (!string.IsNullOrEmpty(harshLine) && windowTextAnchor != null) StartCoroutine(WindowWriting(harshLine));
            yield return new WaitForSeconds(1.5f);
            string branch = Branch();
            yield return Say("V08" + branch, 2.2f);
            yield return Say("V09", 1.0f);
            if (music.clip != null) { music.time = Mathf.Min(stringsStart, music.clip.length - 1f); music.Play(); StartCoroutine(FadeAudio(music, 0.32f, 4f)); }
            if (candle != null) candle.powered = false;
            yield return Dim(lamp, 0f, 2.5f);
            yield return new WaitForSeconds(1.5f);
            yield return Fade(0f, 1f, 2f);
            var card = Txt("FinalCard", Names(S2Script.FinalCard), cam.transform, new Vector3(0, 0, 1.5f), Quaternion.identity, new Vector2(1.1f, 0.3f), new Color(0.95f, 0.92f, 0.85f), TextAlignmentOptions.Center, false, 4f);
            card.fontStyle = FontStyles.Italic;
            OnTop(null, card, Color.clear);
            yield return new WaitForSeconds(7f);
            Destroy(card.gameObject);
            if (!showLocalReflection && !string.IsNullOrEmpty(retrospectiveScene) && Application.CanStreamedLevelBeLoaded(retrospectiveScene))
            {
                StoreRun();
                yield return new WaitForSeconds(0.8f);
                SceneManager.LoadScene(retrospectiveScene);
                yield break;
            }
            yield return Reflection();
        }

        IEnumerator WindowWriting(string text)
        {
            var t = Txt("WindowWriting", "„" + text + "”", null, windowTextAnchor.position, windowTextAnchor.rotation, new Vector2(1.15f, 0.5f),
                new Color(0.85f, 0.9f, 0.95f, 0f), TextAlignmentOptions.Center, true, 3f);
            t.fontStyle = FontStyles.Italic;
            for (float k = 0; k < 4f; k += Time.deltaTime) { t.color = new Color(0.85f, 0.9f, 0.95f, Mathf.Lerp(0f, 0.55f, k / 4f)); yield return null; }
        }

        // ---------------------------------------------------------------- reflection
        string RunSummary()
        {
            string lines = playerLines.Count == 0 ? "niciuna, ai așteptat" : "„" + string.Join("”, „", playerLines) + "”";
            string coinTxt = coinPicked ? "ai ridicat-o și i-ai dat-o" : paid ? "ai plătit tu restul" : "a rămas pe jos";
            return "Ai așteptat în liniște: <b>" + Mathf.RoundToInt(quietSeconds) + " s</b>\n" +
                   "Replici: " + lines + "\n" +
                   "Gesturi de nerăbdare: <b>" + (tapCount + gestureCount + proximityHits + beltPushes) + "</b>   ·   Priviri la ceas: <b>" + Mathf.RoundToInt(watchSeconds) + " s</b>\n" +
                   "Moneda: " + coinTxt + "\n" +
                   "Obiecte explorate: <b>" + explored + " din " + (memories != null ? memories.Length : 6) + "</b>";
        }

        void SaveMetrics()
        {
            gm.s2QuietSeconds = quietSeconds; gm.s2Impatience = impatience; gm.s2Empathy = empathy;
            gm.s2CoinPicked = coinPicked; gm.s2Paid = paid; gm.s2WatchSeconds = watchSeconds;
            gm.s2Gestures = tapCount + gestureCount + proximityHits + beltPushes; gm.s2Lines = string.Join(" | ", playerLines);
        }

        // what the Retrospective room will tell the player about this chapter
        void StoreRun()
        {
            SaveMetrics(); gm.s2Explored = explored;
            BtsRun.s2Played = true;
            BtsRun.s2QuietSeconds = quietSeconds; BtsRun.s2Impatience = impatience; BtsRun.s2Empathy = empathy;
            BtsRun.s2Gestures = gm.s2Gestures; BtsRun.s2Explored = explored; BtsRun.s2WatchSeconds = watchSeconds;
            BtsRun.s2CoinPicked = coinPicked; BtsRun.s2Paid = paid; BtsRun.s2Lines = gm.s2Lines;
            BtsRun.s2HarshLine = harshLine ?? "";
            BtsRun.debriefPending = true;
        }

        IEnumerator Reflection()
        {
            phase = Phase.Reflection;
            SaveMetrics(); gm.s2Explored = explored;
            var ww = GameObject.Find("WindowWriting"); if (ww != null) Destroy(ww);
            RenderSettings.ambientLight = new Color(0.09f, 0.075f, 0.06f);
            if (lamp != null) lamp.powered = true;
            StartCoroutine(Dim(lamp, 0.8f, 3f));
            StartCoroutine(Desaturate(-15f, 4f));
            vignette.intensity.value = 0.2f;
            yield return Fade(1f, 0f, 2.5f);

            string prev = PlayerPrefs.GetString("bts_s2_prev", "");
            string now = RunSummary();
            PlayerPrefs.SetString("bts_s2_prev", now); PlayerPrefs.Save();

            // 1.7 m in front of wherever the player is looking, drawn on top so walls never cut it
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            Vector3 pos = cam.transform.position + fwd * 1.7f + Vector3.down * 0.08f;
            Quaternion rot = Quaternion.LookRotation(fwd);
            var panel = TextFactory.Panel("ReflectionPanel", null, pos + rot * new Vector3(0, 0, 0.01f), rot, new Vector2(1.6f, 1.1f), new Color(0.03f, 0.025f, 0.02f, 0.82f), true);
            OnTop(panel, null, new Color(0.03f, 0.025f, 0.02f, 0.85f));
            Color ink = new Color(0.95f, 0.93f, 0.88f);
            System.Action<string, string, float, float, float, Color, TextAlignmentOptions> Cell = (name, text, x, y, w, col, align) =>
            {
                // one shared size cap so both columns read at the same size
                var t = Txt(name, text, null, pos + rot * new Vector3(x, y, 0f), rot, new Vector2(w, 0.09f), col, align, true, name.StartsWith("Refl_H") ? 0.5f : 0.44f);
                OnTop(null, t, Color.clear);
            };
            // two aligned columns: what you saw vs what was beneath
            Cell("Refl_H1", "<b>LA SUPRAFAȚĂ</b>", -0.37f, 0.46f, 0.7f, new Color(0.79f, 0.71f, 0.54f), TextAlignmentOptions.Left);
            Cell("Refl_H2", "<b>DINCOLO DE SUPRAFAȚĂ</b>", 0.37f, 0.46f, 0.7f, new Color(0.94f, 0.85f, 0.66f), TextAlignmentOptions.Left);
            string[,] rows =
            {
                { "O bătrână care ține coada", "O văduvă care vorbește zilnic doar cu casierița" },
                { "Povești despre vreme și prăjituri", "Singurele trei minute de conversație din ziua ei" },
                { "Un leu căzut pe jos", "Ochi care nu mai văd monedele" },
            };
            for (int i = 0; i < 3; i++)
            {
                float y = 0.36f - i * 0.1f;
                Cell("Refl_L" + i, rows[i, 0], -0.37f, y, 0.7f, ink, TextAlignmentOptions.Left);
                Cell("Refl_R" + i, rows[i, 1], 0.37f, y, 0.7f, ink, TextAlignmentOptions.Left);
            }
            string metrics = "<size=100%>" + now + "</size>" +
                (prev.Length > 0 ? "\n\n<size=80%><color=#9fb3c8><b>Data trecută:</b>\n" + prev + "</color></size>" : "") +
                "\n\n<size=80%><color=#c8c8c8>Apasă A (sau R) pentru a relua scena și a acționa altfel.</color></size>";
            var body = Txt("ReflectionText", metrics, null, pos + rot * new Vector3(0f, -0.2f, 0f), rot, new Vector2(1.48f, 0.62f), ink, TextAlignmentOptions.TopLeft, true, 0.42f);
            OnTop(null, body, Color.clear);
            optA.Disable(); replay.Enable();
        }

        // ---------------------------------------------------------------- per frame
        void Update()
        {
            if (cam == null) return;
            DesktopGrab();
            clockSeconds += Time.deltaTime;
            if (watch != null && phase < Phase.Shift)
            {
                int s = (int)clockSeconds;
                watch.ShowText(string.Format("{0:00}:{1:00}", (s / 3600) % 24, (s / 60) % 60));
            }
            if (phase == Phase.Queue) TrackBehaviour();
        }
    }

    /// <summary>Small placeholder sounds generated in code (scanner beep, fridge hum, door chime, coin, keys).</summary>
    public static class S2Audio
    {
        const int Rate = 22050;
        static AudioClip _beep, _hum, _chime, _clink, _keys;

        static AudioClip Make(string n, float seconds, System.Func<float, float> f)
        {
            int count = Mathf.CeilToInt(seconds * Rate); var d = new float[count];
            for (int i = 0; i < count; i++) d[i] = f((float)i / Rate);
            var c = AudioClip.Create(n, count, 1, Rate, false); c.SetData(d, 0); return c;
        }

        public static AudioClip Beep() => _beep ?? (_beep = Make("scanner", 0.16f, t =>
            0.35f * Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((0.16f - t) / 0.01f) * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1850f * t))));

        public static AudioClip Hum()
        {
            if (_hum != null) return _hum;
            var rng = new System.Random(3); float lp = 0f;
            _hum = Make("fridge_hum", 4f, t =>
            {
                lp += ((float)(rng.NextDouble() * 2 - 1) - lp) * 0.02f;
                return 0.12f * Mathf.Sin(2f * Mathf.PI * 50f * t) + 0.05f * Mathf.Sin(2f * Mathf.PI * 100f * t) + 0.4f * lp;
            });
            return _hum;
        }

        public static AudioClip Chime() => _chime ?? (_chime = Make("door_chime", 1.6f, t =>
            0.25f * Mathf.Exp(-t * 2.5f) * Mathf.Sin(2f * Mathf.PI * 659f * t) * (t < 0.55f ? 1f : 0f) +
            0.25f * Mathf.Exp(-(t - 0.55f) * 2.5f) * Mathf.Sin(2f * Mathf.PI * 523f * t) * (t >= 0.55f ? 1f : 0f)));

        public static AudioClip Clink() => _clink ?? (_clink = Make("coin", 0.35f, t =>
            0.3f * Mathf.Exp(-t * 18f) * (Mathf.Sin(2f * Mathf.PI * 3900f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 6100f * t))));

        public static AudioClip Keys()
        {
            if (_keys != null) return _keys;
            var rng = new System.Random(11);
            _keys = Make("keys", 1.2f, t =>
            {
                float burst = 0f;
                foreach (var s in new[] { 0.05f, 0.18f, 0.27f, 0.5f, 0.62f, 0.95f })
                    if (t >= s) burst += Mathf.Exp(-(t - s) * 40f) * Mathf.Sin(2f * Mathf.PI * (4200f + s * 1500f) * t);
                return 0.12f * burst + 0.02f * (float)(rng.NextDouble() * 2 - 1) * Mathf.Exp(-t * 3f);
            });
            return _keys;
        }
    }
}
