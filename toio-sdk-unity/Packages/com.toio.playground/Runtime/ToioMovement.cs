using Cysharp.Threading.Tasks;
using UnityEngine;

namespace toio.Playground
{
    /// <summary>One command per actor, advanced by the manager after all navigators update.</summary>
    public sealed class ToioMovement
    {
        enum Command { Idle, Move, Rotate, Follow, Patrol }

        readonly ToioActor actor;
        Command command;
        UniTaskCompletionSource completion;
        Transform follow;
        Vector3[] points;
        int index;
        bool loop;
        float heading;

        public bool IsMoving => command != Command.Idle;
        public Vector2 Target { get; private set; }

        internal ToioMovement(ToioActor actor) => this.actor = actor;

        internal void Cancel()
        {
            command = Command.Idle;
            follow = null;
            points = null;
            var pending = completion;
            completion = null;
            pending?.TrySetCanceled();
        }

        bool Begin(Command next, Vector3 world)
        {
            if (IsMoving) actor.Stop();
            if (!actor.CanMove) return false;
            if (next == Command.Rotate) Target = actor.MatPosition;
            else if (!SetTarget(world)) return false;
            command = next;
            return true;
        }

        bool SetTarget(Vector3 world)
        {
            if (!actor.manager.board.TryGetTarget(world, out var dots)) return false;
            Target = dots;
            return true;
        }

        public UniTask MoveTo(Vector3 world)
        {
            if (!Begin(Command.Move, world)) return UniTask.FromCanceled();
            completion = new UniTaskCompletionSource();
            return completion.Task;
        }

        public UniTask RotateTo(float matDegrees)
        {
            if (!Begin(Command.Rotate, default)) return UniTask.FromCanceled();
            heading = Mathf.Repeat(matDegrees, 360f);
            completion = new UniTaskCompletionSource();
            return completion.Task;
        }

        public void Follow(Transform target)
        {
            if (!target) { actor.Stop(); return; }
            if (Begin(Command.Follow, target.position)) follow = target;
        }

        public void Patrol(Vector3[] worldPoints, bool loop)
        {
            if (worldPoints == null || worldPoints.Length == 0) { actor.Stop(); return; }
            if (!Begin(Command.Patrol, worldPoints[0])) return;
            points = worldPoints;
            index = 0;
            this.loop = loop;
        }

        internal void Tick()
        {
            if (!IsMoving) return;
            if (!actor.CanMove || (command == Command.Follow && (!follow || !SetTarget(follow.position))))
            {
                actor.Stop();
                return;
            }

            var move = command == Command.Rotate
                ? actor.Handle.Rotate2Deg(heading)
                : actor.Navigator.Navi2Target(Target);
            move.Exec();
            if (!move.reached || command == Command.Follow) return;

            if (command == Command.Patrol && (++index < points.Length || loop))
            {
                index %= points.Length;
                if (!SetTarget(points[index])) actor.Stop();
                return;
            }

            var done = completion;
            completion = null;
            command = Command.Idle;
            points = null;
            try { actor.onArrived.Invoke(); }
            finally { done?.TrySetResult(); }
        }
    }
}
