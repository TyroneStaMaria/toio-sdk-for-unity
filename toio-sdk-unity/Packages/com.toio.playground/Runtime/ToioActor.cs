using Cysharp.Threading.Tasks;
using toio.Navigation;
using UnityEngine;
using UnityEngine.Events;

namespace toio.Playground
{
    public sealed class ToioActor : MonoBehaviour
    {
        public ToioManager manager;
        public GameObject visual;
        public Color color = Color.white;
        public string role;

        public UnityEvent onConnected = new UnityEvent();
        public UnityEvent onDisconnected = new UnityEvent();
        public UnityEvent onPressed = new UnityEvent();
        public UnityEvent onCollision = new UnityEvent();
        public UnityEvent onLifted = new UnityEvent();
        public UnityEvent onReturned = new UnityEvent();
        public UnityEvent onArrived = new UnityEvent();

        public Cube Cube => Navigator?.cube;
        public CubeHandle Handle => Navigator?.handle;
        public CubeNavigator Navigator { get; private set; }
        public bool IsConnected => Cube != null && Cube.isConnected;
        public bool IsTracked { get; private set; }
        public Vector2 MatPosition { get; private set; }
        public float Heading { get; private set; }
        public bool IsPressed { get; private set; }
        public ToioMovement Movement => movement ??= new ToioMovement(this);

        const string Listener = nameof(ToioActor);
        ToioMovement movement;
        bool replaying;
        internal bool HasPosition { get; private set; }

        internal bool CanMove => !replaying && isActiveAndEnabled && IsTracked && IsConnected
            && manager && manager.isActiveAndEnabled && manager.board;

        void OnEnable() => SyncVisual();

        void OnDisable()
        {
            Stop();
            if (visual) visual.SetActive(false);
        }

        void OnDestroy() => Unbind();

        internal void Bind(CubeNavigator navigator)
        {
            Navigator = navigator;
            Cube.idCallback.AddListener(Listener, OnPosition);
            Cube.idMissedCallback.AddListener(Listener, OnLost);
            Cube.standardIdCallback.AddListener(Listener, OnLost);
            Cube.buttonCallback.AddListener(Listener, OnButton);
            Cube.collisionCallback.AddListener(Listener, OnCollisionDetected);
            // A stationary cube can report its position before the user assigns its role.
            HasPosition = Cube.isGrounded && manager.board.Rect.Contains(new Vector2Int(Cube.x, Cube.y));
            if (!replaying) ApplyPose(Cube.pos, Cube.angle, HasPosition, Cube.isPressed);
            SetColor(color);
            onConnected.Invoke();
        }

        internal void Unbind()
        {
            if (Cube == null) return;
            Stop();
            Cube.idCallback.RemoveListener(Listener);
            Cube.idMissedCallback.RemoveListener(Listener);
            Cube.standardIdCallback.RemoveListener(Listener);
            Cube.buttonCallback.RemoveListener(Listener);
            Cube.collisionCallback.RemoveListener(Listener);
            Navigator = null;
            HasPosition = false;
            if (!replaying) ApplyPose(MatPosition, Heading, false, false);
            onDisconnected.Invoke();
        }

        void OnPosition(Cube cube)
        {
            HasPosition = true;
            if (replaying) return;
            bool returned = !IsTracked;
            ApplyPose(cube.pos, cube.angle, true, cube.isPressed);
            if (returned) onReturned.Invoke();
        }

        void OnLost(Cube cube)
        {
            HasPosition = false;
            if (replaying || !IsTracked) return;
            ApplyPose(MatPosition, Heading, false, cube.isPressed);
            Stop();
            onLifted.Invoke();
        }

        void OnButton(Cube cube)
        {
            if (replaying) return;
            bool pressed = cube.isPressed && !IsPressed;
            IsPressed = cube.isPressed;
            if (pressed) onPressed.Invoke();
        }

        void OnCollisionDetected(Cube cube)
        {
            if (!replaying && cube.isCollisionDetected) onCollision.Invoke();
        }

        public void SetColor(Color value)
        {
            color = value;
            if (replaying || !IsConnected) return;
            Color32 led = value;
            Cube.TurnLedOn(led.r, led.g, led.b, 0);
        }

        public void ApplyReplay(Vector2 dots, float heading, bool tracked, bool pressed)
        {
            replaying = true;
            movement?.Cancel();
            ApplyPose(dots, heading, tracked, pressed);
        }

        public void EndReplay()
        {
            if (!replaying) return;
            replaying = false;
            if (IsConnected && HasPosition) ApplyPose(Cube.pos, Cube.angle, true, Cube.isPressed);
            else ApplyPose(MatPosition, Heading, false, IsConnected && Cube.isPressed);
        }

        void ApplyPose(Vector2 dots, float heading, bool tracked, bool pressed)
        {
            MatPosition = dots;
            Heading = heading;
            IsTracked = tracked;
            IsPressed = pressed;
            SyncVisual();
        }

        internal void SyncVisual()
        {
            bool show = IsTracked && isActiveAndEnabled && manager && manager.board;
            if (show)
                transform.SetPositionAndRotation(manager.board.MatToWorld(MatPosition),
                    manager.board.MatRotation(Heading));
            if (visual && visual.activeSelf != show) visual.SetActive(show);
        }

        public void Stop()
        {
            movement?.Cancel();
            if (!replaying && IsConnected) Handle.Stop();
        }

        public UniTask MoveTo(Vector3 world) => Movement.MoveTo(world);
        public UniTask RotateTo(float matDegrees) => Movement.RotateTo(matDegrees);
        public void Follow(Transform target) => Movement.Follow(target);
        public void Patrol(Vector3[] worldPoints, bool loop) => Movement.Patrol(worldPoints, loop);

        public void MoveToPoint(Transform point)
        {
            if (point) MoveTo(point.position).Forget();
        }

        public void RotateToDegrees(float degrees) => RotateTo(degrees).Forget();
    }
}
