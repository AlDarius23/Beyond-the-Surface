using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BeyondTheSurface.EditorTools
{
    /// <summary>
    /// Pressing Play always starts the game in Camera Oglinzii (Scenario0), whatever scene is open in the editor,
    /// so the clipboard names (father, mother, neighbour, friend) reach the hospital, the shop and the old lady.
    /// Beyond The Surface > Play From Camera Oglinzii turns it off to test one scene on its own.
    /// </summary>
    [InitializeOnLoad]
    public static class BtsPlayFromRoom
    {
        const string Menu = "Beyond The Surface/Play From Camera Oglinzii";
        const string Pref = "BTS_PlayFromRoom";
        const string Room = "Assets/Scenes/Scenario0.unity";

        static BtsPlayFromRoom()
        {
            EditorApplication.delayCall += Apply;
            // set again right before Play, in case the editor started before the scene asset was ready
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) Apply(); };
        }

        static bool On { get { return EditorPrefs.GetBool(Pref, true); } }

        static void Apply()
        {
            var scene = On ? AssetDatabase.LoadAssetAtPath<SceneAsset>(Room) : null;
            EditorSceneManager.playModeStartScene = scene;
            UnityEditor.Menu.SetChecked(Menu, On);
        }

        [MenuItem(Menu)]
        static void Toggle()
        {
            EditorPrefs.SetBool(Pref, !On);
            Apply();
            Debug.Log("[BTS] Play starts in " + (On ? "Camera Oglinzii" : "the open scene"));
        }
    }
}
