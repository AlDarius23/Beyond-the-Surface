using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BeyondTheSurface.EditorTools
{
    /// <summary>
    /// Import rules for the graphics pass:
    /// - the Blender exports, the street .obj files and the hospital/ambulance models get box-projected UVs in metres
    ///   (they came without usable UVs), so the BTSLook surface textures tile at real-world size,
    /// - the BTSLook textures import as albedo (sRGB), normal map, and linear mask.
    /// </summary>
    public class BtsModelPostprocessor : AssetPostprocessor
    {
        static readonly string[] Prefixes =
        {
            "Assets/Models/Scenario0/", "Assets/Models/Scenario2/", "Assets/street_",
            "Assets/Generated/Imported/Hospital_ER", "Assets/Generated/Imported/Ambulance",
        };

        public override uint GetVersion() { return 5; }

        public static bool Wanted(string path) { return Prefixes.Any(p => path.StartsWith(p)); }

        // the meshes have to stay readable while their UVs are rewritten (and for the runtime pass)
        void OnPreprocessModel()
        {
            if (!Wanted(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.isReadable = true;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!Wanted(assetPath)) return;
            int n = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || mesh.name.EndsWith("_btsuv")) continue;
                // these exports keep their geometry in metres (node scale 1 in the scenes)
                BtsLook.BoxProject(mesh, Vector3.one, mesh);
                n++;
            }
            if (n > 0) Debug.Log("[BTS] metre UVs for " + n + " meshes in " + assetPath);
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/BTSLook/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Repeat; ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8; ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.mipMapsPreserveCoverage = false;
            if (assetPath.EndsWith("_normal.png")) { ti.textureType = TextureImporterType.NormalMap; }
            else if (assetPath.EndsWith("_mask.png")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; }
            else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
        }
    }

    /// <summary>
    /// Beyond The Surface > Graphics > Apply High Quality
    /// A render pipeline set up for a PC driving the Quest through Link: SMAA (no MSAA, see below), soft high-resolution shadows in
    /// four cascades, SSAO, HDR grading, box-projected reflection probes. Assigned to every quality level.
    /// Also re-imports the models so they get their UVs.
    /// </summary>
    public static class BtsGraphics
    {
        const string Dir = "Assets/Settings/BTS";
        const string AssetPath = Dir + "/BTS_HighQuality.asset";
        const string RendererPath = Dir + "/BTS_HighQuality_Renderer.asset";

        [MenuItem("Beyond The Surface/Graphics/Apply High Quality")]
        public static string Apply()
        {
            var log = new System.Text.StringBuilder();
            var src = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Settings", "BTS");
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                if (src == null) return "no URP asset to start from";
                var srcRenderer = ((ScriptableRendererData[])typeof(UniversalRenderPipelineAsset)
                    .GetField("m_RendererDataList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(src))[0];
                AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(src), AssetPath);
                AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(srcRenderer), RendererPath);
                AssetDatabase.Refresh();
                asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            }
            var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);

            // ---- pipeline asset
            var so = new SerializedObject(asset);
            System.Action<string, object> Set = (name, val) =>
            {
                var p = so.FindProperty(name);
                if (p == null) { log.Append("(no " + name + ") "); return; }
                if (val is int) p.intValue = (int)val;                     // enums too: the underlying value (MSAA 4, shadow res 4096...)
                else if (val is float) p.floatValue = (float)val;
                else if (val is bool) p.boolValue = (bool)val;
                else if (val is Object) p.objectReferenceValue = (Object)val;
            };
            var list = so.FindProperty("m_RendererDataList"); list.arraySize = 1; list.GetArrayElementAtIndex(0).objectReferenceValue = rd;
            Set("m_DefaultRendererIndex", 0);
            Set("m_RequireDepthTexture", true);
            Set("m_SupportsHDR", true);
            Set("m_MSAA", 1);          // MSAA breaks the XR composition-layer pass (black headset): SMAA on the camera instead
            Set("m_RenderScale", 1f);
            Set("m_MainLightShadowmapResolution", 4096);
            Set("m_AdditionalLightsShadowmapResolution", 4096);
            Set("m_AdditionalLightShadowsSupported", true);
            Set("m_AdditionalLightsPerObjectLimit", 8);
            Set("m_AdditionalLightsShadowResolutionTierLow", 512);
            Set("m_AdditionalLightsShadowResolutionTierMedium", 1024);
            Set("m_AdditionalLightsShadowResolutionTierHigh", 2048);
            Set("m_ShadowDistance", 40f);
            Set("m_ShadowCascadeCount", 4);
            Set("m_SoftShadowsSupported", true);
            Set("m_ShadowDepthBias", 0.6f);
            Set("m_ShadowNormalBias", 0.6f);
            Set("m_ReflectionProbeBlending", true);
            Set("m_ReflectionProbeBoxProjection", true);
            Set("m_ColorGradingLutSize", 64);
            so.ApplyModifiedPropertiesWithoutUndo();
            // the HDR grading mode and the soft shadow quality are enums with names that moved between versions
            so.Update();
            var cg = so.FindProperty("m_ColorGradingMode"); if (cg != null) cg.intValue = 1;                       // HighDynamicRange
            var ssq = so.FindProperty("m_SoftShadowQuality"); if (ssq != null) ssq.intValue = 3;                   // High
            var pre = so.FindProperty("m_HDRColorBufferPrecision"); if (pre != null) pre.intValue = 1;             // 64 bits
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            // ---- renderer: SSAO
            var ssaoType = typeof(ScreenSpaceAmbientOcclusion);
            var feats = rd.rendererFeatures;
            var ssao = feats.FirstOrDefault(f => f != null && f.GetType() == ssaoType);
            if (ssao == null)
            {
                ssao = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                ssao.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssao, rd);
                var rso = new SerializedObject(rd);
                var fl = rso.FindProperty("m_RendererFeatures"); fl.arraySize++; fl.GetArrayElementAtIndex(fl.arraySize - 1).objectReferenceValue = ssao;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string g, out long id);
                var map = rso.FindProperty("m_RendererFeatureMap"); map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                rso.ApplyModifiedPropertiesWithoutUndo();
            }
            var sso = new SerializedObject(ssao);
            System.Action<string, object> SS = (name, val) =>
            {
                var p = sso.FindProperty("m_Settings." + name);
                if (p == null) { log.Append("(no ssao " + name + ") "); return; }
                if (val is float) p.floatValue = (float)val; else if (val is bool) p.boolValue = (bool)val;
                else p.intValue = (int)val;
            };
            SS("Intensity", 2.2f); SS("Radius", 0.3f); SS("DirectLightingStrength", 0.3f); SS("Falloff", 60f);
            SS("Downsample", false); SS("AfterOpaque", false);
            SS("Source", 1);          // depth + normals
            SS("NormalSamples", 1);   // medium
            SS("Samples", 1);         // medium
            SS("BlurQuality", 0);     // high
            sso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ssao); EditorUtility.SetDirty(rd);

            // ---- everywhere
            GraphicsSettings.defaultRenderPipeline = asset;
            var qs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var levels = qs.FindProperty("m_QualitySettings");
            for (int i = 0; i < levels.arraySize; i++)
            {
                var lv = levels.GetArrayElementAtIndex(i);
                var rp = lv.FindPropertyRelative("customRenderPipeline"); if (rp != null) rp.objectReferenceValue = asset;
                var an = lv.FindPropertyRelative("anisotropicTextures"); if (an != null) an.intValue = 2;          // forced on
                var lod = lv.FindPropertyRelative("lodBias"); if (lod != null) lod.floatValue = Mathf.Max(lod.floatValue, 2f);
                var rp2 = lv.FindPropertyRelative("realtimeReflectionProbes"); if (rp2 != null) rp2.boolValue = true;
            }
            qs.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            log.Append("pipeline=" + AssetPath + " msaa=" + asset.msaaSampleCount + " cascades=" + asset.shadowCascadeCount + " depth=" + asset.supportsCameraDepthTexture + " features=" + rd.rendererFeatures.Count);
            return log.ToString();
        }

        [MenuItem("Beyond The Surface/Graphics/Reimport Models (metre UVs)")]
        public static string ReimportModels()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!BtsModelPostprocessor.Wanted(p)) continue;
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate); n++;
            }
            return "reimported " + n;
        }
    }
}
