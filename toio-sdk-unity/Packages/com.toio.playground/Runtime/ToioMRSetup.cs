using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace toio.Playground
{
    /// <summary>One board and one pointer, supplied by mouse or by the optional Quest adapter.</summary>
    [AddComponentMenu("toio/MR Setup")]
    public sealed class ToioMRSetup : MonoBehaviour
    {
        public ToioBoard board;
        public Camera desktopCamera;
        [Header("Quest prefabs")]
        public GameObject cameraRigPrefab;
        public GameObject handPrefab;

        [NonSerialized] public Camera ViewCamera;
        [NonSerialized] public string Status;
        public Action SaveAnchor, LoadAnchor, ScanQr, ClearAnchor, ReleaseAnchor;
        public bool IsAligned { get; private set; }
        public bool HasPointer { get; private set; }
        public bool Held { get; private set; }
        public Ray Pointer { get; private set; }
        public Vector3 Tip { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR && TOIO_META_MRUK
        public static bool OnHeadset => true;
#else
        public static bool OnHeadset => false;
#endif

        void Awake()
        {
            if (desktopCamera) desktopCamera.gameObject.SetActive(!OnHeadset);
            if (!OnHeadset)
            {
                ViewCamera = desktopCamera;
                IsAligned = true;
            }
        }

        void Update()
        {
            if (OnHeadset || !ViewCamera || Mouse.current == null) return;
            var ray = ViewCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            var plane = new Plane(board.transform.up, board.transform.position);
            plane.Raycast(ray, out float distance);
            SubmitPointer(ray, Mouse.current.leftButton.isPressed, ray.GetPoint(distance));
        }

        public void SubmitPointer(Ray ray, bool held, Vector3 tip)
        {
            Pointer = ray;
            Tip = tip;
            Held = held;
            HasPointer = true;
        }

        public void ClearPointer()
        {
            HasPointer = false;
            Held = false;
        }

        public void ApplyPose(Pose pose)
        {
            board.transform.SetPositionAndRotation(pose.position, pose.rotation);
            IsAligned = true;
        }

        public void Align(Vector3 left, Vector3 right)
        {
            ReleaseAnchor?.Invoke();
            board.AlignTopEdge(left, right);
            IsAligned = true;
        }
    }
}
