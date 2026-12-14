using System.Collections.Generic;
using toio.Navigation;
using UnityEngine;

namespace toio.Playground
{
    public sealed class ToioObstacle : MonoBehaviour
    {
        public ToioManager manager;
        [Tooltip("Full local X and Z dimensions in meters.")]
        public Vector2 size = new Vector2(0.05f, 0.05f);

        ToioManager registered;
        Matrix4x4 lastMatrix;
        Vector2 lastSize;

        void OnEnable() => Update();

        void OnDisable()
        {
            if (registered) registered.Unregister(this);
            registered = null;
        }

        void Update()
        {
            var matrix = transform.localToWorldMatrix;
            if (registered != manager)
            {
                if (registered) registered.Unregister(this);
                registered = manager;
                if (registered) registered.Register(this);
            }
            else if (registered && (lastMatrix != matrix || lastSize != size))
                registered.RefreshObstacles();
            lastMatrix = matrix;
            lastSize = size;
        }

        internal void AddWalls(ToioBoard board, List<Wall> walls)
        {
            if (size.x <= 0 || size.y <= 0) return;
            var half = size * 0.5f;
            Vector2 Corner(float x, float z) => board.WorldToMat(transform.TransformPoint(x, 0, z));
            var a = Corner(-half.x, -half.y);
            var b = Corner(half.x, -half.y);
            var c = Corner(half.x, half.y);
            var d = Corner(-half.x, half.y);
            walls.Add(new Wall(a.x, a.y, b.x, b.y));
            walls.Add(new Wall(b.x, b.y, c.x, c.y));
            walls.Add(new Wall(c.x, c.y, d.x, d.y));
            walls.Add(new Wall(d.x, d.y, a.x, a.y));
        }
    }
}
