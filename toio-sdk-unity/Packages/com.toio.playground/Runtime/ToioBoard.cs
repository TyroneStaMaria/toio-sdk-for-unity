using toio.Simulator;
using UnityEngine;

namespace toio.Playground
{
    /// <summary>Unscaled mat center. Local +X points right and +Z points to the top edge.</summary>
    public sealed class ToioBoard : MonoBehaviour
    {
        public Mat.MatType matType = Mat.MatType.simple_playmat;
        public Mat.DeveloperMatType developerMatType;
        public RectInt customRect = new RectInt(98, 142, 304, 216);
        [Min(0)] public int margin = 22;

        public RectInt Rect => matType == Mat.MatType.custom
            ? customRect : Mat.GetRectForMatType(matType, developerMatType);

        public RectInt PlayableRect
        {
            get
            {
                var r = Rect;
                int inset = Mathf.Max(0, margin);
                return new RectInt(Mathf.Min(r.xMin + inset, (int)r.center.x),
                    Mathf.Min(r.yMin + inset, (int)r.center.y),
                    Mathf.Max(0, r.width - 2 * inset), Mathf.Max(0, r.height - 2 * inset));
            }
        }

        public Vector2 SizeMeters => (Vector2)Rect.size / Mat.DotPerM;

        public Vector3 MatToWorld(Vector2 dots)
        {
            var offset = (dots - Rect.center) / Mat.DotPerM;
            return transform.TransformPoint(offset.x, 0, -offset.y);
        }

        public Vector2 WorldToMat(Vector3 world)
        {
            var local = transform.InverseTransformPoint(world);
            return Rect.center + new Vector2(local.x, -local.z) * Mat.DotPerM;
        }

        public bool TryGetTarget(Vector3 world, out Vector2 dots)
        {
            dots = WorldToMat(world);
            var r = PlayableRect;
            if (r.width <= 0 || r.height <= 0) return false;
            // A transformed point on the edge may round a fraction of a dot outside.
            var clamped = Vector2.Max(r.min, Vector2.Min(dots, r.max));
            if ((clamped - dots).sqrMagnitude > 0.000001f) return false;
            dots = clamped;
            return true;
        }

        public Quaternion MatRotation(float degrees) =>
            transform.rotation * Quaternion.Euler(0, degrees + 90, 0);

        public void AlignTopEdge(Vector3 topLeft, Vector3 topRight)
        {
            var right = Vector3.ProjectOnPlane(topRight - topLeft, Vector3.up);
            if (right.sqrMagnitude < 1e-8f) return;
            var forward = Vector3.Cross(right.normalized, Vector3.up);
            transform.SetPositionAndRotation((topLeft + topRight - forward * SizeMeters.y) * 0.5f,
                Quaternion.LookRotation(forward, Vector3.up));
        }
    }
}
