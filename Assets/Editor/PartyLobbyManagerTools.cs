using UnityEditor;
using UnityEngine;

public static class PartyLobbyManagerTools
{
    [MenuItem("Tools/Party Lobby/Setup Selected UI Parent")]
    private static void SetupSelectedUIParent()
    {
        PartyLobbyManager manager = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInChildren<PartyLobbyManager>(true)
            : Object.FindObjectOfType<PartyLobbyManager>();

        if (manager == null)
        {
            Debug.LogWarning("Select a GameObject with PartyLobbyManager or inside your party UI first.");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(manager.gameObject, "Setup Selected Party UI Parent");

        SerializedObject so = new SerializedObject(manager);
        SerializedProperty uiRootProp = so.FindProperty("uiRoot");
        if (uiRootProp != null && Selection.activeTransform != null && Selection.activeTransform != manager.transform)
        {
            uiRootProp.objectReferenceValue = Selection.activeTransform;
            so.ApplyModifiedProperties();
        }

        manager.SetupFromYourStyleEditorOrRuntime();
        EditorUtility.SetDirty(manager);
        Debug.Log($"Sampled style and set up Party Lobby + Friends List inside '{manager.gameObject.name}'.", manager);
    }
}