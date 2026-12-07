using UnityEditor;
using UnityEngine;

/// <summary>A text field plus a ▾ button listing the keys of that kind in the active theme.</summary>
[CustomPropertyDrawer(typeof(ThemeKeyAttribute))]
public sealed class ThemeKeyDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }

        var kind = ((ThemeKeyAttribute)attribute).Kind;
        GameTheme theme = GameTheme.Active;
        string key = property.stringValue;
        bool defined = theme != null && !string.IsNullOrEmpty(key) && theme.HasKey(kind, key);
        if (theme != null && !string.IsNullOrEmpty(key) && !defined)
            label.tooltip = $"El tema '{theme.name}' no define '{key}': se mantiene el recurso original.";

        Rect field = new Rect(position.x, position.y, position.width - 24f, position.height);
        Rect button = new Rect(position.xMax - 22f, position.y, 22f, position.height);

        EditorGUI.BeginProperty(position, label, property);
        Color previous = GUI.color;
        if (theme != null && !string.IsNullOrEmpty(key) && !defined) GUI.color = new Color(1f, 0.85f, 0.6f);
        property.stringValue = EditorGUI.TextField(field, label, key);
        GUI.color = previous;

        if (GUI.Button(button, "▾", EditorStyles.miniButton))
        {
            var menu = new GenericMenu();
            if (theme == null)
                menu.AddDisabledItem(new GUIContent("No hay tema activo (Tools > Theme Studio)"));
            else
            {
                foreach (string option in theme.Keys(kind))
                {
                    string chosen = option;
                    menu.AddItem(new GUIContent(option), option == key, () =>
                    {
                        property.serializedObject.Update();
                        property.stringValue = chosen;
                        property.serializedObject.ApplyModifiedProperties();
                    });
                }
                if (menu.GetItemCount() == 0)
                    menu.AddDisabledItem(new GUIContent($"El tema '{theme.name}' no tiene claves de este tipo"));
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("(ninguna)"), string.IsNullOrEmpty(key), () =>
            {
                property.serializedObject.Update();
                property.stringValue = "";
                property.serializedObject.ApplyModifiedProperties();
            });
            menu.DropDown(button);
        }
        EditorGUI.EndProperty();
    }
}
