using UnityEngine;
using System.Collections.Generic;

namespace toio.Playground
{
    // All dimensions are meters so the preview and passthrough overlays agree.
    internal sealed class PlaygroundInk
    {
        readonly Material material;
        readonly ToioBoard board;
        readonly LineRenderer beam, cursor, outline, trail, target;
        readonly List<(ToioActor actor, LineRenderer ring)> selections = new();

        public PlaygroundInk(Transform root, ToioBoard board, Material ink)
        {
            this.board = board;
            material = ink;
            beam = Line(root, "Aim", .0013f, PlaygroundPanel.Mint);
            cursor = Ring(root, "Pointer", .006f, .002f, Color.white);
            outline = Line(board.transform, "Mat bounds", .002f, PlaygroundPanel.Mint);
            outline.loop = true;
            trail = Line(board.transform, "Drawn route", .0025f, PlaygroundPanel.Amber);
            target = Ring(board.transform, "Target", .014f, .0025f, PlaygroundPanel.Amber);
            var half = board.SizeMeters * .5f;
            outline.positionCount = 4;
            outline.SetPositions(new[] {
                new Vector3(-half.x, .001f, -half.y), new Vector3(-half.x, .001f, half.y),
                new Vector3(half.x, .001f, half.y), new Vector3(half.x, .001f, -half.y)
            });
        }

        LineRenderer Line(Transform parent, string name, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.positionCount = 0;
            line.numCornerVertices = 3;
            line.widthMultiplier = width;
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            line.SetPropertyBlock(block);
            return line;
        }

        LineRenderer Ring(Transform parent, string name, float radius, float width, Color color)
        {
            var ring = Line(parent, name, width, color);
            ring.loop = true;
            ring.positionCount = 40;
            for (int i = 0; i < ring.positionCount; i++)
                ring.SetPosition(i, Quaternion.Euler(0, i * 360f / ring.positionCount, 0) * Vector3.right * radius);
            return ring;
        }

        public void Pointer(ToioMRSetup setup, Vector3 hit, bool show, bool onBoard)
        {
            outline.enabled = setup.IsAligned;
            cursor.enabled = show;
            cursor.transform.SetPositionAndRotation(hit, onBoard ? board.transform.rotation :
                Quaternion.FromToRotation(Vector3.up, -setup.Pointer.direction));
            beam.enabled = setup.HasPointer && ToioMRSetup.OnHeadset;
            if (!beam.enabled) return;
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.SetPosition(0, setup.Pointer.origin);
            beam.SetPosition(1, show ? hit : setup.Pointer.GetPoint(.65f));
        }

        public void Route(Vector2[] dots)
        {
            trail.positionCount = dots.Length;
            for (int i = 0; i < dots.Length; i++)
                trail.SetPosition(i, board.transform.InverseTransformPoint(board.MatToWorld(dots[i])) + Vector3.up * .003f);
        }

        public void MarkActor(ToioActor actor)
        {
            var ring = Ring(actor.transform, "Selection", .024f, .0025f, actor.color);
            ring.transform.localPosition = Vector3.up * .002f;
            selections.Add((actor, ring));
        }

        public void Destination(ToioActor actor, bool together, bool aligned)
        {
            foreach (var (rover, ring) in selections)
                ring.enabled = aligned && rover.IsTracked && (together || rover == actor);
            target.enabled = aligned && actor && actor.Movement.IsMoving;
            if (!target.enabled) return;
            target.transform.position = board.MatToWorld(actor.Movement.Target) + board.transform.up * .003f;
            target.transform.localScale = Vector3.one * (1 + .13f * Mathf.Sin(Time.time * 6));
        }
    }
}
