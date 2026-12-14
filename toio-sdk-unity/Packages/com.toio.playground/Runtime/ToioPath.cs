using UnityEngine;

namespace toio.Playground
{
    public class ToioPath : MonoBehaviour
    {
        public ToioBoard board;
        public ToioActor actor;
        public bool loop;
        public Vector2[] points = System.Array.Empty<Vector2>();

        public void Play()
        {
            if (!actor || !board || points == null || points.Length == 0) return;
            actor.Patrol(System.Array.ConvertAll(points, board.MatToWorld), loop);
        }
    }
}
