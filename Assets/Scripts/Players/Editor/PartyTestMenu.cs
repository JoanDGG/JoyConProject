using UnityEditor;
using UnityEngine;

/// <summary>Tools > Minigames > Create Party Test: a ready-to-play multiplayer test in the open scene.</summary>
internal static class PartyTestMenu
{
    [MenuItem("Tools/Minigames/Create Party Test")]
    private static void Create()
    {
        var root = new GameObject("Party Test");
        Undo.RegisterCreatedObjectUndo(root, "Create Party Test");
        root.AddComponent<PartyTestMinigame>(); // adds MinigamePlayers, MinigameCameraRig and MinigameStartMenu

        var players = new SerializedObject(root.GetComponent<MinigamePlayers>());
        players.FindProperty("controllers").enumValueIndex = (int)ControllerSetup.Single;
        players.FindProperty("minPlayers").intValue = 1;
        players.FindProperty("maxPlayers").intValue = 4;
        players.FindProperty("teams").intValue = 1;
        players.FindProperty("onePlayer").enumValueIndex = (int)CameraLayout.TurnBased;
        players.FindProperty("twoPlayers").enumValueIndex = (int)CameraLayout.SharedScreen;
        players.FindProperty("threePlayers").enumValueIndex = (int)CameraLayout.SplitScreen;
        players.FindProperty("fourOrMorePlayers").enumValueIndex = (int)CameraLayout.SplitScreen;
        players.ApplyModifiedPropertiesWithoutUndo();

        var menu = new SerializedObject(root.GetComponent<MinigameStartMenu>());
        menu.FindProperty("menuTitle").stringValue = "PARTY TEST";
        menu.FindProperty("requireGyroCalibration").boolValue = false;
        menu.FindProperty("howToPlayText").stringValue = "Mueve con el stick · A para impulsarte · Recoge monedas";
        menu.ApplyModifiedPropertiesWithoutUndo();

        // A camera looking down on the arena (the shared view keeps this angle).
        Camera camera = Camera.main;
        if (camera == null)
        {
            camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.gameObject.AddComponent<AudioListener>();
            Undo.RegisterCreatedObjectUndo(camera.gameObject, "Create Party Test");
        }
        else Undo.RecordObject(camera.transform, "Create Party Test");
        camera.transform.SetPositionAndRotation(new Vector3(0f, 14f, -14f), Quaternion.Euler(45f, 0f, 0f));

        Selection.activeGameObject = root;
        Debug.Log("Party Test created. Press Play, then press a button on each controller to join " +
                  "(Single controller: one player per controller). Change players, teams and camera layouts on MinigamePlayers.");
    }
}
