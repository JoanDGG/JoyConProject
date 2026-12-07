using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ResponsiveCanvas))]
public sealed class ResponsiveCanvasEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var canvas = (ResponsiveCanvas)target;

        EditorGUILayout.HelpBox(
            "Cambia el Game view entre una resolución horizontal (p. ej. 1920x1080) y una vertical (p. ej. 1080x1920) " +
            "y mueve los elementos con normalidad: cada orientación recuerda sus propios cambios para los elementos de la lista.\n" +
            "Orientación actual: " + (canvas.Current == ResponsiveCanvas.Orientation.Portrait ? "Vertical" : "Horizontal"),
            MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Previsualizar horizontal")) SetPreview(canvas, ResponsiveCanvas.PreviewMode.Landscape);
            if (GUILayout.Button("Previsualizar vertical")) SetPreview(canvas, ResponsiveCanvas.PreviewMode.Portrait);
            if (GUILayout.Button("Automático")) SetPreview(canvas, ResponsiveCanvas.PreviewMode.Auto);
        }

        if (GUILayout.Button("Añadir los RectTransform seleccionados"))
        {
            Undo.RecordObject(canvas, "Add responsive rects");
            int added = 0;
            foreach (GameObject go in Selection.gameObjects)
                if (go.transform is RectTransform rect && rect != canvas.transform && canvas.Add(rect)) added++;
            EditorUtility.SetDirty(canvas);
            Debug.Log($"ResponsiveCanvas: {added} elemento(s) añadidos.", canvas);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Guardar como horizontal")) Capture(canvas, ResponsiveCanvas.Orientation.Landscape);
            if (GUILayout.Button("Guardar como vertical")) Capture(canvas, ResponsiveCanvas.Orientation.Portrait);
        }

        EditorGUILayout.Space();
        DrawDefaultInspector();
    }

    private static void SetPreview(ResponsiveCanvas canvas, ResponsiveCanvas.PreviewMode mode)
    {
        Undo.RecordObject(canvas, "Responsive preview");
        foreach (ResponsiveCanvas.Entry entry in canvas.Entries)
            if (entry.target != null) Undo.RecordObject(entry.target, "Responsive preview");
        canvas.SetPreview(mode);
        EditorUtility.SetDirty(canvas);
    }

    private static void Capture(ResponsiveCanvas canvas, ResponsiveCanvas.Orientation orientation)
    {
        Undo.RecordObject(canvas, "Capture responsive layout");
        canvas.CaptureInto(orientation);
        EditorUtility.SetDirty(canvas);
    }
}
