using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BeyondTheSurface
{
    /// <summary>
    /// The Retrospective room ("Camera Oglinzii") - where the game starts and where it comes back to.
    /// First visit: an unnamed round room. Pick up the clipboard, write your name, your father, your mother,
    /// an old neighbour and a friend, sign - the lights go out and you wake up in Scenario 1.
    /// Coming back after the last scenario: the room says its name, the two mirrors show what you did and what it
    /// meant, then ask "If you could do it all again, would you do it differently?". Yes = round again, No = a new start.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class Scenario0Controller : MonoBehaviour
    {
        [Header("Room (filled by Beyond The Surface > Build Scenario 0)")]
        public Transform spawn;
        public Transform clipboard;
        public TextMeshPro paperText;
        public Renderer mirrorL, mirrorR;
        public S2Flicker[] strips;
        public Light tableSpot;
        public TMP_FontAsset font;
        public Material hudPanelMaterial, hudTextMaterial;
        public AudioClip music;
        public float musicStart = 66f;

        [Header("Flow")]
        public string firstScenario = "SampleScene";
        public float pageMinSeconds = 6f;
        public float pageMaxSeconds = 24f;

        XROrigin rig; Camera cam; VRWalkLocomotion walker; GameManager gm;
        GameObject fadeQuad; Material fadeMat; Vignette vignette; Bloom bloom;
        AudioSource musicSrc, sfx, drone;
        S0Keyboard keyboard;
        InputAction pickKey, nextAction, yesAction, noAction;
        TextMeshPro mirrorTextL, mirrorTextR, hintText;
        Material mirrorMatL, mirrorMatR;
        bool formOpen, signing, holdingOnCamera;
        Quaternion restRotation = Quaternion.identity;
        int field;
        readonly string[] values = { "", "", "", "", "" };
        static readonly string[] Labels =
        {
            "Cum te numești?",
            "Cum se numește tatăl tău?",
            "Cum se numește mama ta?",
            "O vecină în vârstă din blocul tău:",
            "Un prieten apropiat:",
        };

        // ---------------------------------------------------------------- setup
        void Awake()
        {
            gm = GetComponent<GameManager>(); if (gm == null) gm = gameObject.AddComponent<GameManager>();
        }

        void Start()
        {
            rig = FindFirstObjectByType<XROrigin>();
            cam = rig != null ? rig.Camera : Camera.main;
            walker = rig != null ? rig.GetComponent<VRWalkLocomotion>() : null;
            if (walker == null && rig != null) walker = rig.gameObject.AddComponent<VRWalkLocomotion>();
            if (walker != null) walker.hospitalMinX = -100000f;
            var w = GameObject.Find("Watch"); if (w != null) w.SetActive(false);     // no time in this room

            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var ud = cam.GetUniversalAdditionalCameraData(); if (ud != null) ud.renderPostProcessing = true;
            var bg = cam.GetComponent("ARCameraBackground") as Behaviour; if (bg != null) bg.enabled = false;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.035f, 0.035f, 0.045f); RenderSettings.fog = false;

            BuildFade(); BuildVolume(); BuildAudio(); BuildInput(); BuildMirrorTexts();
            if (strips != null) foreach (var s in strips) if (s != null) { s.powered = false; }
            PlaceRig(spawn != null ? spawn.position : new Vector3(0f, 0f, 2.4f), spawn != null ? spawn.eulerAngles.y : 180f);

            if (clipboard != null) restRotation = clipboard.rotation;
            var gi = clipboard != null ? clipboard.GetComponent<XRGrabInteractable>() : null;
            if (gi != null) gi.selectEntered.AddListener(_ => { if (!formOpen && !BtsRun.debriefPending && !signing) OpenForm(false); });
            if (Keyboard.current != null) Keyboard.current.onTextInput += OnTextInput;

            if (BtsRun.debriefPending) StartCoroutine(Debrief());
            else StartCoroutine(Intro());
        }

        void OnDestroy()
        {
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnTextInput;
            foreach (var a in new[] { pickKey, nextAction, yesAction, noAction }) a?.Dispose();
        }

        void BuildInput()
        {
            pickKey = new InputAction("S0 Pick", InputActionType.Button); pickKey.AddBinding("<Keyboard>/g"); pickKey.AddBinding("<Keyboard>/e"); pickKey.Enable();
            nextAction = new InputAction("S0 Next", InputActionType.Button);
            nextAction.AddBinding("<XRController>{RightHand}/primaryButton"); nextAction.AddBinding("<XRController>{RightHand}/{TriggerButton}");
            nextAction.AddBinding("<XRController>{LeftHand}/{TriggerButton}"); nextAction.AddBinding("<Keyboard>/space"); nextAction.AddBinding("<Mouse>/leftButton");
            yesAction = new InputAction("S0 Yes", InputActionType.Button); yesAction.AddBinding("<XRController>{RightHand}/primaryButton"); yesAction.AddBinding("<Keyboard>/1");
            noAction = new InputAction("S0 No", InputActionType.Button); noAction.AddBinding("<XRController>{RightHand}/secondaryButton"); noAction.AddBinding("<Keyboard>/2");
        }

        void PlaceRig(Vector3 floorPos, float yaw)
        {
            if (rig == null) return;
            var cc = rig.GetComponent<CharacterController>(); bool had = cc != null && cc.enabled; if (had) cc.enabled = false;
            rig.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            rig.MoveCameraToWorldLocation(new Vector3(floorPos.x, floorPos.y + rig.CameraInOriginSpaceHeight, floorPos.z));
            if (had) cc.enabled = true;
        }

        void BuildFade()
        {
            fadeMat = TextFactory.NewSpriteMaterial(Color.black); fadeMat.renderQueue = 4000;
            fadeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad); fadeQuad.name = "FadeQuad"; Destroy(fadeQuad.GetComponent<Collider>());
            fadeQuad.transform.SetParent(cam.transform, false);
            fadeQuad.transform.localPosition = new Vector3(0, 0, cam.nearClipPlane + 0.12f); fadeQuad.transform.localScale = new Vector3(3f, 3f, 1f);
            fadeQuad.GetComponent<Renderer>().sharedMaterial = fadeMat;
            SetFade(1f, Color.black);
        }

        void SetFade(float a, Color c) { fadeQuad.SetActive(a > 0.001f); fadeMat.color = new Color(c.r, c.g, c.b, a); }

        IEnumerator Fade(float from, float to, float s, Color c)
        {
            for (float t = 0; t < s; t += Time.deltaTime) { SetFade(Mathf.Lerp(from, to, t / s), c); yield return null; }
            SetFade(to, c);
        }

        void BuildVolume()
        {
            var go = new GameObject("S0_Volume"); var v = go.AddComponent<Volume>(); v.isGlobal = true; v.priority = 100f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            vignette = p.Add<Vignette>(true); vignette.color.Override(Color.black); vignette.intensity.Override(0.32f); vignette.smoothness.Override(0.6f);
            bloom = p.Add<Bloom>(true); bloom.intensity.Override(0.7f); bloom.threshold.Override(0.95f); bloom.scatter.Override(0.7f);
            var tone = p.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var ca = p.Add<ColorAdjustments>(true); ca.saturation.Override(-10f); ca.contrast.Override(8f);
            v.profile = p;
        }

        void BuildAudio()
        {
            musicSrc = gameObject.AddComponent<AudioSource>(); musicSrc.clip = music; musicSrc.loop = true; musicSrc.volume = 0f; musicSrc.playOnAwake = false;
            sfx = gameObject.AddComponent<AudioSource>(); sfx.playOnAwake = false;
            drone = gameObject.AddComponent<AudioSource>(); drone.clip = S0Audio.Drone(); drone.loop = true; drone.volume = 0f; drone.Play();
        }

        IEnumerator FadeAudio(AudioSource a, float to, float s)
        {
            float from = a.volume;
            for (float t = 0; t < s; t += Time.deltaTime) { a.volume = Mathf.Lerp(from, to, t / s); yield return null; }
            a.volume = to;
        }

        TextMeshPro Txt(string name, string text, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, Color c, TextAlignmentOptions al, bool world, float maxFont)
        {
            var t = TextFactory.Create(name, "", parent, pos, rot, size, c, al, world, maxFont);
            if (font != null) t.font = font;
            t.text = text;
            return t;
        }

        void OnTop(TextMeshPro t)
        {
            if (hudTextMaterial == null || t == null) return;
            var m = new Material(hudTextMaterial); m.renderQueue = 4060; t.fontSharedMaterial = m;
        }

        void BuildMirrorTexts()
        {
            Quaternion rot = Quaternion.Euler(0f, 180f, 0f);     // readable from the room side (+Z)
            System.Func<Renderer, string, TextMeshPro> make = (r, n) =>
            {
                if (r == null) return null;
                var b = r.bounds;
                var t = Txt(n, "", null, new Vector3(b.center.x, b.center.y, b.max.z + 0.006f), rot, new Vector2(b.size.x * 0.86f, b.size.y * 0.86f),
                    new Color(0.96f, 0.92f, 0.84f, 0f), TextAlignmentOptions.Center, true, 2.4f);
                return t;
            };
            mirrorTextL = make(mirrorL, "MirrorTextL"); mirrorTextR = make(mirrorR, "MirrorTextR");
            if (mirrorL != null) { mirrorMatL = mirrorL.material; mirrorMatL.EnableKeyword("_EMISSION"); mirrorMatL.SetColor("_EmissionColor", Color.black); }
            if (mirrorR != null) { mirrorMatR = mirrorR.material; mirrorMatR.EnableKeyword("_EMISSION"); mirrorMatR.SetColor("_EmissionColor", Color.black); }
        }

        IEnumerator StripsOn(bool on, float total)
        {
            if (strips == null || strips.Length == 0) yield break;
            var list = new List<S2Flicker>(strips); list.RemoveAll(s => s == null);
            list.Sort((a, b) => Mathf.Atan2(a.transform.position.z, a.transform.position.x).CompareTo(Mathf.Atan2(b.transform.position.z, b.transform.position.x)));
            float step = total / Mathf.Max(1, list.Count);
            foreach (var s in list) { s.powered = on; yield return new WaitForSeconds(step); }
        }

        IEnumerator MirrorGlow(float to, float s)
        {
            float from = mirrorMatL != null ? mirrorMatL.GetColor("_EmissionColor").r : 0f;
            for (float t = 0; t < s; t += Time.deltaTime)
            {
                float v = Mathf.Lerp(from, to, t / s);
                Color c = new Color(0.9f, 0.85f, 0.75f) * v;
                if (mirrorMatL != null) mirrorMatL.SetColor("_EmissionColor", c);
                if (mirrorMatR != null) mirrorMatR.SetColor("_EmissionColor", c);
                yield return null;
            }
        }

        IEnumerator ShowMirrors(string left, string right, float fadeS = 1.2f)
        {
            if (mirrorTextL == null) yield break;
            // fade the old text out, then the new one in
            for (float t = 1; t > 0; t -= Time.deltaTime / 0.6f) { SetAlpha(t); yield return null; }
            mirrorTextL.text = left; mirrorTextR.text = right;
            for (float t = 0; t < 1; t += Time.deltaTime / fadeS) { SetAlpha(t); yield return null; }
            SetAlpha(1f);
        }

        void SetAlpha(float a)
        {
            if (mirrorTextL != null) mirrorTextL.color = new Color(0.96f, 0.92f, 0.84f, a);
            if (mirrorTextR != null) mirrorTextR.color = new Color(0.96f, 0.92f, 0.84f, a);
        }

        void Hint(string s)
        {
            if (hintText == null)
            {
                hintText = Txt("S0_Hint", "", cam.transform, new Vector3(0f, -0.5f, 1.3f), Quaternion.identity, new Vector2(1f, 0.07f),
                    new Color(0.8f, 0.77f, 0.7f, 0f), TextAlignmentOptions.Center, false, 0.5f);
                OnTop(hintText);
            }
            hintText.text = s; hintText.color = new Color(0.8f, 0.77f, 0.7f, s.Length > 0 ? 0.85f : 0f);
        }

        // ---------------------------------------------------------------- first visit
        IEnumerator Intro()
        {
            Lock(true);
            SetPaper(false);
            yield return new WaitForSeconds(0.8f);
            StartCoroutine(FadeAudio(drone, 0.22f, 4f));
            StartCoroutine(StripsOn(true, 4f));
            yield return Fade(1f, 0f, 3.5f, Color.black);
            Lock(false);
            // nothing tells you where you are. Only the clipboard catches the light.
            float t = 0f;
            Material pm = PaperMaterial();
            while (!formOpen)
            {
                t += Time.deltaTime;
                if (pm != null && !formOpen) pm.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.5f) * (t > 6f ? 0.06f + 0.06f * Mathf.Sin(Time.time * 2f) : 0f));
                if (pickKey.WasPressedThisFrame() && LookingAt(clipboard, 3f, 22f)) OpenForm(true);
                yield return null;
            }
        }

        Material PaperMaterial()
        {
            if (clipboard == null) return null;
            foreach (var r in clipboard.GetComponentsInChildren<Renderer>())
            {
                if (r is TextMeshPro || r.GetComponent<TextMeshPro>() != null) continue;
                var mats = r.materials;
                foreach (var m in mats) if (m.name.Contains("Paper")) { m.EnableKeyword("_EMISSION"); return m; }
            }
            return null;
        }

        bool LookingAt(Transform t, float maxDist, float maxAngle)
        {
            if (t == null) return false;
            Vector3 d = t.position - cam.transform.position;
            return d.magnitude < maxDist && Vector3.Angle(cam.transform.forward, d) < maxAngle;
        }

        void Lock(bool on) { if (walker != null) walker.movementLocked = on; }

        // ---------------------------------------------------------------- the clipboard form
        void OpenForm(bool desktop)
        {
            formOpen = true; field = 0;
            if (desktop || !VRHandsTracked()) HoldOnCamera();
            BuildKeyboard();
            SetPaper(true);
            LightPaper(0.45f);
        }

        // the room is dark: the paper gives off a little light of its own so the form can be read
        void LightPaper(float k)
        {
            var m = PaperMaterial();
            if (m != null) m.SetColor("_EmissionColor", new Color(1f, 0.93f, 0.8f) * k);
        }

        bool VRHandsTracked()
        {
            var r = WristWatch.FindByName("Right Controller");
            return r != null && r.gameObject.activeInHierarchy && r.localPosition.sqrMagnitude > 1e-6f;
        }

        void HoldOnCamera()
        {
            holdingOnCamera = true;
            var rb = clipboard.GetComponent<Rigidbody>(); if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            var gi = clipboard.GetComponent<XRGrabInteractable>(); if (gi != null) gi.enabled = false;
            clipboard.SetParent(cam.transform, true);
            // paper (world up at rest) turned towards the eyes, the clip on top, a little below the line of sight
            Quaternion m = Quaternion.Euler(16f, 0f, 0f) * Quaternion.Euler(0f, 0f, 180f) * Quaternion.Euler(-90f, 0f, 0f);
            StartCoroutine(MoveLocal(clipboard, new Vector3(-0.17f, -0.06f, 0.6f), m * restRotation, 0.6f));
        }

        IEnumerator MoveLocal(Transform t, Vector3 pos, Quaternion rot, float s)
        {
            Vector3 p0 = t.localPosition; Quaternion r0 = t.localRotation;
            for (float k = 0; k < s; k += Time.deltaTime) { float e = Mathf.SmoothStep(0, 1, k / s); t.localPosition = Vector3.Lerp(p0, pos, e); t.localRotation = Quaternion.Slerp(r0, rot, e); yield return null; }
            t.localPosition = pos; t.localRotation = rot;
        }

        void BuildKeyboard()
        {
            var go = new GameObject("S0_Keyboard");
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, fwd);
            // VR: under the hands, tilted like a desk. Desktop: to the right of the held clipboard
            go.transform.position = holdingOnCamera ? cam.transform.position + fwd * 0.8f + Vector3.down * 0.3f + r * 0.27f
                                                    : cam.transform.position + fwd * 0.55f + Vector3.down * 0.34f;
            go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(35f, 0f, 0f);
            keyboard = go.AddComponent<S0Keyboard>(); keyboard.font = font;
            if (hudTextMaterial != null) keyboard.textMaterial = null; // keys sit in the world: normal depth
            keyboard.Build(new[]
            {
                new[] { "Ă", "Â", "Î", "Ș", "Ț" },
                new[] { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P" },
                new[] { "A", "S", "D", "F", "G", "H", "J", "K", "L" },
                new[] { "Z", "X", "C", "V", "B", "N", "M", "-", "ȘTERGE|BACK|2" },
                new[] { "SPAȚIU|SPACE|4.5", "GATA|ENTER|2.6" },
            });
            keyboard.Pressed += OnKey;
        }

        void OnTextInput(char c)
        {
            if (!formOpen || signing) return;
            if (char.IsLetter(c) || c == '-' || c == ' ') Type(c.ToString());
        }

        void Update()
        {
            if (!formOpen || signing || Keyboard.current == null) return;
            if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame) OnKey("ENTER");
            if (Keyboard.current.backspaceKey.wasPressedThisFrame) OnKey("BACK");
            if (Time.frameCount % 15 == 0) SetPaper(true);   // caret blink
        }

        void OnKey(string v)
        {
            if (!formOpen || signing) return;
            switch (v)
            {
                case "BACK": if (values[field].Length > 0) values[field] = values[field].Substring(0, values[field].Length - 1); break;
                case "SPACE": Type(" "); return;
                case "ENTER":
                    if (values[field].Trim().Length == 0) { StartCoroutine(Nudge()); return; }
                    values[field] = values[field].Trim();
                    if (field < Labels.Length - 1) field++;
                    else { StartCoroutine(Sign()); return; }
                    if (field == Labels.Length - 1 && keyboard != null) keyboard.SetLabel("ENTER", "GATA");
                    break;
                default: Type(v); return;
            }
            SetPaper(true);
        }

        void Type(string s)
        {
            if (values[field].Length >= 24) return;
            if (s == " " && (values[field].Length == 0 || values[field].EndsWith(" "))) return;
            bool start = values[field].Length == 0 || values[field].EndsWith(" ") || values[field].EndsWith("-");
            values[field] += start ? s.ToUpperInvariant() : s.ToLowerInvariant();
            if (field == Labels.Length - 1 && keyboard != null) keyboard.SetLabel("ENTER", "SEMNEAZĂ");
            SetPaper(true);
        }

        IEnumerator Nudge()
        {
            if (paperText == null) yield break;
            Vector3 p = paperText.transform.localPosition;
            for (float t = 0; t < 0.35f; t += Time.deltaTime) { paperText.transform.localPosition = p + Vector3.right * Mathf.Sin(t * 60f) * 0.003f; yield return null; }
            paperText.transform.localPosition = p;
        }

        void SetPaper(bool open, string signature = null)
        {
            if (paperText == null) return;
            var sb = new System.Text.StringBuilder();
            sb.Append("<b>FIȘĂ</b>\n<size=62%><color=#6a5a44>Completează cu sinceritate.</color></size>\n");
            for (int i = 0; i < Labels.Length; i++)
            {
                bool cur = open && i == field && !signing && signature == null;
                sb.Append("<size=70%><color=#5a4c3a>").Append(Labels[i]).Append("</color></size>\n");
                string v = values[i];
                bool caret = cur && (Time.time % 1f) < 0.55f;
                sb.Append(cur ? "<color=#1b1b3a>> " : "<color=#2a2a40>  ").Append(v.Length > 0 ? v : (cur ? "" : "____________"))
                  .Append(caret ? "|" : "").Append("</color>\n");
            }
            sb.Append("\n<size=70%><color=#5a4c3a>Semnătura:</color></size> ");
            sb.Append(signature != null ? "<i><color=#1b1b3a>" + signature + "</color></i>" : "<color=#2a2a40>____________</color>");
            paperText.text = sb.ToString();
        }

        IEnumerator Sign()
        {
            signing = true;
            if (keyboard != null) { keyboard.Pressed -= OnKey; Destroy(keyboard.gameObject); }
            string sig = values[0];
            for (int i = 1; i <= sig.Length; i++) { SetPaper(false, sig.Substring(0, i)); sfx.PlayOneShot(S0Audio.Scratch(), 0.25f); yield return new WaitForSeconds(0.09f); }
            gm.SetAll(values[0], values[1], values[2], values[3], values[4]);
            BtsRun.ResetScenarios();
            yield return new WaitForSeconds(0.8f);
            yield return Departure(firstScenario);
        }

        // the room lets you go: lights out around the ring, the mirrors fill with light, white, then the street
        IEnumerator Departure(string scene)
        {
            Lock(true);
            sfx.PlayOneShot(S0Audio.Whoosh(), 0.6f);
            StartCoroutine(FadeAudio(drone, 0f, 4f));
            StartCoroutine(FadeAudio(musicSrc, 0f, 3f));
            StartCoroutine(StripsOn(false, 3f));
            if (tableSpot != null) StartCoroutine(DimLight(tableSpot, 0f, 3f));
            yield return MirrorGlow(4f, 3.2f);
            yield return Fade(0f, 1f, 1.2f, new Color(1f, 0.97f, 0.92f));
            yield return new WaitForSeconds(0.4f);
            yield return Fade(1f, 1f, 0.01f, Color.black);
            yield return new WaitForSeconds(0.6f);
            SceneManager.LoadScene(scene);
        }

        IEnumerator DimLight(Light l, float to, float s)
        {
            float from = l.intensity;
            for (float t = 0; t < s; t += Time.deltaTime) { l.intensity = Mathf.Lerp(from, to, t / s); yield return null; }
            l.intensity = to;
        }

        // ---------------------------------------------------------------- coming back: the retrospective
        IEnumerator Debrief()
        {
            BtsRun.debriefPending = false;
            Lock(true);
            for (int i = 0; i < 5; i++) values[i] = new[] { gm.playerName, gm.fatherName, gm.motherName, gm.neighbourName, gm.friendName }[i];
            SetPaper(false, gm.playerName);
            PlaceRig(new Vector3(0f, 0f, -0.9f), 180f);
            if (music != null) { musicSrc.time = Mathf.Min(musicStart, music.length - 1f); musicSrc.Play(); StartCoroutine(FadeAudio(musicSrc, 0.18f, 6f)); }
            StartCoroutine(FadeAudio(drone, 0.12f, 4f));
            yield return new WaitForSeconds(1f);
            StartCoroutine(StripsOn(true, 6f));
            yield return Fade(1f, 0f, 4f, Color.black);
            Lock(false);
            StartCoroutine(MirrorGlow(0.18f, 3f));

            string you = GameManager.FirstName(gm.playerName);
            yield return Page("Ai mai fost aici" + (you.Length > 0 ? ", " + you : "") + ".",
                              "Aceasta este\n<b>Camera Oglinzii</b>.\n\n<size=70%>Aici începe totul.\nȘi aici se întoarce.</size>");
            if (BtsRun.s1Played) yield return Page(S1Did(), S1Meant());
            if (BtsRun.s2Played) yield return Page(S2Did(), S2Meant());
            yield return Question();
        }

        IEnumerator Page(string left, string right)
        {
            yield return ShowMirrors(left, right);
            float t = 0f; bool hinted = false;
            float need = Mathf.Clamp((left.Length + right.Length) * 0.045f, pageMinSeconds, pageMaxSeconds);
            nextAction.Enable();
            while (t < pageMaxSeconds)
            {
                t += Time.deltaTime;
                if (t > 3f && !hinted) { hinted = true; Hint("Trigger, A sau Spațiu: mai departe"); }
                if (t > 2.5f && nextAction.WasPressedThisFrame()) break;
                if (t > need + 8f) break;              // nobody pressed anything: go on by itself
                yield return null;
            }
            nextAction.Disable();
            Hint("");
        }

        static string Bullets(List<string> l) { return "<align=left><size=62%>" + string.Join("\n", l.ConvertAll(x => "· " + x)) + "</size></align>"; }

        string S1Did()
        {
            var l = new List<string> { "Ai vrut doar să ajungi la timp la întâlnire." };
            if (BtsRun.s1WatchSeconds >= 1f) l.Add("Te-ai uitat la ceas " + Mathf.RoundToInt(BtsRun.s1WatchSeconds) + " secunde, numărându-le.");
            if (BtsRun.s1AngryGestures > 0) l.Add("Ai gesticulat nervos de " + BtsRun.s1AngryGestures + (BtsRun.s1AngryGestures == 1 ? " dată." : " ori."));
            if (BtsRun.s1WatchSeconds < 1f && BtsRun.s1AngryGestures == 0) l.Add("Ai așteptat. Nu te-ai enervat.");
            return "<b>INTERSECȚIA</b>\n<size=55%>ce ai făcut</size>\n\n" + Bullets(l);
        }

        string S1Meant()
        {
            string f = GameManager.FirstName(gm.fatherName), m = GameManager.FirstName(gm.motherName);
            return "<size=55%>ce însemna</size>\n\n<size=70%>În ambulanța blocată era tatăl tău, <b>" + f + "</b>.\n\n" +
                   "Cât timp tu numărai secundele până la o întâlnire, el se lupta pentru fiecare dintre ele.\n\n" +
                   (m.Length > 0 ? m + " a ajuns lângă el înaintea ta." : "") + "</size>";
        }

        string S2Did()
        {
            var l = new List<string>();
            foreach (var x in (BtsRun.s2Lines ?? "").Split('|')) { var s = x.Trim(); if (s.Length > 0) l.Add("Ai spus: „" + s + "”"); }
            if (BtsRun.s2CoinPicked) l.Add("Ai ridicat leul de pe jos și i l-ai dat.");
            else if (BtsRun.s2Paid) l.Add("Ai plătit tu restul.");
            else l.Add("Ai lăsat leul ei pe jos.");
            if (BtsRun.s2Gestures > 0) l.Add("Ai arătat că te grăbești de " + BtsRun.s2Gestures + (BtsRun.s2Gestures == 1 ? " dată." : " ori."));
            l.Add("Ai așteptat în liniște " + Mathf.RoundToInt(BtsRun.s2QuietSeconds) + " secunde.");
            return "<b>COADA</b>\n<size=55%>ce ai făcut</size>\n\n" + Bullets(l);
        }

        string S2Meant()
        {
            string n = GameManager.FirstName(gm.neighbourName);
            string tail = !string.IsNullOrEmpty(BtsRun.s2HarshLine) ? "După vorbele tale, a hotărât să nu mai deranjeze pe nimeni."
                        : BtsRun.s2CoinPicked || BtsRun.s2Paid ? "Un gest mic i-a făcut seara mai ușoară."
                        : (BtsRun.s2Lines ?? "").Trim().Length > 0 ? "Singurul lucru pe care i l-ai spus a fost să se grăbească."
                        : "Nimeni nu i-a spus nimic. Nici tu.";
            return "<size=55%>ce însemna</size>\n\n<size=70%><b>" + n + "</b> e vecina ta. Trăiește singură de când a murit Mihai.\n\n" +
                   "Cele trei minute de la casă au fost singura ei conversație din toată ziua.\n\n" + tail + "</size>";
        }

        IEnumerator Question()
        {
            yield return ShowMirrors("Dacă ai putea\ns-o iei de la capăt,", "ai face\naltfel?", 2f);
            yield return MirrorGlow(0.35f, 2f);
            // two big keys in front of you, plus A / B and 1 / 2
            var go = new GameObject("S0_Answer");
            Vector3 fwd = cam.transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward; fwd.Normalize();
            go.transform.position = cam.transform.position + fwd * 0.75f + Vector3.down * 0.14f;
            go.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(15f, 0f, 0f);
            var kb = go.AddComponent<S0Keyboard>(); kb.font = font;
            kb.Build(new[] { new[] { "DA|YES|3", "NU|NO|3" } }, 0.1f, 0.06f);
            string answer = null;
            kb.Pressed += v => answer = v;
            yesAction.Enable(); noAction.Enable();
            Hint("DA: A sau tasta 1      NU: B sau tasta 2");
            while (answer == null)
            {
                if (yesAction.WasPressedThisFrame()) answer = "YES";
                else if (noAction.WasPressedThisFrame()) answer = "NO";
                yield return null;
            }
            yesAction.Disable(); noAction.Disable(); Hint("");
            Destroy(go);
            if (answer == "YES")
            {
                BtsRun.loops++;
                yield return ShowMirrors("Atunci,", "de la capăt.", 1f);
                yield return new WaitForSeconds(2.5f);
                BtsRun.ResetScenarios();
                yield return Departure(firstScenario);
            }
            else
            {
                yield return ShowMirrors("Poate", "altă dată.", 1f);
                yield return new WaitForSeconds(3f);
                StartCoroutine(StripsOn(false, 3f));
                StartCoroutine(FadeAudio(musicSrc, 0f, 4f));
                yield return Fade(0f, 1f, 4f, Color.black);
                GameManager.ClearNames(); BtsRun.ResetScenarios();
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);    // the room again, as for a new person
            }
        }
    }

    /// <summary>Placeholder sounds for the room: a low drone, the pen scratch, the departure whoosh.</summary>
    public static class S0Audio
    {
        const int Rate = 22050;
        static AudioClip _drone, _scratch, _whoosh;
        static AudioClip Make(string n, float s, System.Func<float, float> f)
        {
            int c = Mathf.CeilToInt(s * Rate); var d = new float[c];
            for (int i = 0; i < c; i++) d[i] = f((float)i / Rate);
            var a = AudioClip.Create(n, c, 1, Rate, false); a.SetData(d, 0); return a;
        }
        public static AudioClip Drone()
        {
            if (_drone != null) return _drone;
            // 8 s loop: three low partials that drift against each other
            _drone = Make("room_drone", 8f, t => 0.12f * Mathf.Sin(2f * Mathf.PI * 55f * t) + 0.07f * Mathf.Sin(2f * Mathf.PI * 82.5f * t + Mathf.Sin(t * 0.785f) * 2f)
                                               + 0.04f * Mathf.Sin(2f * Mathf.PI * 110.25f * t));
            return _drone;
        }
        public static AudioClip Scratch()
        {
            if (_scratch != null) return _scratch;
            var rng = new System.Random(5); float lp = 0f;
            _scratch = Make("pen", 0.08f, t => { lp += ((float)(rng.NextDouble() * 2 - 1) - lp) * 0.35f; return 0.4f * lp * Mathf.Sin(Mathf.PI * t / 0.08f); });
            return _scratch;
        }
        public static AudioClip Whoosh()
        {
            if (_whoosh != null) return _whoosh;
            var rng = new System.Random(9); float lp = 0f;
            _whoosh = Make("whoosh", 4.5f, t =>
            {
                float k = Mathf.Clamp01(t / 4.5f);
                lp += ((float)(rng.NextDouble() * 2 - 1) - lp) * Mathf.Lerp(0.02f, 0.5f, k * k);
                return 0.5f * lp * Mathf.Sin(Mathf.PI * k) + 0.06f * Mathf.Sin(2f * Mathf.PI * (60f + 400f * k * k) * t) * k;
            });
            return _whoosh;
        }
    }
}
