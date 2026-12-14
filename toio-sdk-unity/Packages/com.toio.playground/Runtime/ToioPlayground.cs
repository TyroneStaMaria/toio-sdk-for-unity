using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using static toio.Playground.PlaygroundPanel;

namespace toio.Playground
{
    /// <summary>Example of controlling the same board with a mouse, Touch trigger or pinch.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class ToioPlayground : MonoBehaviour
    {
        public ToioManager manager;
        public ToioMRSetup setup;
        public ToioGroup group;
        public ToioPath route;
        public ToioTrigger checkpoint;
        public ToioRecorder recorder;
        public ToioObstacle blockPrefab;
        public Material lineMaterial;

        enum Tool { Move, Draw, Block }
        Tool tool;
        bool together, wasHeld, drawing, dragging, setupPage, wasAligned, wasReplaying, wasRecording;
        ToioActor picked;
        int selected, corner;
        Vector3 topLeft;
        readonly List<Vector2> stroke = new();
        readonly List<ToioObstacle> blocks = new();
        PlaygroundPanel panel;
        PlaygroundInk ink;
        Transform destination;
        string feedback;
        float feedbackUntil, nextStatus;
        ToioActor Actor => manager.actors[selected];
        ToioBoard Board => manager.board;

        void Start()
        {
            panel = new PlaygroundPanel(transform);
            ink = new PlaygroundInk(transform, Board, lineMaterial);
            destination = new GameObject("Drag target").transform;
            destination.SetParent(Board.transform, false);
            setupPage = !setup.IsAligned;
            wasAligned = setup.IsAligned;
            Board.gameObject.SetActive(wasAligned);
            checkpoint.onEnter.AddListener(OnCheckpoint);
            for (int i = 0; i < manager.actors.Length; i++)
            {
                int index = i;
                var actor = manager.actors[i];
                ink.MarkActor(actor);
                actor.onPressed.AddListener(() => Select(index));
                actor.onLifted.AddListener(() => Notify(actor.role + " lifted"));
                actor.onArrived.AddListener(() => Notify(actor.role + " arrived"));
            }
            BuildPanel();
        }

        void OnCheckpoint(ToioActor actor)
        {
            Notify(actor.role + " reached the checkpoint");
            if (actor.IsConnected && !recorder.IsReplaying) actor.Cube.PlayPresetSound(1, 100);
        }

        void Notify(string message)
        {
            feedback = message;
            feedbackUntil = Time.unscaledTime + 2;
        }

        void Select(int index)
        {
            selected = index;
            together = false;
            BuildPanel();
        }

        void SetTool(Tool next)
        {
            tool = next;
            if (next == Tool.Draw) together = false;
            BuildPanel();
        }

        void BuildPanel()
        {
            wasRecording = recorder.IsRecording;
            panel.Reset();
            if (setupPage)
            {
                panel.Section("01     ALIGN THE MAT");
                panel.Row(("Touch two corners", BeginManual, corner > 0 ? Amber : Mint));
                if (ToioMRSetup.OnHeadset)
                {
                    panel.Row(("Scan board QR", () => { corner = 0; setup.ScanQr?.Invoke(); }, default));
                    panel.Section("02     LOCAL ANCHOR");
                    panel.Row(("Load", () => { corner = 0; setup.LoadAnchor?.Invoke(); }, default),
                              ("Save", () => setup.SaveAnchor?.Invoke(), default));
                    panel.Row(("Forget saved position", () => setup.ClearAnchor?.Invoke(), default));
                }
                panel.Section("03     CHECK THE OUTLINE");
                panel.Row((setup.IsAligned ? "Use this board" : "Waiting for alignment", () =>
                {
                    if (!setup.IsAligned) return;
                    corner = 0;
                    setupPage = false;
                    BuildPanel();
                }, setup.IsAligned ? Mint : default));
            }
            else
            {
                panel.Section("01     CUBES");
                panel.Row((Actor.role + "   >", () => Select((selected + 1) % manager.actors.Length),
                        together ? default : Actor.color),
                    (together ? "All selected" : "Select all", () =>
                    {
                        together = !together;
                        if (together) tool = Tool.Move;
                        BuildPanel();
                    }, together ? Mint : default));
                panel.Row(("Connect", Connect, default), ("Claim next", manager.ClaimNext, default));
                panel.Section("02     BOARD");
                panel.Row(("Move", () => SetTool(Tool.Move), tool == Tool.Move ? Mint : default),
                    ("Draw", () => SetTool(Tool.Draw), tool == Tool.Draw ? Mint : default),
                    ("Block", () => SetTool(Tool.Block), tool == Tool.Block ? Mint : default));
                panel.Row((together ? group.formation.ToString() + "   >" : "Run path", RunPathOrCycle, default),
                    ("Clear marks", ClearMarks, default));
                panel.Row(("Align board", () => { Stop(); setupPage = true; setup.Status = ""; BuildPanel(); }, default),
                    ("Stop all", Stop, Amber));
                panel.Section("03     SESSION");
                panel.Row((recorder.IsRecording ? "Save" : "Record", Record, recorder.IsRecording ? Amber : default),
                    (recorder.IsReplaying ? "End replay" : "Replay", Replay, recorder.IsReplaying ? Mint : default));
            }
            nextStatus = 0;
        }

        void Connect()
        {
            recorder.StopReplay();
            manager.Connect();
        }

        void Record()
        {
            if (recorder.IsRecording) { recorder.StopRecording(); Notify(Path.GetFileName(recorder.FilePath)); }
            else recorder.StartRecording();
            BuildPanel();
        }

        void Replay()
        {
            if (recorder.IsReplaying) recorder.StopReplay();
            else if (recorder.IsRecording || File.Exists(recorder.FilePath)) recorder.Replay();
            else Notify("Record a session first.");
        }

        void ClearMarks()
        {
            foreach (var block in blocks) Destroy(block.gameObject);
            blocks.Clear();
            ink.Route(Array.Empty<Vector2>());
        }

        void RunPathOrCycle()
        {
            if (together)
            {
                group.formation = (ToioGroup.Formation)(((int)group.formation + 1) % 3);
                BuildPanel();
                return;
            }
            if (recorder.IsReplaying || !Actor.IsTracked) return;
            route.actor = Actor;
            route.Play();
            ink.Route(route.points);
        }

        void BeginManual()
        {
            setup.ReleaseAnchor?.Invoke();
            setup.Status = "";
            corner = 1;
            BuildPanel();
        }

        void TouchCorner()
        {
            if (corner == 1)
            {
                topLeft = setup.Tip;
                corner = 2;
                return;
            }
            if (Vector3.Distance(topLeft, setup.Tip) < Board.SizeMeters.x * .5f) return;
            setup.Align(topLeft, setup.Tip);
            setup.Status = "Check the outline at all four corners.";
            corner = 0;
            BuildPanel();
        }

        void Stop()
        {
            picked = null;
            dragging = drawing = false;
            manager.StopAll();
        }

        void OnApplicationPause(bool paused) { if (paused && manager) Stop(); }

        void LateUpdate()
        {
            if (wasAligned != setup.IsAligned || wasReplaying != recorder.IsReplaying || wasRecording != recorder.IsRecording)
            {
                wasAligned = setup.IsAligned;
                wasReplaying = recorder.IsReplaying;
                Board.gameObject.SetActive(wasAligned);
                BuildPanel();
            }
            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true) Stop();
            panel.Place(setup, setup.IsAligned && !setupPage);
            ProcessPointer();
            ink.Destination(Actor, together, setup.IsAligned);
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .1f;
                string status = recorder.IsReplaying ? "Playback   /   motors disconnected" : manager.Status;
                if (recorder.IsRecording) status = "Recording   /   " + status;
                panel.SetText(status, Hint());
            }
        }

        string Hint()
        {
            if (setupPage)
            {
                if (corner > 0) return $"Touch the top {(corner == 1 ? "left" : "right")} corner, then pinch or squeeze the trigger.";
                return string.IsNullOrEmpty(setup.Status) ? "Choose an alignment method for your Position ID mat." : setup.Status;
            }
            if (recorder.IsReplaying) return "Showing recorded poses. Connect again after replay.";
            if (feedbackUntil > Time.unscaledTime) return feedback;
            if (tool == Tool.Block) return "Point at the mat to add a block. Select a block to remove it.";
            if (tool == Tool.Draw) return "Hold and draw a route on the mat. Release to drive it.";
            if (together) return "Choose a formation, then point to its center on the mat.";
            if (!Actor.IsTracked) return "Place the selected cube on the mat. Press its button to claim a role.";
            return "Pick a cube or drag it to a target. Reach the green checkpoint.";
        }

        void ProcessPointer()
        {
            var ray = setup.Pointer;
            bool down = setup.Held && !wasHeld;
            bool up = !setup.Held && wasHeld;
            wasHeld = setup.Held;
            Vector3 hit = default;
            bool overMenu = setup.HasPointer && panel.Point(ray, down, out hit);
            bool onBoard = false;
            if (!overMenu && setup.HasPointer)
            {
                var plane = new Plane(Board.transform.up, Board.transform.position);
                if (setupPage && corner > 0)
                {
                    hit = setup.Tip;
                    if (down) TouchCorner();
                }
                else if (setup.IsAligned && plane.Raycast(ray, out float d))
                {
                    hit = ray.GetPoint(d);
                    onBoard = Board.TryGetTarget(hit, out var dots);
                    if (!setupPage && onBoard && !recorder.IsReplaying)
                    {
                        if (down) Press(hit, dots);
                        if (setup.Held && picked)
                        {
                            // A tap should select the cube without interrupting its route.
                            if (!dragging && Vector3.Distance(destination.position, hit) > .009f)
                            {
                                dragging = true;
                                destination.position = hit;
                                picked.Follow(destination);
                            }
                            if (dragging) destination.position = hit;
                        }
                        if (setup.Held && drawing && Vector2.Distance(dots, stroke[^1]) > 14)
                        {
                            stroke.Add(dots);
                            ink.Route(stroke.ToArray());
                        }
                    }
                }
            }
            if (up)
            {
                if (drawing)
                {
                    route.points = stroke.ToArray();
                    RunPathOrCycle();
                }
                if (dragging && picked) picked.MoveTo(destination.position).Forget();
                picked = null;
                drawing = dragging = false;
            }
            ink.Pointer(setup, hit, setup.HasPointer && (overMenu || onBoard || corner > 0), onBoard);
        }

        void Press(Vector3 world, Vector2 dots)
        {
            if (tool == Tool.Block)
            {
                int existing = blocks.FindIndex(b => Vector3.Distance(world, b.transform.position) <= b.size.magnitude * .5f);
                if (existing >= 0)
                {
                    Destroy(blocks[existing].gameObject);
                    blocks.RemoveAt(existing);
                }
                else
                {
                    var block = Instantiate(blockPrefab, world, Board.transform.rotation, Board.transform);
                    block.manager = manager;
                    blocks.Add(block);
                }
                return;
            }
            if (tool == Tool.Draw)
            {
                drawing = true;
                stroke.Clear();
                stroke.Add(dots);
                ink.Route(stroke.ToArray());
                return;
            }
            if (together) { group.MoveTo(world); return; }

            int index = Array.FindIndex(manager.actors, a => a.IsTracked && Vector2.Distance(a.MatPosition, dots) < 19);
            if (index >= 0)
            {
                Select(index);
                destination.position = world;
                picked = Actor;
            }
            else if (Actor.IsTracked) Actor.MoveTo(world).Forget();
        }
    }
}
