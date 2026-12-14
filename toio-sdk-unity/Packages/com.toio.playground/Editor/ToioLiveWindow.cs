using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace toio.Playground.Editor
{
    public class ToioLiveWindow : EditorWindow
    {
        ToioManager manager;
        ToioRecorder recorder;
        readonly HashSet<Cube> telemetry = new();
        Vector2 scroll;
        int selected;
        Color led = Color.white;

        [MenuItem("Tools/toio/Live Inspector")]
        static void Open() => GetWindow<ToioLiveWindow>("toio Live");

        void OnInspectorUpdate()
        {
            if (Application.isPlaying) Repaint();
            else telemetry.Clear();
        }

        void OnGUI()
        {
            if (!manager) manager = FindFirstObjectByType<ToioManager>();
            manager = (ToioManager)EditorGUILayout.ObjectField("Manager", manager, typeof(ToioManager), true);
            if (!manager) return;
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to inspect and control cubes.", MessageType.Info);
                return;
            }

            if (!recorder || recorder.manager != manager)
            {
                recorder = Array.Find(FindObjectsByType<ToioRecorder>(FindObjectsSortMode.None),
                    r => r.manager == manager);
                if (!recorder)
                {
                    recorder = manager.GetComponent<ToioRecorder>();
                    if (!recorder) recorder = manager.gameObject.AddComponent<ToioRecorder>();
                    recorder.manager = manager;
                }
            }

            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            using (new EditorGUI.DisabledScope(recorder.IsReplaying))
            {
                var mode = (ConnectType)EditorGUILayout.EnumPopup("Connection", manager.connectType);
                if (mode != manager.connectType) manager.SwitchMode(mode);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(manager.IsConnecting))
                        if (GUILayout.Button("Connect")) manager.Connect();
                    if (GUILayout.Button("Disconnect")) manager.Disconnect();
                    if (GUILayout.Button("Claim next")) manager.ClaimNext();
                }
                EditorGUILayout.LabelField(manager.Status ?? "");
                if (GUILayout.Button("Stop all")) manager.StopAll();
            }

            var actors = manager.actors;
            if (actors != null && actors.Length > 0)
            {
                selected = Mathf.Clamp(selected, 0, actors.Length - 1);
                selected = EditorGUILayout.Popup("Role", selected,
                    Array.ConvertAll(actors, a => a ? $"{a.role} ({a.name})" : "(empty)"));
                foreach (var actor in actors)
                    if (actor) DrawActor(actor);
                var current = actors[selected];
                using (new EditorGUI.DisabledScope(!current || !current.IsConnected || recorder.IsReplaying))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        led = EditorGUILayout.ColorField(led);
                        if (GUILayout.Button("Set LED")) current.SetColor(led);
                        if (GUILayout.Button("Stop")) current.Stop();
                    }
                }
                if (manager.board) DrawBoard(manager.board, actors, current);
            }
            DrawRecording();
        }

        void DrawActor(ToioActor actor)
        {
            string pose = actor.IsTracked ? $"{actor.MatPosition:F0}  {actor.Heading:F0}°" : "Untracked";
            EditorGUILayout.LabelField($"{actor.role}   {pose}   {(actor.IsPressed ? "Pressed" : "")}");
            var cube = actor.Cube;
            if (!actor.IsConnected || cube == null || recorder.IsReplaying) return;
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.Label($"Battery {cube.battery}%");
            if (!Version.TryParse(cube.version, out var version) || version < new Version(2, 2)) return;
            if (telemetry.Contains(cube))
            {
                int left = cube.leftSpeed, right = cube.rightSpeed;
                GUILayout.Label(left < 0 || right < 0 ? "Motors —" : $"L {left}   R {right}");
            }
            else if (GUILayout.Button("Read motors"))
            {
                cube.ConfigMotorRead(true, callback: (ok, source) =>
                {
                    if (ok) telemetry.Add(source);
                }).Forget();
            }
        }

        void DrawBoard(ToioBoard board, ToioActor[] actors, ToioActor current)
        {
            var mat = board.Rect;
            if (mat.width <= 0 || mat.height <= 0) return;
            GUILayout.Label("Click the board to move the selected role");
            var area = GUILayoutUtility.GetAspectRect((float)mat.width / mat.height);
            EditorGUI.DrawRect(area, new Color(0.14f, 0.16f, 0.19f));
            foreach (var actor in actors)
            {
                if (!actor || !actor.IsTracked) continue;
                Vector2 uv = (actor.MatPosition - (Vector2)mat.min) / (Vector2)mat.size;
                Vector2 point = area.min + uv * area.size;
                float radius = actor == current ? 7 : 4;
                EditorGUI.DrawRect(new Rect(point - Vector2.one * radius, Vector2.one * (2 * radius)), actor.color);
                GUI.Label(new Rect(point + Vector2.right * 8, new Vector2(100, 20)), actor.role);
            }

            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !area.Contains(e.mousePosition)) return;
            if (!current || !current.IsConnected || !current.IsTracked || recorder.IsReplaying) return;
            Vector2 dots = (Vector2)mat.min + (e.mousePosition - area.min) / area.size * (Vector2)mat.size;
            var world = board.MatToWorld(dots);
            if (board.TryGetTarget(world, out var target)) current.MoveTo(board.MatToWorld(target)).Forget();
            e.Use();
        }

        void DrawRecording()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Recording", EditorStyles.boldLabel);
            if (recorder.IsRecording)
            {
                if (GUILayout.Button("Stop and save")) recorder.StopRecording();
            }
            else if (recorder.IsReplaying)
            {
                if (GUILayout.Button("Stop replay")) recorder.StopReplay();
            }
            else
            {
                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Button("Record")) recorder.StartRecording();
                if (GUILayout.Button("Open JSON"))
                {
                    string path = EditorUtility.OpenFilePanel("Open recording", Application.persistentDataPath, "json");
                    if (path.Length > 0) recorder.FilePath = path;
                }
                using (new EditorGUI.DisabledScope(!File.Exists(recorder.FilePath)))
                {
                    using (new EditorGUI.DisabledScope(manager.IsConnecting))
                        if (GUILayout.Button("Replay", GUILayout.MinWidth(48))) recorder.Replay();
                    if (GUILayout.Button("Save as"))
                    {
                        string path = EditorUtility.SaveFilePanel("Save recording", Application.persistentDataPath,
                            Path.GetFileName(recorder.FilePath), "json");
                        if (path.Length > 0 && path != recorder.FilePath)
                        {
                            try { File.Copy(recorder.FilePath, path, true); }
                            catch (IOException e) { Debug.LogError(e.Message); }
                        }
                    }
                }
            }
            if (!string.IsNullOrEmpty(recorder.FilePath))
                EditorGUILayout.SelectableLabel(recorder.FilePath, EditorStyles.wordWrappedLabel, GUILayout.Height(42));
        }
    }
}
