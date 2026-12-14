using System;
using UnityEditor;
using UnityEngine;

namespace toio.Playground.Editor
{
    [CustomEditor(typeof(ToioPath))]
    public class ToioPathEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var path = (ToioPath)target;
            int count = path.points.Length;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!path.board))
                {
                    if (GUILayout.Button("Add point"))
                    {
                        Undo.RecordObject(path, "Add path point");
                        Array.Resize(ref path.points, count + 1);
                        var rect = path.board.PlayableRect;
                        var point = count == 0 ? rect.center : path.points[count - 1] + Vector2.right * 30;
                        if (point.x >= rect.xMax) point.x = rect.xMin;
                        path.points[count] = point;
                        Changed(path);
                    }
                }
                using (new EditorGUI.DisabledScope(count == 0))
                {
                    if (GUILayout.Button("Remove last"))
                    {
                        Undo.RecordObject(path, "Remove path point");
                        Array.Resize(ref path.points, count - 1);
                        Changed(path);
                    }
                }
            }
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !path.actor || !path.board || count == 0))
                if (GUILayout.Button("Play path")) path.Play();
        }

        static void Changed(ToioPath path)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(path);
            EditorUtility.SetDirty(path);
            SceneView.RepaintAll();
        }

        void OnSceneGUI()
        {
            var path = (ToioPath)target;
            var board = path.board;
            if (!board) return;
            var world = Array.ConvertAll(path.points, board.MatToWorld);
            var origin = board.MatToWorld(Vector2.zero);
            var x = (board.MatToWorld(Vector2.right) - origin).normalized;
            var y = (board.MatToWorld(Vector2.up) - origin).normalized;
            using var scope = new Handles.DrawingScope(Color.cyan);
            if (world.Length > 1) Handles.DrawAAPolyLine(3f, world);
            if (path.loop && world.Length > 2) Handles.DrawLine(world[^1], world[0], 3f);
            for (int i = 0; i < world.Length; i++)
            {
                float size = HandleUtility.GetHandleSize(world[i]) * 0.07f;
                Handles.Label(world[i] + x * size, (i + 1).ToString());
                EditorGUI.BeginChangeCheck();
                var point = Handles.Slider2D(world[i], Vector3.Cross(x, y), x, y, size,
                    Handles.DotHandleCap, Vector2.zero);
                if (EditorGUI.EndChangeCheck() && board.TryGetTarget(point, out var dots))
                {
                    Undo.RecordObject(path, "Move path point");
                    path.points[i] = dots;
                    Changed(path);
                }
            }
        }
    }
}
