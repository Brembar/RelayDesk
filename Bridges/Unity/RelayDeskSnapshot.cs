#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RelayDeskEditor
{
    public static class RelayDeskSnapshot
    {
        [Serializable]
        private class Snapshot
        {
            public string app = "Unity";
            public string title = "Selected GameObjects";
            public string summary;
            public string[] items;
        }

        private static string Limit(string text)
        {
            return text.Length > 125 ? text.Substring(0, 125) : text;
        }

        [MenuItem("Tools/RelayDesk/Export selection")]
        public static void Export()
        {
            var objects = Selection.gameObjects;
            if (objects.Length == 0)
            {
                EditorUtility.DisplayDialog("RelayDesk", "Select at least one GameObject.", "OK");
                return;
            }
            var file = EditorUtility.SaveFilePanel("Export a new RelayDesk snapshot", "",
                "gameobjects.relay.json", "json");
            if (string.IsNullOrEmpty(file)) return;
            if (!file.EndsWith(".relay.json", StringComparison.OrdinalIgnoreCase)) file += ".relay.json";
            try
            {
                var data = new Snapshot
                {
                    summary = objects.Length + " selected GameObjects. Showing up to 150 world positions in Unity units.",
                    items = objects.Take(150).Select(obj =>
                        Limit(obj.name) + " | position " + obj.transform.position.ToString("F2") +
                        " | active " + obj.activeInHierarchy + " | layer " + obj.layer).ToArray()
                };
                var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data, true));
                if (bytes.Length > 200000) throw new IOException("Use a smaller selection.");
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(bytes, 0, bytes.Length);
                Debug.Log("RelayDesk snapshot saved.");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("RelayDesk", "Choose a new, writable filename.\n" + e.Message, "OK");
            }
        }
    }
}
#endif
