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
    /// Beyond The Surface > Build Scenario 2
    /// Turns the three Blender exports (S2_Supermarket, S2_Characters, S2_Apartment) inside Scenario2.unity into the
    /// playable scene: URP materials, colliders, grabbable products and memories, lights, the rainy street outside,
    /// in-world texts and the Scenario2Controller wiring. Safe to run again after re-exporting from Blender.
    /// </summary>
    public static class Scenario2Builder
    {
        const string ScenePath = "Assets/Scenes/Scenario2.unity";
        const string MatDir = "Assets/Models/Scenario2/Materials";
        const string FontPath = "Assets/Models/Scenario2/BTS_LiberationSans_RO.asset";

        static GameObject sm, ch, ap;
        static TMP_FontAsset font;

        [MenuItem("Beyond The Surface/Build Scenario 2")]
        public static void Build()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }
            sm = Root("S2_Supermarket"); ch = Root("S2_Characters"); ap = Root("S2_Apartment");
            if (sm == null || ch == null || ap == null) { Debug.LogError("[BTS S2] Drop S2_Supermarket/S2_Characters/S2_Apartment FBX into the scene first."); return; }

            foreach (var n in new[] { "S2_Lights", "S2_Outside", "S2_Markers", "S2_Texts", "Scenario2" }) { var g = Root(n); if (g != null) Object.DestroyImmediate(g); }
            // things a previous run parented under the models
            foreach (var t in All(sm, ap).ToList())
                if (t != null && (t.name.StartsWith("Light_") || t.name == "S2_DoorBlocker" || t.name == "S2_FruitPile" || t.name.StartsWith("Calendar_") || t.name == "Recipe_Text" || t.name == "Answering_LCD"))
                    Object.DestroyImmediate(t.gameObject);

            font = MakeFont();
            Materials();
            Colliders();
            var grab = Grabbables();
            var mem = Memories();
            var lights = Lights(out var lamp, out var candle);
            Outside();
            Texts();
            var mk = Markers();
            Environment();
            Wire(grab, mem, lights, lamp, candle, mk);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToBuild();
            Debug.Log("[BTS S2] Scenario 2 built.");
        }

        // ------------------------------------------------------------------ helpers
        static GameObject Root(string n)
        {
            foreach (var g in EditorSceneManager.GetActiveScene().GetRootGameObjects()) if (g.name == n) return g;
            return null;
        }

        static Transform Find(GameObject root, string n)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            return null;
        }

        static IEnumerable<Transform> All(params GameObject[] roots)
        {
            foreach (var r in roots) foreach (var t in r.GetComponentsInChildren<Transform>(true)) yield return t;
        }

        static T Need<T>(GameObject g) where T : Component { var c = g.GetComponent<T>(); return c != null ? c : g.AddComponent<T>(); }

        static GameObject Child(string name, Transform parent, Vector3 pos, Vector3 euler)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            g.transform.position = pos; g.transform.rotation = Quaternion.Euler(euler); return g;
        }

        static Light AddLight(string name, Transform parent, Vector3 pos, LightType type, Color c, float intensity, float range, LightShadows shadows, Vector3 euler = default, float spot = 60f)
        {
            var g = Child(name, parent, pos, euler);
            var l = g.AddComponent<Light>();
            l.type = type; l.color = c; l.intensity = intensity; l.range = range; l.shadows = shadows;
            l.shadowStrength = 0.75f; l.spotAngle = spot; l.innerSpotAngle = spot * 0.5f; l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        // ------------------------------------------------------------------ font with Romanian letters
        // every character the scenario can show, baked once into a STATIC atlas: a dynamic atlas that keeps
        // changing at runtime left world-space and overlay text with half-drawn letters (â without its hat)
        static string Charset()
        {
            var sb = new System.Text.StringBuilder();
            for (char ch = (char)32; ch < 127; ch++) sb.Append(ch);
            sb.Append("ăâîșțĂÂÎȘȚşţŞŢ„”“’–—·…°");
            return sb.ToString();
        }

        static TMP_FontAsset MakeFont()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (existing != null && existing.atlasPopulationMode == AtlasPopulationMode.Static) return existing;
            if (existing != null) { AssetDatabase.DeleteAsset(FontPath); }
            Font ttf = null;
            foreach (var guid in AssetDatabase.FindAssets("LiberationSans t:Font"))
            {
                ttf = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guid));
                if (ttf != null) break;
            }
            if (ttf == null) { Debug.LogWarning("[BTS S2] LiberationSans.ttf not found; texts will drop diacritics."); return null; }
            var fa = TMP_FontAsset.CreateFontAsset(ttf, 72, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = "BTS_LiberationSans_RO";
            AssetDatabase.CreateAsset(fa, FontPath);
            fa.atlasTextures[0].name = "BTS_LiberationSans_RO Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = "BTS_LiberationSans_RO Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            fa.TryAddCharacters(Charset(), out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("[BTS S2] Font is missing: " + missing);
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        // ------------------------------------------------------------------ materials
        static readonly Dictionary<string, (Color col, float k)> Emissive = new Dictionary<string, (Color, float)>
        {
            { "SM_FluoTube", (new Color(0.85f, 0.95f, 1f), 4.5f) },
            { "SM_FridgeInner", (new Color(0.8f, 0.9f, 1f), 1.3f) },
            { "SM_Screen", (new Color(0.3f, 0.9f, 0.5f), 1.6f) },
            { "SM_SignRed", (new Color(0.8f, 0.08f, 0.06f), 0.5f) },
            { "SM_SignGreen", (new Color(0.08f, 0.55f, 0.22f), 0.45f) },
            { "AP_LampShade", (new Color(1f, 0.7f, 0.4f), 2.2f) },
            { "AP_CandleFlame", (new Color(1f, 0.55f, 0.15f), 7f) },
        };

        static readonly Dictionary<string, (float smooth, float metal)> Surface = new Dictionary<string, (float, float)>
        {
            { "SM_Floor", (0.72f, 0f) }, { "SM_Glass", (0.95f, 0f) }, { "SM_ShelfMetal", (0.55f, 0.6f) }, { "SM_CounterTop", (0.6f, 0.4f) },
            { "SM_Coin", (0.75f, 1f) }, { "SM_Frame", (0.5f, 0.8f) }, { "SM_FridgeBody", (0.55f, 0.4f) }, { "SM_Belt", (0.15f, 0f) },
            { "AP_Parquet", (0.5f, 0f) }, { "AP_China", (0.85f, 0f) }, { "AP_ChinaRim", (0.8f, 0f) }, { "AP_WoodDark", (0.45f, 0f) },
            { "AP_CandleGlass", (0.85f, 0f) }, { "AP_Radiator", (0.4f, 0.1f) }, { "CHR_GlassFrame", (0.7f, 1f) }, { "SM_MilkCarton", (0.3f, 0f) },
            { "SM_AppleRed", (0.6f, 0f) }, { "SM_AppleGreen", (0.6f, 0f) }, { "AP_PhoneCream", (0.6f, 0f) }, { "AP_Black", (0.5f, 0f) },
        };

        static Material MakeMat(string name, Color baseColor)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Models/Scenario2", "Materials");
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(baseColor.r, baseColor.g, baseColor.b, 1f));
            var s = Surface.TryGetValue(name, out var sv) ? sv : (0.22f, 0f);
            m.SetFloat("_Smoothness", s.Item1); m.SetFloat("_Metallic", s.Item2);
            if (Emissive.TryGetValue(name, out var e))
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", e.col * e.k);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (name == "SM_SignGreen") m.SetColor("_BaseColor", new Color(0.04f, 0.32f, 0.14f));
            if (name == "SM_SignRed") m.SetColor("_BaseColor", new Color(0.45f, 0.04f, 0.03f));
            if (name == "SM_Glass")
            {
                m.SetColor("_BaseColor", new Color(0.08f, 0.1f, 0.12f, 0.3f));
                m.SetFloat("_Smoothness", 0.8f);
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Materials()
        {
            var cache = new Dictionary<string, Material>();
            foreach (var r in sm.GetComponentsInChildren<Renderer>(true).Concat(ch.GetComponentsInChildren<Renderer>(true)).Concat(ap.GetComponentsInChildren<Renderer>(true)))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.Replace(" (Instance)", "");
                    if (!cache.TryGetValue(n, out var m))
                    {
                        Color c = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.gray;
                        m = MakeMat(n, c); cache[n] = m;
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = r.name.StartsWith("SM_Fluo") || r.name.Contains("Glass") || r.name.Contains("Flame") || r.name.Contains("Shade") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ colliders
        static readonly string[] NoCollider = { "Fluo", "Products", "Text", "Chain", "Elena_", "Band", "Stand_Fruit", "Loaves", "Belt", "Screen", "Flame",
                                                "Clock_", "Doily", "Cloth", "Rug", "Shade", "Plant", "Walnut", "Answering", "Carpet", "Skirting", "Ceiling", "Door_" };

        static void Colliders()
        {
            foreach (var mf in sm.GetComponentsInChildren<MeshFilter>(true).Concat(ap.GetComponentsInChildren<MeshFilter>(true)))
            {
                string n = mf.name;
                if (n.StartsWith("Grab_") || n.StartsWith("Int_") || n.StartsWith("Prod_") || NoCollider.Any(x => n.Contains(x))) continue;
                var mc = Need<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; mc.convex = false;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic);
            }
            foreach (var n in new[] { "CHR_Elena", "CHR_Ioana", "CHR_Man" })
            {
                var t = Find(ch, n); if (t == null) continue;
                var cc = Need<CapsuleCollider>(t.gameObject); cc.center = new Vector3(0, 0.85f, 0); cc.height = 1.7f; cc.radius = 0.24f;
                Need<S2Npc>(t.gameObject);
            }
            // the loose fruit has no colliders: an invisible top surface per crate keeps the grabbable apples on the pile
            foreach (var z in new[] { -3.3f, -4.0f, -4.7f })
            {
                var pile = new GameObject("S2_FruitPile"); pile.transform.SetParent(sm.transform, false);
                pile.transform.position = new Vector3(-12.6f, 0.81f, z);
                pile.AddComponent<BoxCollider>().size = new Vector3(0.84f, 0.16f, 0.54f);
            }
            // the entrance stays closed for the player (Elena is not physical and walks through)
            var door = Find(sm, "SM_Door_L");
            if (door != null)
            {
                var block = new GameObject("S2_DoorBlocker"); block.transform.SetParent(sm.transform, false);
                block.transform.position = new Vector3(-12f, 1.2f, 0.25f);
                var bc = block.AddComponent<BoxCollider>(); bc.size = new Vector3(2.2f, 2.4f, 0.2f);
            }
        }

        // ------------------------------------------------------------------ grabbables
        static XRGrabInteractable MakeGrab(Transform t, float mass, bool kinematic)
        {
            var rb = Need<Rigidbody>(t.gameObject); rb.mass = mass; rb.isKinematic = kinematic; rb.useGravity = !kinematic;
            rb.interpolation = kinematic ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (t.GetComponent<Collider>() == null)
            {
                var mf = t.GetComponent<MeshFilter>();
                var bc = t.gameObject.AddComponent<BoxCollider>();
                if (mf != null && mf.sharedMesh != null) { bc.center = mf.sharedMesh.bounds.center; bc.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.03f); }
            }
            var gi = Need<XRGrabInteractable>(t.gameObject);
            gi.useDynamicAttach = true; gi.movementType = XRBaseInteractable.MovementType.Instantaneous; gi.throwOnDetach = true;
            return gi;
        }

        // what a product counts as on the shopping list, from its material
        static string KindOf(Transform t)
        {
            var r = t.GetComponent<Renderer>(); if (r == null) return "";
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string n = m.name;
                if (n.StartsWith("SM_BreadCrust")) return "pâine";
                if (n.StartsWith("SM_MilkCarton") || n.StartsWith("SM_MilkBlue")) return "lapte";
                if (n.StartsWith("SM_AppleRed") || n.StartsWith("SM_AppleGreen")) return "mere";
            }
            return "";
        }

        static List<XRGrabInteractable> Grabbables()
        {
            // the three glowing "hint" products, returned for the controller
            var list = new List<XRGrabInteractable>();
            // EVERY product in the shop is grabbable: shelves, fridges, cooler, bread, fruit, plus the hint items
            int count = 0;
            foreach (var t in sm.GetComponentsInChildren<Transform>(true))
            {
                if (!(t.name.StartsWith("Prod_") || t.name.StartsWith("Grab_Bread") || t.name.StartsWith("Grab_Milk") || t.name.StartsWith("Grab_Apple"))) continue;
                var gi = MakeGrab(t, 0.3f, true);              // still on the shelf until you take it
                Need<S2Grabbable>(t.gameObject).kind = KindOf(t);
                if (t.name.StartsWith("Grab_")) list.Add(gi);
                count++;
            }
            Debug.Log("[BTS S2] grabbable products: " + count);
            var coin = Find(sm, "Grab_Coin");
            if (coin != null)
            {
                var sc = Need<SphereCollider>(coin.gameObject); sc.radius = 0.06f; // easier to pick up than the 2 cm coin itself
                MakeGrab(coin, 0.01f, true);
            }
            var basket = Find(sm, "Grab_Basket");
            if (basket != null)
            {
                var gb = basket.GetComponent<XRGrabInteractable>(); if (gb != null) Object.DestroyImmediate(gb);
                foreach (var c in basket.GetComponents<Collider>()) Object.DestroyImmediate(c);
                Need<S2Basket>(basket.gameObject);
            }
            return list;
        }

        static List<S2Interactable> Memories()
        {
            var map = new (string obj, string line, float radius, bool kinematic)[]
            {
                ("Int_Plates", "V02", 0.25f, false), ("Int_Photo", "V03", 0.18f, false), ("Int_Calendar", "V04", 0.25f, true),
                ("Int_Phone", "V05", 0.18f, false), ("Int_Recipe", "V06", 0.18f, false), ("Int_Scarf", "V07", 0.25f, true),
            };
            var list = new List<S2Interactable>();
            foreach (var m in map)
            {
                var t = Find(ap, m.obj); if (t == null) continue;
                if (m.obj == "Int_Calendar") { var bc = Need<BoxCollider>(t.gameObject); }
                else MakeGrab(t, 0.4f, m.kinematic);
                var si = Need<S2Interactable>(t.gameObject); si.lineId = m.line; si.radius = m.radius;
                list.Add(si);
            }
            return list;
        }

        // ------------------------------------------------------------------ lights
        static List<S2Flicker> Lights(out S2Flicker lamp, out S2Flicker candle)
        {
            var root = new GameObject("S2_Lights").transform;
            var buzz = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX_NeonBuzz.ogg");
            var store = new List<S2Flicker>();
            Color tube = new Color(0.86f, 0.93f, 1f);
            var lit = new[] { new Vector2(-5f, -2f), new Vector2(-11f, -2f), new Vector2(-2f, -4.5f), new Vector2(-8f, -7f), new Vector2(-5f, -9.5f) };
            foreach (var r in sm.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.StartsWith("SM_Fluo_")) continue;
                var f = Need<S2Flicker>(r.gameObject);
                f.mode = S2Flicker.Mode.Steady; f.glowRenderer = r; f.glowColor = tube * 4.5f;
                Vector3 c = r.bounds.center;
                foreach (var p in lit)
                    if (Mathf.Abs(c.x - p.x) < 0.3f && Mathf.Abs(c.z - p.y) < 0.3f)
                    {
                        bool overCasa = Mathf.Abs(p.x + 5f) < 0.1f && Mathf.Abs(p.y + 2f) < 0.1f;
                        var l = AddLight("Light_" + r.name, r.transform, c + Vector3.down * 0.25f, LightType.Point, tube, overCasa ? 2.8f : 2.6f, 9f,
                                         overCasa ? LightShadows.Soft : LightShadows.None);
                        f.targetLight = l;
                        if (overCasa)
                        {
                            f.mode = S2Flicker.Mode.Fluorescent; f.stutterEvery = 5f;
                            var a = Need<AudioSource>(r.gameObject);
                            a.clip = buzz; a.loop = true; a.playOnAwake = true; a.spatialBlend = 1f; a.volume = 0.3f;
                            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 0.5f; a.maxDistance = 7f; f.buzz = a;
                        }
                    }
                store.Add(f);
            }
            var fr = Find(sm, "SM_Fridge_Frame");
            if (fr != null) AddLight("Light_Fridges", root, new Vector3(-7f, 1.5f, -10.7f), LightType.Point, new Color(0.75f, 0.88f, 1f), 1.1f, 4.5f, LightShadows.None);

            // apartment: one warm lamp, a red memorial candle, cold street light through the rain
            lamp = null; candle = null;
            var shade = Find(ap, "AP_Lamp_Shade");
            if (shade != null)
            {
                lamp = Need<S2Flicker>(shade.gameObject); lamp.mode = S2Flicker.Mode.Steady;
                lamp.glowRenderer = shade.GetComponent<Renderer>(); lamp.glowColor = new Color(1f, 0.7f, 0.4f) * 2.2f;
                lamp.targetLight = AddLight("Light_Lamp", shade, shade.GetComponent<Renderer>().bounds.center + Vector3.down * 0.02f, LightType.Point,
                    new Color(1f, 0.66f, 0.36f), 1.8f, 5.5f, LightShadows.Soft);
            }
            var flame = Find(ap, "AP_CandleFlame");
            if (flame != null)
            {
                candle = Need<S2Flicker>(flame.gameObject); candle.mode = S2Flicker.Mode.Candle;
                candle.glowRenderer = flame.GetComponent<Renderer>(); candle.glowColor = new Color(1f, 0.55f, 0.15f) * 7f;
                candle.targetLight = AddLight("Light_Candle", flame, flame.GetComponent<Renderer>().bounds.center + Vector3.up * 0.03f, LightType.Point,
                    new Color(1f, 0.5f, 0.18f), 0.7f, 2.6f, LightShadows.Hard);
            }
            // soft fill so the calendar wall is not pitch black (the lamp is on the opposite wall)
            AddLight("Light_CalendarFill", root, new Vector3(-40.6f, 2.0f, -1.55f), LightType.Point, new Color(1f, 0.78f, 0.55f), 0.45f, 2.4f, LightShadows.None);
            var win = AddLight("Light_StreetThroughWindow", root, new Vector3(-42.75f, 2.7f, -5.8f), LightType.Spot, new Color(0.5f, 0.6f, 0.82f), 10f, 11f, LightShadows.Soft, Vector3.zero, 62f);
            win.transform.LookAt(new Vector3(-42.2f, 0.0f, -1.2f));
            return store;
        }

        // ------------------------------------------------------------------ outside: the rainy street
        static Material Simple(string name, Color c, float smooth, Color emit = default)
        {
            var m = MakeMat("S2_" + name, c);
            m.SetFloat("_Smoothness", smooth);
            if (emit != default) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit); }
            EditorUtility.SetDirty(m); return m;
        }

        static GameObject Block(string name, Transform parent, Vector3 center, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(parent, false);
            g.transform.position = center; g.transform.localScale = size;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.GetComponent<Renderer>().sharedMaterial = m; return g;
        }

        static void Outside()
        {
            var root = new GameObject("S2_Outside").transform;
            var wet = Simple("WetAsphalt", new Color(0.05f, 0.05f, 0.055f), 0.88f);
            var walk = Simple("WetSidewalk", new Color(0.16f, 0.16f, 0.17f), 0.78f);
            var facade = Simple("Facade", new Color(0.09f, 0.085f, 0.08f), 0.3f);
            var warm = Simple("WindowWarm", Color.black, 0.5f, new Color(1f, 0.72f, 0.4f) * 1.6f);
            var cold = Simple("WindowCold", Color.black, 0.5f, new Color(0.6f, 0.75f, 1f) * 1.2f);
            var sodium = Simple("LampGlow", Color.black, 0.5f, new Color(1f, 0.6f, 0.28f) * 6f);
            var night = Simple("NightBackdrop", new Color(0.01f, 0.014f, 0.025f), 0f);

            // in front of the supermarket (Unity +Z)
            Block("Sidewalk", root, new Vector3(-7f, -0.05f, 1.8f), new Vector3(32f, 0.1f, 3.4f), walk);
            Block("Road", root, new Vector3(-7f, -0.12f, 7f), new Vector3(32f, 0.1f, 7f), wet);
            Block("SidewalkFar", root, new Vector3(-7f, -0.05f, 11.4f), new Vector3(32f, 0.1f, 2f), walk);
            var rnd = new System.Random(5);
            float x = -24f;
            int k = 0;
            while (x < 10f)
            {
                float w = 5f + (float)rnd.NextDouble() * 4f, h = 8f + (float)rnd.NextDouble() * 9f;
                Block("Building_" + k, root, new Vector3(x + w / 2f, h / 2f, 14.5f), new Vector3(w - 0.2f, h, 4f), facade);
                for (float wy = 1.5f; wy < h - 1f; wy += 3f)
                    for (float wx = x + 0.8f; wx < x + w - 0.8f; wx += 1.6f)
                        if (rnd.NextDouble() < 0.38f) Block("Win", root, new Vector3(wx, wy, 12.48f), new Vector3(0.9f, 1.2f, 0.02f), rnd.NextDouble() < 0.75 ? warm : cold);
                x += w; k++;
            }
            for (int i = 0; i < 2; i++)
            {
                float lx = -16f + i * 12f;
                Block("LampPole_" + i, root, new Vector3(lx, 3f, 3.0f), new Vector3(0.12f, 6f, 0.12f), facade);
                Block("LampHead_" + i, root, new Vector3(lx, 6f, 3.3f), new Vector3(0.5f, 0.12f, 0.7f), sodium);
                AddLight("Light_StreetLamp_" + i, root, new Vector3(lx, 5.7f, 3.4f), LightType.Point, new Color(1f, 0.62f, 0.3f), 2.4f, 9f, LightShadows.None);
            }
            Rain("Rain_Street", root, new Vector3(-7f, 8f, 5.5f), new Vector3(30f, 0.5f, 10f), 2600);

            // behind Elena's window (Unity -Z of the apartment)
            Block("Apt_Backdrop", root, new Vector3(-42f, 5f, -22f), new Vector3(60f, 30f, 0.2f), night);
            float bx = -52f; int j = 0;
            while (bx < -32f)
            {
                float w = 6f + (float)rnd.NextDouble() * 3f, h = 10f + (float)rnd.NextDouble() * 10f;
                Block("Apt_Building_" + j, root, new Vector3(bx + w / 2f, h / 2f - 6f, -16f), new Vector3(w - 0.3f, h, 3f), facade);
                for (float wy = -4f; wy < h - 7f; wy += 3f)
                    for (float wx = bx + 0.8f; wx < bx + w - 0.8f; wx += 1.6f)
                        if (rnd.NextDouble() < 0.22f) Block("Win", root, new Vector3(wx, wy, -14.48f), new Vector3(0.9f, 1.2f, 0.02f), warm);
                bx += w; j++;
            }
            Block("Apt_StreetLampHead", root, new Vector3(-43.5f, 3.6f, -7.5f), new Vector3(0.5f, 0.12f, 0.6f), sodium);
            Rain("Rain_Window", root, new Vector3(-42.5f, 5f, -6.5f), new Vector3(8f, 0.5f, 4.5f), 900);
        }

        static void Rain(string name, Transform parent, Vector3 pos, Vector3 box, int rate)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
            var ps = g.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = 1.1f; main.startSpeed = 9f; main.startSize = 0.012f;
            main.startColor = new Color(0.72f, 0.78f, 0.86f, 0.32f); main.maxParticles = 6000; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box; sh.rotation = new Vector3(90f, 0f, 0f);
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.035f; r.lengthScale = 1f;
            string mp = MatDir + "/S2_RainDrop.mat";
            var rm = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (rm == null) { rm = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(rm, mp); }
            rm.color = Color.white; r.sharedMaterial = rm;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ texts in the world
        static TextMeshPro WorldText(string name, string text, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, Color c, TextAlignmentOptions align, float maxFont)
        {
            var t = TextFactory.Create(name, text, parent, pos, rot, size, c, align, true, maxFont);
            if (font != null) t.font = font;
            if (parent != null) t.transform.SetParent(parent, true);
            return t;
        }

        static void Texts()
        {
            var root = new GameObject("S2_Texts").transform;
            // store name on the back wall band
            WorldText("Sign_StoreName", "<b>MINIMARKET LA COLȚ</b>   ·   deschis 7–22", root, new Vector3(-7f, 2.6f, -11.96f), Quaternion.Euler(0, 180, 0),
                new Vector2(6f, 0.32f), new Color(0.95f, 0.97f, 0.95f), TextAlignmentOptions.Center, 10f);
            // a few price tags
            WorldText("Sign_Bread", "PÂINE PROASPĂTĂ\n<size=70%>feliată · 4,50 lei</size>", root, new Vector3(-0.62f, 1.72f, -3f), Quaternion.Euler(0, 90, 0),
                new Vector2(0.9f, 0.3f), new Color(0.2f, 0.12f, 0.05f), TextAlignmentOptions.Center, 4f);

            var tag = Find(ch, "CHR_Ioana_Tag");
            if (tag != null)
            {
                var b = tag.GetComponent<Renderer>().bounds;
                WorldText("Tag_Ioana", "<b>IOANA</b>", tag, new Vector3(b.min.x - 0.002f, b.center.y, b.center.z), Quaternion.Euler(0, 90, 0),
                    new Vector2(0.065f, 0.025f), new Color(0.1f, 0.35f, 0.18f), TextAlignmentOptions.Center, 0.3f);
            }
            var cal = Find(ap, "Int_Calendar");
            if (cal != null)
            {
                var b = cal.GetComponent<Renderer>().bounds;
                var rot = Quaternion.Euler(0, 90, 0); // readable from inside the room (-X)
                WorldText("Calendar_Month", "<b>DECEMBRIE</b>", cal, new Vector3(b.min.x - 0.004f, b.max.y - 0.04f, b.center.z), rot,
                    new Vector2(0.28f, 0.06f), Color.white, TextAlignmentOptions.Center, 2f);
                WorldText("Calendar_Week",
                    "Luni — pâine\nMarți — pâine\n<color=#a01010><b><u>Miercuri — Pâine,\nvorbit cu Ioana</u></b></color>\nJoi —\nVineri —\nSâmbătă —\nDuminică — prăjitura",
                    cal, new Vector3(b.min.x - 0.004f, b.center.y - 0.04f, b.center.z), rot, new Vector2(0.28f, 0.34f), new Color(0.12f, 0.1f, 0.1f), TextAlignmentOptions.TopLeft, 1.2f);
            }
            var rec = Find(ap, "Int_Recipe");
            if (rec != null)
            {
                var b = rec.GetComponent<Renderer>().bounds;
                WorldText("Recipe_Text", "<b>Prăjitură cu nucă</b>\n<size=75%>(pentru doi)</size>\n250 g nucă\n3 ouă, zahăr, făină\ncoajă de lămâie — <i>multă!</i>",
                    rec, new Vector3(b.center.x, b.max.y + 0.0015f, b.center.z), Quaternion.Euler(90, 168, 0), new Vector2(0.09f, 0.13f),
                    new Color(0.15f, 0.12f, 0.25f), TextAlignmentOptions.TopLeft, 0.6f);
            }
            var am = Find(ap, "AP_AnsweringMachine");
            if (am != null)
            {
                var b = am.GetComponent<Renderer>().bounds;
                WorldText("Answering_LCD", "0 mesaje noi", am, new Vector3(b.center.x, b.max.y + 0.002f, b.center.z), Quaternion.Euler(90, 188, 0),
                    new Vector2(0.09f, 0.03f), new Color(1f, 0.25f, 0.15f), TextAlignmentOptions.Center, 0.5f);
            }
        }

        // ------------------------------------------------------------------ markers + wiring
        static Dictionary<string, Transform> Markers()
        {
            var root = new GameObject("S2_Markers").transform;
            var d = new Dictionary<string, Transform>();
            void M(string n, Vector3 p, float yaw = 0f) { d[n] = Child(n, root, p, new Vector3(0, yaw, 0)).transform; }
            M("StoreSpawn", new Vector3(-12f, 0f, -1.6f), 180f);
            M("QueueSpot", new Vector3(-5.45f, 0f, -3.05f));
            M("ApartmentSpawn", new Vector3(-40.85f, 0f, -0.55f), 180f);
            M("ReflectionAnchor", new Vector3(-42.1f, 1.55f, -2.0f));
            M("WindowText", new Vector3(-42.75f, 1.6f, -3.985f), 180f);
            M("ElenaExit_0", new Vector3(-5.45f, 0f, -0.45f));
            M("ElenaExit_1", new Vector3(-11.4f, 0f, -0.45f));
            M("ElenaExit_2", new Vector3(-12f, 0f, 1.6f));
            M("ManStart", new Vector3(-4.0f, 0f, -5.6f));
            M("ManQueue", new Vector3(-5.45f, 0f, -4.45f));
            return d;
        }

        static void Environment()
        {
            // the MR template's passthrough "Environment" room (white, unlit) sits right inside the shop: off in this scene
            var mrEnv = Root("Environment"); if (mrEnv != null) mrEnv.SetActive(false);
            var lighting = Root("Lighting");
            if (lighting != null) { var dl = lighting.transform.Find("Directional Light"); if (dl != null) dl.gameObject.SetActive(false); }
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.4f, 0.42f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.045f); RenderSettings.fogStartDistance = 16f; RenderSettings.fogEndDistance = 48f;

            var probes = new GameObject("S2_ReflectionProbes"); probes.transform.SetParent(Root("S2_Lights").transform, false);
            void Probe(string n, Vector3 c, Vector3 size)
            {
                var g = Child(n, probes.transform, c, Vector3.zero);
                var p = g.AddComponent<ReflectionProbe>(); p.mode = ReflectionProbeMode.Realtime; p.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                p.size = size; p.boxProjection = true; p.resolution = 128; p.intensity = 1f;
            }
            Probe("Probe_Store", new Vector3(-7f, 1.6f, -6f), new Vector3(14.4f, 3.4f, 12.4f));
            Probe("Probe_Apartment", new Vector3(-42.25f, 1.35f, -2f), new Vector3(4.6f, 2.8f, 4.2f));
        }

        static void Wire(List<XRGrabInteractable> grab, List<S2Interactable> mem, List<S2Flicker> storeLights, S2Flicker lamp, S2Flicker candle, Dictionary<string, Transform> mk)
        {
            var go = new GameObject("Scenario2");
            var c = go.AddComponent<Scenario2Controller>();
            c.storeSpawn = mk["StoreSpawn"]; c.queueSpot = mk["QueueSpot"]; c.apartmentSpawn = mk["ApartmentSpawn"];
            c.reflectionAnchor = mk["ReflectionAnchor"]; c.windowTextAnchor = mk["WindowText"];
            c.elenaExitPath = new[] { mk["ElenaExit_0"], mk["ElenaExit_1"], mk["ElenaExit_2"] };
            c.manStart = mk["ManStart"]; c.manQueue = mk["ManQueue"];
            c.doorL = Find(sm, "SM_Door_L"); c.doorR = Find(sm, "SM_Door_R");
            c.elena = Find(ch, "CHR_Elena")?.GetComponent<S2Npc>();
            c.ioana = Find(ch, "CHR_Ioana")?.GetComponent<S2Npc>();
            c.man = Find(ch, "CHR_Man")?.GetComponent<S2Npc>();
            c.coin = Find(sm, "Grab_Coin"); c.elenaBread = Find(sm, "SM_Elena_Bread"); c.basket = Find(sm, "Grab_Basket");
            c.products = grab.ToArray(); c.memories = mem.ToArray(); c.storeLights = storeLights.ToArray();
            c.lamp = lamp; c.candle = candle;
            c.wallClock = Find(ap, "AP_WallClock"); c.fridges = Find(sm, "SM_Fridge_Frame");
            c.font = font;
            c.rainLoop = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Amb_RainyNightCity.ogg");
            c.stringsMusic = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Music_DramaticStrings.ogg");
            if (c.elena != null) c.elena.age = 1f;
            c.hudPanelMaterial = HudPanelMaterial();
            // glowing disc in the Casa 1 lane: "stand here"
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder); disc.name = "S2_QueueMarker";
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(mk["QueueSpot"], false); disc.transform.localPosition = new Vector3(0f, 0.006f, 0f);
            disc.transform.localScale = new Vector3(0.9f, 0.004f, 0.9f);
            var dm = MakeMat("S2_QueueMarker", new Color(0.05f, 0.25f, 0.1f));
            dm.EnableKeyword("_EMISSION"); dm.SetColor("_EmissionColor", new Color(0.2f, 1f, 0.4f) * 1.4f); dm.SetFloat("_Smoothness", 0f);
            disc.GetComponent<Renderer>().sharedMaterial = dm; disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            disc.SetActive(false);
            c.queueMarker = disc.transform;
            c.hudTextMaterial = HudTextMaterial();
        }

        static Material HudPanelMaterial()
        {
            string p = MatDir + "/S2_HUD_Panel.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Hidden/Internal-Colored")); AssetDatabase.CreateAsset(m, p); }
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_Cull", 0); m.SetInt("_ZWrite", 0); m.SetInt("_ZTest", (int)CompareFunction.Always);
            m.renderQueue = 4050; EditorUtility.SetDirty(m); return m;
        }

        static Material HudTextMaterial()
        {
            var overlay = Shader.Find("TextMeshPro/Distance Field Overlay");
            var src = font != null ? font.material : TMP_Settings.defaultFontAsset != null ? TMP_Settings.defaultFontAsset.material : null;
            if (overlay == null || src == null) return null;
            string p = MatDir + "/S2_HUD_Text.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
            m.CopyPropertiesFromMaterial(src); m.shader = overlay; m.renderQueue = 4060;
            EditorUtility.SetDirty(m); return m;
        }

        static void AddToBuild()
        {
            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == ScenePath)) { list.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = list.ToArray(); }
        }
    }
}
