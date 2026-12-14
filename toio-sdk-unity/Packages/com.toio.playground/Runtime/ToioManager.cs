using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using toio.Navigation;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace toio.Playground
{
    public sealed class ToioManager : MonoBehaviour
    {
        public ToioBoard board;
        public ToioActor[] actors = Array.Empty<ToioActor>();
        public ConnectType connectType = ConnectType.Auto;
        public bool bindByButton = true;
        public bool connectOnStart = true;
        public GameObject simulationRoot;

        public CubeManager Manager { get; private set; }
        public bool IsConnecting { get; private set; }
        public string Status { get; private set; } = "Disconnected";

        readonly List<CubeNavigator> unclaimed = new List<CubeNavigator>();
        readonly List<ToioObstacle> obstacles = new List<ToioObstacle>();
        bool reconnect;
        RectInt lastRect;
        int lastMargin;
        Matrix4x4 lastBoardMatrix;

        ConnectType Mode => connectType == ConnectType.Auto ? CubeScanner.actualTypeOfAuto : connectType;

        void Awake()
        {
            SetSimulationActive();
            foreach (var actor in actors)
                if (actor) actor.manager = this;
        }

        void Start()
        {
            if (connectOnStart) Connect();
        }

        void OnDisable() => Disconnect();

        void SetSimulationActive()
        {
            if (simulationRoot) simulationRoot.SetActive(Mode == ConnectType.Simulator);
        }

        public void SwitchMode(ConnectType mode)
        {
            Disconnect();
            connectType = mode;
            Connect();
        }

        public void Connect()
        {
            if (!isActiveAndEnabled) return;
            if (IsConnecting)
            {
                if (Manager == null) reconnect = true;
                return;
            }

            Disconnect();
            int count = Array.FindAll(actors, actor => actor != null).Length;
            if (!board || count == 0)
            {
                Status = "Assign a board and at least one actor";
                return;
            }
            SetSimulationActive();
            Manager = new CubeManager(Mode);
            ConnectAsync(Manager, count).Forget();
        }

        async UniTask ConnectAsync(CubeManager session, int count)
        {
            IsConnecting = true;
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (Mode == ConnectType.Real)
                {
                    Status = "Waiting for Bluetooth permission";
                    bool granted = await RequestPermissions();
                    if (Manager != session) return;
                    if (!granted)
                    {
                        Status = "Bluetooth permission required";
                        Manager = null;
                        return;
                    }
                }
#endif
                Status = "Scanning for cubes";
                await session.MultiConnect(count);
                if (Manager != session) return;
                RefreshObstacles();
                foreach (var navigator in session.navigators)
                {
                    if (!navigator.cube.isConnected) continue;
                    unclaimed.Add(navigator);
                    if (Mode == ConnectType.Real && bindByButton)
                    {
                        navigator.cube.TurnLedOn(40, 40, 40, 0);
                        navigator.cube.buttonCallback.AddListener(nameof(ToioManager), OnClaimButton);
                    }
                    else ClaimNext();
                    if (Manager != session) return;
                }
                UpdateStatus();
            }
            catch (Exception error)
            {
                if (Manager != session) return;
                Disconnect();
                Status = "Connection failed. " + error.Message;
                Debug.LogException(error, this);
            }
            finally
            {
                // The SDK scan cannot be cancelled. Drain it before starting a replacement.
                if (Manager != session)
                {
                    session.DisconnectAll();
                    CubeNavigator.ClearGNavigators();
                }
                IsConnecting = false;
                if (reconnect && this && isActiveAndEnabled) Connect();
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static async UniTask<bool> RequestPermissions()
        {
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            int api = version.GetStatic<int>("SDK_INT");
            var required = api >= 31
                ? new[] { "android.permission.BLUETOOTH_SCAN", "android.permission.BLUETOOTH_CONNECT" }
                : new[] { api >= 29 ? Permission.FineLocation : Permission.CoarseLocation };
            var missing = Array.FindAll(required, name => !Permission.HasUserAuthorizedPermission(name));
            if (missing.Length == 0) return true;

            var result = new UniTaskCompletionSource<bool>();
            var callbacks = new PermissionCallbacks();
            int remaining = missing.Length;
            callbacks.PermissionGranted += _ =>
            {
                if (--remaining == 0) result.TrySetResult(true);
            };
            callbacks.PermissionDenied += _ => result.TrySetResult(false);
            callbacks.PermissionRequestDismissed += _ => result.TrySetResult(false);
            Permission.RequestUserPermissions(missing, callbacks);
            return await result.Task;
        }
#endif

        void OnClaimButton(Cube cube)
        {
            if (cube.isPressed) Claim(unclaimed.Find(n => n.cube == cube));
        }

        public void ClaimNext() => Claim(unclaimed.Find(n => n.cube.isConnected));

        void Claim(CubeNavigator navigator)
        {
            if (navigator == null) return;
            var slot = Array.Find(actors, actor => actor && actor.Cube == null);
            if (!slot) return;
            unclaimed.Remove(navigator);
            navigator.cube.buttonCallback.RemoveListener(nameof(ToioManager));
            slot.manager = this;
            slot.Bind(navigator);
            UpdateStatus();
        }

        void UpdateStatus()
        {
            if (Manager == null) return;
            int bound = 0;
            foreach (var actor in actors)
                if (actor && actor.IsConnected) bound++;
            Status = unclaimed.Count > 0
                ? $"{bound} assigned. Press a cube button to claim the next role"
                : bound > 0 ? $"{bound} connected" : "No cubes connected";
        }

        public void Disconnect()
        {
            reconnect = false;
            var session = Manager;
            Manager = null;
            Status = "Disconnected";
            foreach (var nav in unclaimed)
                nav.cube.buttonCallback.RemoveListener(nameof(ToioManager));
            unclaimed.Clear();
            foreach (var actor in actors)
                if (actor) actor.Unbind();
            if (session == null) return;
            session.DisconnectAll();
            CubeNavigator.ClearGNavigators();
        }

        public void StopAll()
        {
            foreach (var actor in actors)
                if (actor) actor.Stop();
        }

        void Update()
        {
            if (!board) return;
            if (!lastRect.Equals(board.Rect) || lastMargin != board.margin ||
                lastBoardMatrix != board.transform.localToWorldMatrix)
                RefreshObstacles();

            var session = Manager;
            if (session == null || IsConnecting) return;
            for (int i = unclaimed.Count - 1; i >= 0; --i)
            {
                if (unclaimed[i].cube.isConnected) continue;
                unclaimed[i].cube.buttonCallback.RemoveListener(nameof(ToioManager));
                unclaimed.RemoveAt(i);
                UpdateStatus();
            }

            foreach (var actor in actors)
            {
                if (!actor || actor.Cube == null || actor.IsConnected) continue;
                actor.Unbind();
                UpdateStatus();
            }

            // Keep every live cube's state current, including stationary peers.
            foreach (var nav in session.navigators)
            {
                if (!nav.cube.isConnected) continue;
                nav.Update();
                nav.ClearOther();
                foreach (var peer in actors)
                    if (peer && peer.HasPosition && peer.IsConnected) nav.AddOther(peer.Navigator);
                foreach (var peer in unclaimed)
                    if (peer.cube.isGrounded) nav.AddOther(peer);
            }
            foreach (var actor in actors)
                if (actor && session.IsControllable(actor.Cube)) actor.Movement.Tick();
        }

        internal void Register(ToioObstacle obstacle)
        {
            obstacles.Add(obstacle);
            RefreshObstacles();
        }

        internal void Unregister(ToioObstacle obstacle)
        {
            obstacles.Remove(obstacle);
            RefreshObstacles();
        }

        public void RefreshObstacles()
        {
            if (!board) return;
            lastRect = board.Rect;
            lastMargin = board.margin;
            lastBoardMatrix = board.transform.localToWorldMatrix;
            foreach (var actor in actors)
                if (actor) actor.SyncVisual();
            if (Manager == null) return;
            var walls = new List<Wall>();
            foreach (var obstacle in obstacles)
                if (obstacle) obstacle.AddWalls(board, walls);
            foreach (var nav in Manager.navigators)
            {
                nav.handle.SetBorderRect(lastRect, Mathf.Max(0, lastMargin));
                nav.ClearWall();
                // HLAvoid already expands each wall by the navigator's clearance.
                nav.AddBorder(Mathf.Max(0, lastMargin - (int)nav.avoid.margin), lastRect);
                nav.AddWall(walls);
            }
        }
    }
}
