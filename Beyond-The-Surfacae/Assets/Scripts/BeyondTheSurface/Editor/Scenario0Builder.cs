using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace BeyondTheSurface.EditorTools
{
    /// <summary>
    /// Beyond The Surface > Build Scenario 0 (Camera Oglinzii)
    /// Creates Assets/Scenes/Scenario0.unity from SampleScene (keeps the XR rig, drops the street), drops in
    /// S0_Room.fbx and makes it playable: URP materials, colliders, the grabbable clipboard with its form text,
    /// the light strips, lights, probe, dust, and the Scenario0Controller wiring. Puts the room first in the build,
    /// so the game starts and ends here. Safe to run again after re-exporting from Blender.
    /// </summary>
    public static class Scenario0Builder
    {
        const string ScenePath = "Assets/Scenes/Scenario0.unity";
        const string SourceScene = "Assets/Scenes/SampleScene.unity";
        const string ModelPath = "Assets/Models/Scenario0/S0_Room.fbx";
        const string MatDir = "Assets/Models/Scenario0/Materials";
        const string FontPath = "Assets/Models/Scenario2/BTS_LiberationSans_RO.asset";
        static readonly string[] Keep = { "Lighting", "MR Interaction Setup", "Permissions Manager", "Environment", "UI", "S0_Room" };

        static GameObject room;

        [MenuItem("Beyond The Surface/Build Scenario 0 (Camera Oglinzii)")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) { Debug.LogError("[BTS S0] Could not copy " + SourceScene); return; }
                AssetDatabase.Refresh();
            }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }
            // only the XR rig and the scene services stay
            foreach (var g in scene.GetRootGameObjects())
                if (!Keep.Contains(g.name)) Object.DestroyImmediate(g);
            foreach (var n in new[] { "Environment", "UI" }) { var g = Root(n); if (g != null) g.SetActive(false); }

            room = Root("S0_Room");
            if (room == null)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
                if (model == null) { Debug.LogError("[BTS S0] " + ModelPath + " not found."); return; }
                room = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                room.name = "S0_Room";
            }
            foreach (var t in room.GetComponentsInChildren<Transform>(true).ToList())
                if (t != null && (t.name.StartsWith("S0L_") || t.name == "PaperText")) Object.DestroyImmediate(t.gameObject);

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Materials();
            Colliders();
            var paper = Clipboard(font);
            var strips = Strips(out var spot);
            Environment();
            Dust();
            Wire(paper, strips, spot, font);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            BuildOrder();
            Debug.Log("[BTS S0] Camera Oglinzii built.");
        }

        static GameObject Root(string n)
        {
            foreach (var g in EditorSceneManager.GetActiveScene().GetRootGameObjects()) if (g.name == n) return g;
            return null;
        }

        static Transform Find(string n)
        {
            foreach (var t in room.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            return null;
        }

        static T Need<T>(GameObject g) where T : Component { var c = g.GetComponent<T>(); return c != null ? c : g.AddComponent<T>(); }

        // ------------------------------------------------------------------ materials
        static readonly Dictionary<string, (Color col, float smooth, float metal, Color emit)> Look = new Dictionary<string, (Color, float, float, Color)>
        {
            { "RR_Floor", (new Color(0.035f, 0.033f, 0.04f), 0.86f, 0f, Color.black) },          // dark polished stone
            { "RR_Wall", (new Color(0.07f, 0.065f, 0.08f), 0.25f, 0f, Color.black) },
            { "RR_Ceiling", (new Color(0.02f, 0.02f, 0.025f), 0.1f, 0f, Color.black) },
            { "RR_Gold", (new Color(0.78f, 0.6f, 0.32f), 0.72f, 1f, Color.black) },
            { "RR_SkyRing", (new Color(0.9f, 0.9f, 1f), 0.5f, 0f, new Color(0.75f, 0.82f, 1f) * 2.2f) },
            { "RR_LightStrip", (new Color(1f, 0.95f, 0.88f), 0.5f, 0f, new Color(1f, 0.86f, 0.66f) * 3.2f) },
            { "RR_TableWood", (new Color(0.11f, 0.06f, 0.035f), 0.62f, 0f, Color.black) },
            { "RR_Velvet", (new Color(0.24f, 0.03f, 0.05f), 0.18f, 0f, Color.black) },
            { "RR_Leather", (new Color(0.16f, 0.08f, 0.045f), 0.42f, 0f, Color.black) },
            { "RR_Paper", (new Color(0.93f, 0.9f, 0.82f), 0.12f, 0f, Color.black) },
            { "RR_Mirror", (new Color(0.62f, 0.64f, 0.68f), 0.96f, 1f, Color.black) },
        };

        static Material Mat(string name)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Models/Scenario0", "Materials");
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            var l = Look.TryGetValue(name, out var v) ? v : (Color.gray, 0.3f, 0f, Color.black);
            m.SetColor("_BaseColor", l.Item1); m.SetFloat("_Smoothness", l.Item2); m.SetFloat("_Metallic", l.Item3);
            // every material can glow: the controller lights the paper and the mirrors at runtime
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", l.Item4);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Materials()
        {
            var cache = new Dictionary<string, Material>();
            foreach (var r in room.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.Replace(" (Instance)", "");
                    if (!cache.TryGetValue(n, out var m)) { m = Mat(n); cache[n] = m; }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = r.name.StartsWith("RR_Strip") || r.name == "RR_SkyRing" || r.name.StartsWith("S0_Mirror") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            AssetDatabase.SaveAssets();
        }

        static void Colliders()
        {
            foreach (var mf in room.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name;
                if (n == "S0_Clipboard" || n.StartsWith("RR_Strip") || n == "RR_SkyRing" || n == "RR_Ceiling" || n == "RR_TableCloth" || n == "RR_FloorRing" || n == "RR_Skirting") continue;
                var mc = Need<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; mc.convex = false;
                if (!n.StartsWith("S0_Mirror"))
                    GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic);
            }
            // the round wall is an inward cylinder; a low invisible ring keeps the player off the light strips
            var fence = new GameObject("S0L_Fence"); fence.transform.SetParent(room.transform, false);
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                var g = new GameObject("S0L_FenceSeg" + i); g.transform.SetParent(fence.transform, false);
                g.transform.position = new Vector3(Mathf.Cos(a) * 5.05f, 1f, Mathf.Sin(a) * 5.05f);
                g.transform.rotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                g.AddComponent<BoxCollider>().size = new Vector3(1.4f, 2f, 0.1f);
            }
        }

        // ------------------------------------------------------------------ the clipboard
        static TextMeshPro Clipboard(TMP_FontAsset font)
        {
            var cb = Find("S0_Clipboard");
            if (cb == null) { Debug.LogError("[BTS S0] S0_Clipboard missing in the FBX."); return null; }
            var mf = cb.GetComponent<MeshFilter>();
            var mr = cb.GetComponent<MeshRenderer>();
            foreach (var c in cb.GetComponents<Collider>()) Object.DestroyImmediate(c);
            var bc = cb.gameObject.AddComponent<BoxCollider>();
            bc.center = mf.sharedMesh.bounds.center; bc.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.02f);
            var rb = Need<Rigidbody>(cb.gameObject); rb.mass = 0.4f; rb.isKinematic = false; rb.useGravity = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var gi = Need<XRGrabInteractable>(cb.gameObject);
            gi.useDynamicAttach = true; gi.movementType = XRBaseInteractable.MovementType.Instantaneous; gi.throwOnDetach = false;

            // the form, printed on the paper: lying flat, readable from the player's side with the clip at the top
            // the paper is its own submesh: fit the text to it (minus the strip under the clip), not to the whole board
            var mesh = mf.sharedMesh; var mats = mr.sharedMaterials;
            Bounds pb = mesh.bounds;
            for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
                if (mats[i] != null && mats[i].name.Contains("Paper")) pb = mesh.GetSubMesh(i).bounds;
            const float margin = 0.022f, clipStrip = 0.05f;                  // the clip sits on the -z end of the paper
            float w = pb.size.x - 2f * margin, h = pb.size.z - clipStrip - 0.012f;
            Vector3 localCenter = new Vector3(pb.center.x, pb.max.y + 0.0015f, pb.center.z + (clipStrip - 0.012f) * 0.5f);
            var go = new GameObject("PaperText");
            go.transform.SetParent(cb, false);
            go.transform.localPosition = localCenter;
            go.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            if (font != null) t.font = font;
            t.rectTransform.sizeDelta = new Vector2(w, h);
            t.margin = Vector4.zero;
            t.enableAutoSizing = false; t.fontSize = 0.14f;
            t.alignment = TextAlignmentOptions.Top; t.color = new Color(0.12f, 0.11f, 0.16f);
            t.textWrappingMode = TextWrappingModes.Normal; t.overflowMode = TextOverflowModes.Truncate;
            t.text = "";
            return t;
        }

        // ------------------------------------------------------------------ light
        static List<S2Flicker> Strips(out Light spot)
        {
            var lights = new GameObject("S0L_Lights"); lights.transform.SetParent(room.transform, false);
            var list = new List<S2Flicker>();
            int i = 0;
            foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("RR_Strip")).OrderBy(r => r.name))
            {
                var f = Need<S2Flicker>(r.gameObject);
                f.mode = S2Flicker.Mode.Steady; f.glowRenderer = r; f.glowColor = new Color(1f, 0.86f, 0.66f) * 3.2f; f.powered = true;
                // a soft wash on every third strip; the rest only glow
                // (none next to the mirrors: their highlight would sit on top of the text)
                if (i++ % 3 == 0 && r.bounds.center.z > -3f)
                {
                    var lg = new GameObject("S0L_StripLight_" + r.name.Substring(9)); lg.transform.SetParent(lights.transform, false);
                    Vector3 p = r.bounds.center; lg.transform.position = new Vector3(p.x * 0.9f, 2.2f, p.z * 0.9f);
                    var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.84f, 0.65f); l.intensity = 1.1f; l.range = 4.5f;
                    l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Realtime;
                    f.targetLight = l;
                }
                list.Add(f);
            }
            // warm spot on the table: the one thing to look at
            var sg = new GameObject("S0L_TableSpot"); sg.transform.SetParent(lights.transform, false);
            sg.transform.position = new Vector3(0f, 4.0f, 0f); sg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            spot = sg.AddComponent<Light>(); spot.type = LightType.Spot; spot.color = new Color(1f, 0.8f, 0.55f); spot.intensity = 9f; spot.range = 6f;
            spot.spotAngle = 26f; spot.innerSpotAngle = 12f; spot.shadows = LightShadows.Soft; spot.lightmapBakeType = LightmapBakeType.Realtime;
            // cold light from below on the two mirrors
            foreach (var n in new[] { "S0_Mirror_L", "S0_Mirror_R" })
            {
                var m = Find(n); if (m == null) continue;
                var b = m.GetComponent<Renderer>().bounds;
                var g = new GameObject("S0L_Up_" + n); g.transform.SetParent(lights.transform, false);
                g.transform.position = new Vector3(b.center.x, 0.1f, b.max.z + 0.9f);
                g.transform.rotation = Quaternion.LookRotation(new Vector3(b.center.x, b.max.y, b.center.z) - g.transform.position);
                var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.color = new Color(0.62f, 0.74f, 1f); l.intensity = 3.5f; l.range = 5f;
                l.spotAngle = 55f; l.innerSpotAngle = 25f; l.shadows = LightShadows.None; l.lightmapBakeType = LightmapBakeType.Realtime;
            }
            return list;
        }

        static void Environment()
        {
            var lighting = Root("Lighting");
            if (lighting != null) { var dl = lighting.transform.Find("Directional Light"); if (dl != null) dl.gameObject.SetActive(false); }
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.035f, 0.035f, 0.045f);
            RenderSettings.fog = false;
            var pg = new GameObject("S0L_Probe"); pg.transform.SetParent(room.transform, false); pg.transform.position = new Vector3(0f, 1.6f, 0f);
            var p = pg.AddComponent<ReflectionProbe>(); p.mode = ReflectionProbeMode.Realtime; p.refreshMode = ReflectionProbeRefreshMode.EveryFrame;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            p.size = new Vector3(11f, 4.3f, 11f); p.boxProjection = true; p.resolution = 128;
        }

        static void Dust()
        {
            var g = new GameObject("S0L_Dust"); g.transform.SetParent(room.transform, false); g.transform.position = new Vector3(0f, 2f, 0f);
            var ps = g.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = 14f; main.startSpeed = 0.02f; main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.012f);
            main.startColor = new Color(1f, 0.92f, 0.78f, 0.35f); main.maxParticles = 600; main.simulationSpace = ParticleSystemSimulationSpace.World; main.prewarm = true;
            var em = ps.emission; em.rateOverTime = 40f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(7f, 3.5f, 7f);
            var no = ps.noise; no.enabled = true; no.strength = 0.03f; no.frequency = 0.2f;
            var r = g.GetComponent<ParticleSystemRenderer>();
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/S0_Dust.mat");
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, MatDir + "/S0_Dust.mat"); }
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f); m.SetColor("_BaseColor", new Color(1f, 0.92f, 0.8f, 0.5f)); EditorUtility.SetDirty(m);
            r.sharedMaterial = m;
        }

        static void Wire(TextMeshPro paper, List<S2Flicker> strips, Light spot, TMP_FontAsset font)
        {
            var old = Root("Scenario0"); if (old != null) Object.DestroyImmediate(old);
            var go = new GameObject("Scenario0");
            var c = go.AddComponent<Scenario0Controller>();
            var sp = new GameObject("S0L_Spawn"); sp.transform.SetParent(room.transform, false);
            sp.transform.position = new Vector3(0f, 0f, 2.4f); sp.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            c.spawn = sp.transform;
            c.clipboard = Find("S0_Clipboard"); c.paperText = paper;
            c.mirrorL = Find("S0_Mirror_L")?.GetComponent<Renderer>(); c.mirrorR = Find("S0_Mirror_R")?.GetComponent<Renderer>();
            c.strips = strips.ToArray(); c.tableSpot = spot; c.font = font;
            c.hudPanelMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/Scenario2/Materials/S2_HUD_Panel.mat");
            c.hudTextMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/Scenario2/Materials/S2_HUD_Text.mat");
            c.music = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Music_DramaticStrings.ogg");
            // the rig starts at the spawn in the editor too
            var rig = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
            if (rig != null) { rig.transform.position = sp.transform.position; rig.transform.rotation = sp.transform.rotation; }
        }

        // the room opens the game; the street and the shop follow
        static void BuildOrder()
        {
            var order = new[] { ScenePath, "Assets/Scenes/SampleScene.unity", "Assets/Scenes/Scenario2.unity" };
            var list = order.Select(p => new EditorBuildSettingsScene(p, true)).ToList();
            foreach (var s in EditorBuildSettings.scenes) if (!order.Contains(s.path)) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
