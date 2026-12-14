using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace toio.Playground
{
    public class ToioRecorder : MonoBehaviour
    {
        public ToioManager manager;
        public bool IsRecording { get; private set; }
        public bool IsReplaying { get; private set; }
        public string FilePath { get; set; }

        [Serializable]
        struct Sample
        {
            public float time;
            public int slot;
            public Vector2 dots;
            public float heading;
            public bool tracked, pressed;
        }

        [Serializable]
        class Recording
        {
            public List<Sample> samples = new();
        }

        Recording recording;
        ToioActor[] actors;
        readonly List<Renderer> hiddenBodies = new();
        bool[] pressed;
        double started;
        float nextSample;
        int cursor;

        public void StartRecording()
        {
            if (IsRecording || !isActiveAndEnabled || !manager || manager.actors == null) return;
            StopReplay();
            actors = (ToioActor[])manager.actors.Clone();
            pressed = new bool[actors.Length];
            recording = new Recording();
            FilePath = Path.Combine(Application.persistentDataPath, $"toio-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            started = Time.unscaledTimeAsDouble;
            IsRecording = true;
            Capture(0, true);
        }

        void Capture(float time, bool all)
        {
            if (all) nextSample = time + 0.1f;
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                if (!actor || (!all && actor.IsPressed == pressed[i])) continue;
                pressed[i] = actor.IsPressed;
                recording.samples.Add(new Sample
                {
                    time = time, slot = i, dots = actor.MatPosition, heading = actor.Heading,
                    tracked = actor.IsTracked, pressed = pressed[i]
                });
            }
        }

        public void StopRecording()
        {
            if (!IsRecording) return;
            IsRecording = false;
            Capture((float)(Time.unscaledTimeAsDouble - started), true);
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(recording));
                Debug.Log($"Saved toio recording to {FilePath}", this);
            }
            catch (Exception e) { Debug.LogError($"Could not save recording: {e.Message}", this); }
            recording = null;
        }

        public void Replay()
        {
            if (!isActiveAndEnabled || !manager || manager.IsConnecting || manager.actors == null) return;
            StopRecording();
            StopReplay();
            try
            {
                recording = JsonUtility.FromJson<Recording>(File.ReadAllText(FilePath));
                if (recording?.samples == null || recording.samples.Count == 0)
                    throw new InvalidDataException("No toio samples found.");
                float previous = 0;
                foreach (var sample in recording.samples)
                {
                    if (!(sample.time >= previous && sample.time < float.PositiveInfinity))
                        throw new InvalidDataException("Invalid sample time.");
                    previous = sample.time;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"Could not open recording: {e.Message}", this);
                return;
            }

            manager.Disconnect();
            // Keep the simulated mat, but show only the recorded actors above it.
            if (manager.simulationRoot)
            {
                foreach (var cube in manager.simulationRoot.GetComponentsInChildren<Simulator.CubeSimulator>())
                foreach (var body in cube.GetComponentsInChildren<Renderer>())
                {
                    if (body.forceRenderingOff) continue;
                    body.forceRenderingOff = true;
                    hiddenBodies.Add(body);
                }
            }
            actors = (ToioActor[])manager.actors.Clone();
            started = Time.unscaledTimeAsDouble;
            cursor = 0;
            IsReplaying = true;
        }

        void LateUpdate()
        {
            if (!IsRecording && !IsReplaying) return;
            float time = (float)(Time.unscaledTimeAsDouble - started);
            if (IsRecording)
            {
                // Sample at 10 Hz, plus button transitions between samples.
                Capture(time, time >= nextSample);
                return;
            }

            if (!manager || manager.IsConnecting || cursor == recording.samples.Count ||
                Array.Exists(actors, actor => actor && actor.Cube?.isConnected == true))
            {
                StopReplay();
                return;
            }
            while (cursor < recording.samples.Count && recording.samples[cursor].time <= time)
            {
                var sample = recording.samples[cursor++];
                if (sample.slot < 0 || sample.slot >= actors.Length) continue;
                var actor = actors[sample.slot];
                if (actor) actor.ApplyReplay(sample.dots, sample.heading, sample.tracked, sample.pressed);
            }
        }

        public void StopReplay()
        {
            if (!IsReplaying) return;
            IsReplaying = false;
            foreach (var body in hiddenBodies)
                if (body) body.forceRenderingOff = false;
            hiddenBodies.Clear();
            foreach (var actor in actors)
                if (actor) actor.EndReplay();
            recording = null;
        }

        void OnDisable()
        {
            StopRecording();
            StopReplay();
        }
    }
}
