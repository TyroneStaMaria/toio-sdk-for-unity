using UnityEngine;

// No scene component references this optional assembly.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace toio.Playground
{
    internal sealed class ToioQuest : MonoBehaviour
    {
        // Approximate front contact point relative to the Touch Plus tracking origin.
        const float ControllerTipMeters = 0.055f;

        ToioMRSetup setup;
        OVRCameraRig rig;
        OVRHand left, right;
        bool useLeft;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            var setup = FindFirstObjectByType<ToioMRSetup>();
            if (!setup || !setup.isActiveAndEnabled) return;
            if (!setup.cameraRigPrefab || !setup.handPrefab || !setup.board)
            {
                setup.Status = "Assign the board, OVRCameraRig and OVRHandPrefab.";
                return;
            }

            var root = new GameObject("Toio Quest");
            root.SetActive(false);
            var quest = root.AddComponent<ToioQuest>();
            quest.setup = setup;
            var cameraRig = Instantiate(setup.cameraRigPrefab, root.transform);
            quest.rig = cameraRig.GetComponent<OVRCameraRig>();
            var manager = cameraRig.GetComponent<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;
            cameraRig.AddComponent<OVRPassthroughLayer>(); // v210 uses an underlay.
            quest.left = quest.CreateHand(OVRHand.Hand.HandLeft);
            quest.right = quest.CreateHand(OVRHand.Hand.HandRight);
            root.SetActive(true);

            var rig = quest.rig;
            quest.left.transform.SetParent(rig.leftHandAnchor, false);
            quest.right.transform.SetParent(rig.rightHandAnchor, false);
            quest.left.PointerPose.SetParent(rig.trackingSpace, false);
            quest.right.PointerPose.SetParent(rig.trackingSpace, false);
            setup.ViewCamera = rig.centerEyeAnchor.GetComponent<Camera>();
            setup.ViewCamera.clearFlags = CameraClearFlags.SolidColor;
            setup.ViewCamera.backgroundColor = Color.clear;
            root.AddComponent<QuestAlignment>().Initialize(setup);
        }

        OVRHand CreateHand(OVRHand.Hand side)
        {
            var hand = Instantiate(setup.handPrefab, transform).GetComponent<OVRHand>();
            // v210 exposes HandType only through serialization. Sync mesh and skeleton before Awake.
            JsonUtility.FromJsonOverwrite("{\"HandType\":" + (int)side + "}", hand);
            hand.OnValidate();
            return hand;
        }

        void LateUpdate()
        {
            var r = ReadPointer(right, OVRInput.Controller.RTouch, rig.rightControllerAnchor);
            var l = ReadPointer(left, OVRInput.Controller.LTouch, rig.leftControllerAnchor);
            if (!l.HasValue && !r.HasValue)
            {
                setup.ClearPointer();
                return;
            }

            // Keep hovering with the last active side when both triggers are released.
            if (!r.HasValue || !l.HasValue) useLeft = l.HasValue;
            else if (l.Value.held != r.Value.held) useLeft = l.Value.held;
            var pointer = (useLeft ? l : r).Value;
            setup.SubmitPointer(pointer.ray, pointer.held, pointer.tip);
        }

        static (Ray ray, bool held, Vector3 tip)? ReadPointer(
            OVRHand hand, OVRInput.Controller controller, Transform anchor)
        {
            if (hand.IsTracked && hand.IsDataValid && hand.IsPointerPoseValid && !hand.IsSystemGestureInProgress)
            {
                var pose = hand.PointerPose;
                var skeleton = hand.GetComponent<OVRSkeleton>();
                var type = skeleton.GetSkeletonType();
                bool openXR = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
                var index = openXR ? OVRSkeleton.BoneId.XRHand_IndexTip : OVRSkeleton.BoneId.Hand_IndexTip;
                if (!skeleton.IsDataValid || skeleton.Bones.Count <= (int)index) return null;
                return (new Ray(pose.position, pose.forward), hand.GetFingerIsPinching(OVRHand.HandFinger.Index),
                    skeleton.Bones[(int)index].Transform.position);
            }

            if (!OVRInput.IsControllerConnected(controller) || !OVRInput.GetControllerPositionTracked(controller)
                || !OVRInput.GetControllerOrientationTracked(controller)) return null;
            var ray = new Ray(anchor.position, anchor.forward);
            return (ray, OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, controller), ray.GetPoint(ControllerTipMeters));
        }
    }
}
