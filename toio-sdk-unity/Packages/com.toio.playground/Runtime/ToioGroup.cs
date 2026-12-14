using System;
using Cysharp.Threading.Tasks;
using toio.Simulator;
using UnityEngine;

namespace toio.Playground
{
    public sealed class ToioGroup : MonoBehaviour
    {
        public enum Formation { Line, Circle, Grid }

        public ToioActor[] actors = Array.Empty<ToioActor>();
        public Formation formation;
        [Tooltip("Distance between neighboring cube centers in meters.")]
        [Min(0.04f)] public float spacing = 0.07f;

        public void MoveTo(Vector3 world)
        {
            var active = Array.FindAll(actors, actor => actor && actor.CanMove);
            if (active.Length == 0) return;
            var board = active[0].manager.board;
            if (!board.TryGetTarget(world, out var center)) return;

            var offsets = new Vector2[active.Length];
            var min = Vector2.zero;
            var max = Vector2.zero;
            for (int i = 0; i < active.Length; ++i)
            {
                offsets[i] = Offset(i, active.Length) * (spacing * Mat.DotPerM);
                min = Vector2.Min(min, offsets[i]);
                max = Vector2.Max(max, offsets[i]);
            }

            // Shift the whole formation inside the board, keeping the spacing intact.
            var bounds = board.PlayableRect;
            var low = (Vector2)bounds.min - min;
            var high = (Vector2)bounds.max - max;
            if (low.x > high.x || low.y > high.y) return;
            center = Vector2.Max(low, Vector2.Min(center, high));
            for (int i = 0; i < active.Length; ++i)
                active[i].MoveTo(board.MatToWorld(center + offsets[i])).Forget();
        }

        Vector2 Offset(int i, int count)
        {
            if (count == 1) return Vector2.zero;
            if (formation == Formation.Circle)
            {
                float angle = i * 2 * Mathf.PI / count;
                return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) / (2 * Mathf.Sin(Mathf.PI / count));
            }

            int columns = formation == Formation.Line ? count : Mathf.CeilToInt(Mathf.Sqrt(count));
            int row = i / columns;
            int inRow = Mathf.Min(columns, count - row * columns);
            return new Vector2(i % columns - (inRow - 1) * 0.5f, row - ((count - 1) / columns) * 0.5f);
        }

        public void Stop()
        {
            foreach (var actor in actors)
                if (actor) actor.Stop();
        }
    }
}
