using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.Android;

namespace toio.Playground
{
    internal sealed class QuestAlignment : MonoBehaviour
    {
        const string AnchorKey = "toio.playground.boardAnchor";
        const string QrPayload = "TOIO-PLAYGROUND";
        const float QrOffsetMeters = 0.06f;

        ToioMRSetup setup;
        OVRSpatialAnchor anchor;
        bool busy, cancelled;
        MRUK mruk;
        PermissionCallbacks permission;
        float scanDeadline;
        readonly List<MRUKTrackable> markers = new();

        internal void Initialize(ToioMRSetup setup)
        {
            this.setup = setup;
            setup.SaveAnchor = () => Run(Save);
            setup.LoadAnchor = () => Run(Load);
            setup.ClearAnchor = () => Run(Clear);
            setup.ReleaseAnchor = Release;
            setup.ScanQr = ScanQr;
        }

        void LateUpdate()
        {
            if (anchor && anchor.IsTracked)
                setup.ApplyPose(new Pose(anchor.transform.position, anchor.transform.rotation));

            if (scanDeadline == 0) return;
            if (Time.unscaledTime >= scanDeadline)
            {
                var message = permission != null ? "Allow spatial data and retry." : $"No {QrPayload} QR found. Retry or align manually.";
                StopScan();
                setup.Status = message;
                return;
            }
            if (permission != null) return;

            mruk.GetTrackables(markers);
            foreach (var marker in markers)
            {
                if (!marker.IsTracked || marker.TrackableType != OVRAnchor.TrackableType.QRCode
                    || marker.MarkerPayloadString != QrPayload) continue;

                // Print face up, centered 60 mm past the top edge, with the QR top pointing away from the board.
                var qr = marker.transform;
                var center = qr.TransformPoint(marker.PlaneRect?.center ?? Vector2.zero);
                var forward = Vector3.ProjectOnPlane(qr.up, Vector3.up).normalized;
                if (Mathf.Abs(qr.forward.y) < 0.9f) continue; // Require a horizontal marker.
                var position = center - forward * (setup.board.SizeMeters.y * 0.5f + QrOffsetMeters);
                Release();
                setup.ApplyPose(new Pose(position, Quaternion.LookRotation(forward)));
                setup.Status = "QR aligned. Check the corners before saving.";
                return;
            }
        }

        void ScanQr()
        {
            if (busy || permission != null) return;
            if (Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
            {
                StartScan();
                return;
            }

            setup.Status = "Allow spatial data to scan the board QR.";
            scanDeadline = Time.unscaledTime + 30f;
            var callbacks = permission = new PermissionCallbacks();
            callbacks.PermissionGranted += _ =>
            {
                if (!this || permission != callbacks) return;
                StopScan();
                StartScan();
            };
            callbacks.PermissionDenied += _ =>
            {
                if (!this || permission != callbacks) return;
                StopScan();
                setup.Status = "Spatial data denied. Allow it in Settings or align manually.";
            };
            Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission, callbacks);
        }

        void StartScan()
        {
            if (!mruk)
            {
                var host = new GameObject("Toio QR tracker");
                host.transform.SetParent(transform, false);
                host.SetActive(false);
                mruk = host.AddComponent<MRUK>();
                mruk.EnableWorldLock = false;
                mruk.SceneSettings = new MRUK.MRUKSettings { LoadSceneOnStartup = false };
                mruk.SceneSettings.TrackableRemoved.AddListener(t => Destroy(t.gameObject));
                host.SetActive(true);
            }
            if (!mruk.QRCodeTrackingSupported)
            {
                setup.Status = "QR tracking unavailable. Align manually.";
                return;
            }
            mruk.SceneSettings.TrackerConfiguration = new OVRAnchor.TrackerConfiguration { QRCodeTrackingEnabled = true };
            scanDeadline = Time.unscaledTime + 30f;
            setup.Status = $"Look at the {QrPayload} QR above the board.";
        }

        void StopScan()
        {
            permission = null;
            scanDeadline = 0;
            if (mruk) mruk.SceneSettings.TrackerConfiguration = default;
        }

        void Release()
        {
            StopScan();
            cancelled = true;
            if (anchor) Destroy(anchor.gameObject);
            anchor = null;
        }

        async void Run(Func<Task<string>> operation)
        {
            if (busy) return;
            StopScan();
            busy = true;
            cancelled = false;
            try
            {
                var status = await operation();
                if (this && !cancelled) setup.Status = status;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this && !cancelled) setup.Status = "Anchor operation failed. Retry or align manually.";
            }
            finally
            {
                busy = false;
            }
        }

        static async Task<bool> Erase(Guid id) =>
            (await OVRAnchor.EraseAsync(Array.Empty<OVRAnchor>(), new[] { id })).Success;

        async Task<string> Save()
        {
            if (!setup.IsAligned) return "Align the board before saving.";
            if (anchor) return "Already using the saved anchor.";
            setup.Status = "Saving board anchor...";
            var board = setup.board.transform;
            var candidate = new GameObject("Toio board anchor");
            candidate.transform.SetPositionAndRotation(board.position, board.rotation);
            try
            {
                var spatial = candidate.AddComponent<OVRSpatialAnchor>();
                if (!await spatial.WhenLocalizedAsync() || cancelled) return "Could not locate the board anchor.";
                var result = await spatial.SaveAnchorAsync();
                if (!result.Success) return $"Anchor save failed ({result.Status}).";
                if (cancelled)
                {
                    await spatial.EraseAnchorAsync();
                    return null;
                }

                anchor = spatial;
                var previous = PlayerPrefs.GetString(AnchorKey);
                PlayerPrefs.SetString(AnchorKey, anchor.Uuid.ToString());
                PlayerPrefs.Save();
                if (Guid.TryParse(previous, out var id) && id != anchor.Uuid && !await Erase(id))
                    return "Saved new anchor. Could not erase the old one.";
                return "Board anchor saved on this headset.";
            }
            finally
            {
                if (candidate && (!anchor || anchor.gameObject != candidate)) Destroy(candidate);
            }
        }

        async Task<string> Load()
        {
            if (anchor) return "Already using the saved anchor.";
            if (!Guid.TryParse(PlayerPrefs.GetString(AnchorKey), out var id)) return "No saved board anchor.";
            setup.Status = "Locating board anchor...";
            var matches = new List<OVRSpatialAnchor.UnboundAnchor>();
            var result = await OVRSpatialAnchor.LoadUnboundAnchorsAsync(new[] { id }, matches);
            if (cancelled || !result.Success || matches.Count == 0) return "Board anchor not found.";
            var match = matches[0];
            if ((!match.Localized && !await match.LocalizeAsync(15)) || cancelled || !match.TryGetPose(out var pose))
                return "Cannot locate anchor. Look around the board and retry.";

            var candidate = new GameObject("Toio board anchor");
            try
            {
                var spatial = candidate.AddComponent<OVRSpatialAnchor>();
                match.BindTo(spatial);
                anchor = spatial;
            }
            catch
            {
                Destroy(candidate);
                throw;
            }
            setup.ApplyPose(pose);
            return "Board anchor loaded.";
        }

        async Task<string> Clear()
        {
            if (Guid.TryParse(PlayerPrefs.GetString(AnchorKey), out var id) && !await Erase(id))
                return "Could not erase anchor. Retry.";
            PlayerPrefs.DeleteKey(AnchorKey);
            PlayerPrefs.Save();
            if (anchor) Destroy(anchor.gameObject);
            anchor = null;
            return "Board anchor cleared.";
        }

        void OnDestroy()
        {
            Release();
            if (!setup) return;
            setup.SaveAnchor = setup.LoadAnchor = setup.ClearAnchor = setup.ReleaseAnchor = setup.ScanQr = null;
        }
    }
}
