using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace BeyondTheSurface
{
    /// <summary>
    /// The graphics pass for every scene, applied as soon as a scene loads (before any Start):
    /// - gives each opaque Lit material a surface (tiles, wood, plaster, concrete, wet asphalt, fabric, metal...)
    ///   from Resources/BTSLook: a seamless albedo, normal and smoothness map, tiled in metres,
    /// - gives runtime-made meshes (cubes, signs, props) box UVs in metres so those textures sit right,
    /// - lays a base look (tonemapping, bloom, grading, a little grain) under each scenario's own volume,
    /// - softer, higher resolution shadows on the lights that cast them.
    /// Materials in the project are never changed on disk: asset materials are cloned, runtime ones edited in place.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class BtsLook : MonoBehaviour
    {
        public static bool Enabled = true;

        class Family
        {
            public string tex; public float tile, bump, metallic;
            public Family(string tex, float tile, float bump = 1f, float metallic = 0f) { this.tex = tex; this.tile = tile; this.bump = bump; this.metallic = metallic; }
        }

        // first match wins: (keywords in "material|object" lower case) -> surface
        static readonly (string[] keys, Family fam)[] Rules =
        {
            (new[] { "wetasphalt", "asphalt", "road", "street_ground" }, new Family("asphalt", 3f, 1f)),
            (new[] { "sidewalk", "pavement", "curb", "kerb" }, new Family("concrete", 2f, 1f)),
            (new[] { "rr_floor" }, new Family("marble", 3f, 1f)),
            (new[] { "sm_floor", "hosp_floor" }, new Family("floor_tiles", 1.2f, 0.8f)),
            (new[] { "walltile", "tile" }, new Family("wall_tiles", 1.2f, 0.8f)),
            (new[] { "parquet" }, new Family("parquet", 1.6f, 1f)),
            (new[] { "wallpaper" }, new Family("wallpaper", 1.1f, 1f)),
            (new[] { "facade", "street_buildings", "building", "concrete" }, new Family("concrete", 3f, 1f)),
            (new[] { "velvet", "armchair", "rug", "carpet", "blanket", "curtain", "sheet", "coat", "jeans", "jacket", "uniform",
                     "dress", "gown", "scarf", "lace", "cloth", "stocking", "sofa", "mattress" }, new Family("fabric", 0.22f, 0.7f)),
            (new[] { "leather", "purse", "bag", "shoe", "watch_band", "tire" }, new Family("leather", 0.35f, 0.8f)),
            (new[] { "wood", "crate", "door", "trim", "table", "bookshelf", "chair", "walnut" }, new Family("wood", 1f, 1f)),
            (new[] { "shelfmetal", "metal", "radiator", "fridgebody", "bedframe", "gold", "sm_frame", "watch_case", "bumper", "amb_grey" }, new Family("metal", 0.7f, 0.6f, 0.8f)),
            (new[] { "paper", "chart", "recipe" }, new Family("paper", 0.35f, 0.6f)),
            (new[] { "wall", "ceiling", "plaster", "skirting" }, new Family("plaster", 2f, 1f)),
        };
        static readonly Family Generic = new Family("generic", 1.2f, 0.6f);
        // things that must stay exactly as they are
        static readonly string[] Skip =
        {
            "glass", "screen", "sign", "glow", "fluo", "flame", "light", "neon", "window", "text", "eye", "lips", "hair", "skin",
            "mirror", "coin", "hud", "marker", "backdrop", "strip", "skyring", "controller", "lefthand", "righthand", "lcd", "ekg", "ivbag", "apple",
            "milk", "bread", "_led", "lamp", "bulb", "prod_", "font", "tmp", "water", "rain", "puddle", "shade", "candle",
        };

        static readonly Dictionary<string, Texture2D[]> texCache = new Dictionary<string, Texture2D[]>();
        readonly Dictionary<(Material, Family), Material> clones = new Dictionary<(Material, Family), Material>();
        readonly HashSet<Material> done = new HashSet<Material>();
        readonly Dictionary<(Mesh, Vector3Int), Mesh> uvMeshes = new Dictionary<(Mesh, Vector3Int), Mesh>();
        readonly HashSet<Renderer> seen = new HashSet<Renderer>();
        readonly HashSet<Material> atLoad = new HashSet<Material>();

        // a material that lives in the project (or in the scene file) is cloned; one a script made at runtime is edited in place
        bool IsAsset(Material m)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.IsPersistent(m);
#else
            return atLoad.Contains(m);
#endif
        }

        // ---------------------------------------------------------------- bootstrap
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded; }

        // the first scene of a play session does not always raise sceneLoaded: catch it here (still before any Start)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void First() { OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single); }

        static void OnLoaded(Scene s, LoadSceneMode mode)
        {
            if (!Enabled || mode != LoadSceneMode.Single) return;
            foreach (var r in s.GetRootGameObjects()) if (r.name == "BTS_Look") return;     // already done for this scene
            var go = new GameObject("BTS_Look");
            SceneManager.MoveGameObjectToScene(go, s);
            go.AddComponent<BtsLook>().Apply(s);
        }

        void Apply(Scene s)
        {
            Upgrade(true);
            Shadows();
            BaseVolume(s.name);
            StartCoroutine(Late());
        }

        // objects that the scenarios build in Start (street props, neon, traffic) get the same treatment
        IEnumerator Late()
        {
            yield return null; yield return null;
            Upgrade(false); Shadows();
            yield return new WaitForSeconds(2f);
            Upgrade(false); Shadows();
            yield return new WaitForSeconds(6f);
            Upgrade(false);
        }

        // ---------------------------------------------------------------- materials
        static Texture2D[] Tex(string fam)
        {
            if (texCache.TryGetValue(fam, out var t)) return t;
            t = new[]
            {
                Resources.Load<Texture2D>("BTSLook/" + fam + "_albedo"),
                Resources.Load<Texture2D>("BTSLook/" + fam + "_normal"),
                Resources.Load<Texture2D>("BTSLook/" + fam + "_mask"),
            };
            if (t[0] == null) Debug.LogWarning("[BTS Look] missing textures for " + fam);
            texCache[fam] = t; return t;
        }

        static Family Classify(Material m, Renderer r)
        {
            string key = (m.name + "|" + r.name + "|" + (r.transform.parent != null ? r.transform.parent.name : "")).ToLowerInvariant();
            foreach (var s in Skip) if (key.Contains(s)) return null;
            foreach (var rule in Rules) foreach (var k in rule.keys) if (key.Contains(k)) return rule.fam;
            return Generic;
        }

        static bool Eligible(Material m)
        {
            if (m == null || m.shader == null || m.shader.name != "Universal Render Pipeline/Lit") return false;
            if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) return false;              // transparent
            if (m.GetTexture("_BaseMap") != null) return false;                                        // has its own texture
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor"))
            {
                var e = m.GetColor("_EmissionColor");
                if (e.maxColorComponent > 0.25f) return false;                                         // lights, screens, glows
            }
            return true;
        }

        void Dress(Material m, Family f)
        {
            var t = Tex(f.tex);
            if (t[0] == null) return;
            m.SetTexture("_BaseMap", t[0]);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t[0]);
            var c = m.GetColor("_BaseColor");
            const float lift = 1.12f;                                                                // the maps average ~0.88 grey
            m.SetColor("_BaseColor", new Color(Mathf.Min(1f, c.r * lift), Mathf.Min(1f, c.g * lift), Mathf.Min(1f, c.b * lift), c.a));
            var st = new Vector4(1f / f.tile, 1f / f.tile, 0f, 0f);
            m.SetVector("_BaseMap_ST", st);
            if (m.HasProperty("_MainTex_ST")) m.SetVector("_MainTex_ST", st);
            if (t[1] != null) { m.SetTexture("_BumpMap", t[1]); m.SetFloat("_BumpScale", f.bump); m.EnableKeyword("_NORMALMAP"); }
            if (t[2] != null)
            {
                // with a mask the smoothness slider becomes a multiplier of the map: keep the original look on average
                float s = m.GetFloat("_Smoothness");
                m.SetTexture("_MetallicGlossMap", t[2]);
                m.SetFloat("_Smoothness", Mathf.Clamp01(s / 0.8f));
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                if (f.metallic <= 0f && m.GetFloat("_Metallic") > 0.5f) { m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", null); }
            }
            done.Add(m);
        }

        void Upgrade(bool first)
        {
            int n = 0, meshes = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!first && seen.Contains(r)) continue;
                seen.Add(r);
                if (first) foreach (var lm in r.sharedMaterials) if (lm != null) atLoad.Add(lm);
                if (r.GetComponent<TMPro.TextMeshPro>() != null) continue;
                var mats = r.sharedMaterials;
                bool changed = false, textured = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (done.Contains(m)) { textured = true; continue; }
                    if (!Eligible(m)) continue;
                    var fam = Classify(m, r);
                    if (fam == null) continue;
                    if (clones.TryGetValue((m, fam), out var cl)) { mats[i] = cl; changed = true; textured = true; continue; }
                    if (IsAsset(m))
                    {
                        // shared or saved: work on a copy per surface (one grey material can be both a road and a wall)
                        var c = new Material(m) { name = m.name + " (BTS " + fam.tex + ")" };
                        Dress(c, fam); clones[(m, fam)] = c; mats[i] = c; changed = true;
                    }
                    else Dress(m, fam);                                                                // made at runtime: in place, so its owner keeps its reference
                    textured = true; n++;
                }
                if (changed) r.sharedMaterials = mats;
                if (textured && BoxUV(r)) meshes++;
            }
            if (n > 0 || meshes > 0) Debug.Log("[BTS Look] " + SceneManager.GetActiveScene().name + ": " + n + " materials dressed, " + meshes + " meshes given UVs");
        }

        // meshes from the BTS models already carry metre UVs (see BtsModelPostprocessor); others get them here
        bool BoxUV(Renderer r)
        {
            if (r.isPartOfStaticBatch) return false;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;
            var src = mf.sharedMesh;
            if (src.name.EndsWith("_btsuv") || !src.isReadable || src.vertexCount > 60000) return false;
            Vector3 sc = r.transform.lossyScale;
            var key = (src, new Vector3Int(Mathf.RoundToInt(sc.x * 100), Mathf.RoundToInt(sc.y * 100), Mathf.RoundToInt(sc.z * 100)));
            if (!uvMeshes.TryGetValue(key, out var m))
            {
                m = BoxProject(src, sc);
                uvMeshes[key] = m;
            }
            mf.sharedMesh = m;
            return true;
        }

        /// <summary>Box projection in metres: every triangle takes the plane its normal faces most; corners are split where planes meet.</summary>
        public static Mesh BoxProject(Mesh src, Vector3 scale, Mesh into = null)
        {
            var v = src.vertices; var nrm = src.normals; var col = src.colors;
            bool hasN = nrm != null && nrm.Length == v.Length, hasC = col != null && col.Length == v.Length;
            var nv = new List<Vector3>(v.Length); var nn = new List<Vector3>(v.Length); var nc = new List<Color>(); var uv = new List<Vector2>(v.Length);
            var map = new Dictionary<int, int>();
            var subs = new List<int[]>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                if (src.GetTopology(s) != MeshTopology.Triangles) { subs.Add(src.GetIndices(s)); continue; }
                var tri = src.GetTriangles(s); var outTri = new int[tri.Length];
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    Vector3 a = Vector3.Scale(v[tri[i]], scale), b = Vector3.Scale(v[tri[i + 1]], scale), c = Vector3.Scale(v[tri[i + 2]], scale);
                    Vector3 fn = Vector3.Cross(b - a, c - a);
                    float ax = Mathf.Abs(fn.x), ay = Mathf.Abs(fn.y), az = Mathf.Abs(fn.z);
                    int axis = ax >= ay && ax >= az ? 0 : ay >= az ? 1 : 2;
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = tri[i + k], key = vi * 3 + axis;
                        if (!map.TryGetValue(key, out int ni))
                        {
                            ni = nv.Count; map[key] = ni;
                            Vector3 p = Vector3.Scale(v[vi], scale);
                            nv.Add(v[vi]); if (hasN) nn.Add(nrm[vi]); if (hasC) nc.Add(col[vi]);
                            uv.Add(axis == 0 ? new Vector2(p.z, p.y) : axis == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                        }
                        outTri[i + k] = ni;
                    }
                }
                subs.Add(outTri);
            }
            var topos = new MeshTopology[src.subMeshCount];
            for (int s = 0; s < topos.Length; s++) topos[s] = src.GetTopology(s);
            string name = src.name.EndsWith("_btsuv") ? src.name : src.name + "_btsuv";
            var m = into != null ? into : new Mesh();
            m.Clear(); m.name = name;
            m.indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(nv); if (hasN) m.SetNormals(nn); if (hasC) m.SetColors(nc); m.SetUVs(0, uv);
            m.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++)
            {
                var topo = topos[s];
                if (topo == MeshTopology.Triangles) m.SetTriangles(subs[s], s, false);
                else m.SetIndices(subs[s], topo, s, false);
            }
            if (!hasN) m.RecalculateNormals();
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        // ---------------------------------------------------------------- light
        void Shadows()
        {
            var all = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int points = 0;
            foreach (var l in all) if (l.shadows != LightShadows.None && l.type == LightType.Point) points++;
            foreach (var l in all)
            {
                if (l.shadows == LightShadows.None) continue;
                l.shadows = LightShadows.Soft;
                l.shadowStrength = Mathf.Max(l.shadowStrength, 0.85f);
                var ad = l.GetComponent<UniversalAdditionalLightData>();
                if (ad == null) ad = l.gameObject.AddComponent<UniversalAdditionalLightData>();
                // URP shadow tier (0 low, 1 medium, 2 high). A point light needs six maps: keep them small when there are many
                if (l.type != LightType.Directional)
                    ad.additionalLightsShadowResolutionTier = l.type != LightType.Point ? 2 : points <= 2 ? 1 : 0;
                ad.softShadowQuality = SoftShadowQuality.High;
            }
        }

        // ---------------------------------------------------------------- the base look under each scenario's own volume
        void BaseVolume(string scene)
        {
            var go = new GameObject("BTS_LookVolume"); go.transform.SetParent(transform, false);
            var v = go.AddComponent<Volume>(); v.isGlobal = true; v.priority = -10f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = p.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(1.05f); bloom.intensity.Override(0.55f); bloom.scatter.Override(0.68f);
            bloom.highQualityFiltering.Override(true);
            var ca = p.Add<ColorAdjustments>(true); ca.contrast.Override(10f); ca.postExposure.Override(0.15f);
            var smh = p.Add<ShadowsMidtonesHighlights>(true);
            var wb = p.Add<WhiteBalance>(true);
            var grain = p.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.12f); grain.response.Override(0.85f);
            var lgg = p.Add<LiftGammaGain>(true);
            switch (scene)
            {
                case "SampleScene":   // rainy neon night: cold shadows, warm lamps
                    smh.shadows.Override(new Vector4(0.92f, 0.98f, 1.1f, -0.02f)); smh.highlights.Override(new Vector4(1.06f, 1.0f, 0.94f, 0f));
                    wb.temperature.Override(-6f); ca.saturation.Override(8f);
                    break;
                case "Scenario2":     // fluorescent shop and a lamp-lit flat
                    smh.shadows.Override(new Vector4(0.96f, 1f, 1.06f, -0.03f)); smh.highlights.Override(new Vector4(1.04f, 1f, 0.95f, 0f));
                    wb.temperature.Override(4f); wb.tint.Override(2f);
                    break;
                default:              // the mirror room: deep blacks, warm gold
                    smh.shadows.Override(new Vector4(0.95f, 0.97f, 1.05f, -0.04f)); smh.highlights.Override(new Vector4(1.05f, 1f, 0.92f, 0f));
                    lgg.lift.Override(new Vector4(1f, 1f, 1f, -0.02f));
                    break;
            }
            v.profile = p;
        }
    }
}
