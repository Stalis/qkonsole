using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stalis.QKonsole.Editor
{
    public static class QKonsoleMenu
    {
        private const string UxmlPath = "Packages/com.stalis.qkonsole/Runtime/UI/QKonsole.uxml";

        [MenuItem("GameObject/UI/QKonsole", false, 2000)]
        public static void CreateQKonsole(MenuCommand menuCommand)
        {
            var go = new GameObject("QKonsole");
            GameObjectUtility.SetParentAndAlign(go, menuCommand?.context as GameObject);

            var panelRenderer = go.AddComponent<PanelRenderer>();
            go.AddComponent<QKonsoleController>();

            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (uxml != null)
                panelRenderer.visualTreeAsset = uxml;
            else
                Debug.LogWarning($"[QKonsole] Could not load UXML at '{UxmlPath}'.");

            string[] panelSettingsGuids = AssetDatabase.FindAssets("t:PanelSettings");
            if (panelSettingsGuids.Length > 0)
            {
                string settingsPath = AssetDatabase.GUIDToAssetPath(panelSettingsGuids[0]);
                panelRenderer.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(settingsPath);
            }
            else
            {
                Debug.LogWarning("[QKonsole] No PanelSettings asset found in project. Create one via Assets > Create > UI Toolkit > Panel Settings Asset and assign it to PanelRenderer.");
            }

            Undo.RegisterCreatedObjectUndo(go, "Create QKonsole");
            Selection.activeGameObject = go;
        }
    }
}
