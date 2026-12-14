using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace toio.Playground
{
    public sealed class ToioTrigger : MonoBehaviour
    {
        public ToioManager manager;
        [Min(0)] public float radius = 0.05f;
        public UnityEvent<ToioActor> onEnter = new UnityEvent<ToioActor>();
        public UnityEvent<ToioActor> onExit = new UnityEvent<ToioActor>();

        readonly List<ToioActor> inside = new List<ToioActor>();

        void LateUpdate()
        {
            for (int i = inside.Count - 1; i >= 0; --i)
            {
                var actor = inside[i];
                if (Contains(actor) && System.Array.IndexOf(manager.actors, actor) >= 0) continue;
                inside.RemoveAt(i);
                if (actor) onExit.Invoke(actor);
                if (!isActiveAndEnabled) return;
            }

            if (!manager) return;
            foreach (var actor in manager.actors)
            {
                if (!Contains(actor) || inside.Contains(actor)) continue;
                inside.Add(actor);
                onEnter.Invoke(actor);
                if (!isActiveAndEnabled) return;
            }
        }

        bool Contains(ToioActor actor)
        {
            if (!manager || !manager.board || !actor || !actor.isActiveAndEnabled || !actor.IsTracked)
                return false;
            var delta = actor.transform.position - transform.position;
            return Vector3.ProjectOnPlane(delta, manager.board.transform.up).sqrMagnitude <= radius * radius;
        }

        void OnDisable()
        {
            foreach (var actor in inside)
                if (actor) onExit.Invoke(actor);
            inside.Clear();
        }
    }
}
