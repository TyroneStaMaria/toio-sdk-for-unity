# toio Playground

Drive two cubes from a Unity scene, then use the same scene on a standalone Meta Quest 3 or 3S. The headset talks to the cubes over Bluetooth. The mat supplies each cube's coordinates and heading. Aligning the virtual board places those coordinates on your table.

## Run the simulator

1. Open the [Unity project](../toio-sdk-unity) in Unity Hub. The project pins Unity 6000.3.14f1. Git must be on your PATH for UniTask.
2. Open [Assets/ToioPlayground/Playground.unity](../toio-sdk-unity/Assets/ToioPlayground/Playground.unity) and press **Play**. Leave the connection set to **Auto**.
3. Wait for **2 connected**. Select a rover, then click the green checkpoint or choose **Run path** to drive the example route. Press **Space** or choose **Stop all** to halt the cubes.

![Unity simulator recording a two-rover session. The selected rover follows the orange route to the green checkpoint.](res/main/toio-playground.png)

Open **Tools → toio → Live Inspector** in Play Mode to switch between simulated and physical cubes, inspect poses and battery levels, read supported motor speeds, set an LED or click the miniature mat to move a selected role.

To use a different mat, choose **Tools → toio → Setup**. Select the Position ID mat or enter custom dot bounds as `x, y, width, height`. Pick one to six roles, then choose **Create playground scene**. Regenerating replaces the demo scene, sample materials and block prefab after confirmation. Duplicate your edited scene first if you want to keep it.

## Run on Quest 3 or 3S

The supplied scene expects the **simple play mat** and two toio Core Cubes. For a one-cube experiment, choose one role in Setup before building. Place the mat on a level table with its printed area fully supported. Turn on the cubes and release any connection from another app.

1. Install Android Build Support, the SDK, NDK and OpenJDK through Unity Hub. Switch to Android in **File → Build Profiles**.
2. Open and save your experiment, then choose **Tools → toio → Quest → Build APK**. It builds the active scene if it contains `ToioMRSetup` and falls back to the supplied Playground otherwise. This also runs **Configure Android**, which edits the project's player, OpenXR, Meta settings and Android manifest. It sets the product name to **toio Playground**, selects ARM64, IL2CPP and Vulkan, and uses the app ID `com.toio.research.playground`. The build preserves the SDK's Bluetooth permissions.
3. With headset developer mode and USB debugging enabled, authorize the computer and install the APK. From the Unity project directory, run `adb install -r Builds/ToioPlayground.apk`. You can also install it with Meta Quest Developer Hub. Launch it from **Unknown Sources**. No computer connection is needed during the experiment.
4. Allow the [Nearby devices permission](https://developer.android.com/develop/connectivity/bluetooth/bt-permissions) so the headset can scan for and connect to cubes. Use either a controller trigger or an index finger pinch to choose controls.
5. Align the mat using one of the methods below. Check that the outline meets all four corners of the printed play area, then select **Use this board**.
6. White LEDs indicate cubes waiting for a role. Press the first physical cube's button to assign Rover 1, then the second for Rover 2. The LED changes to the role color. **Claim next** uses the next waiting cube. **Connect** starts a fresh scan.

### Align the mat

| Method | What to do |
| --- | --- |
| **Touch two corners** | Touch the far left corner of the printed area with your controller tip or tracked fingertip. Squeeze the trigger or pinch, release, then repeat at the far right. Keep the same grip for both points. The app assumes a horizontal mat and uses the selected mat's physical size. The controller tip is estimated 55 mm in front of the tracking origin. |
| **Scan board QR** | Print the [board marker](ToioBoardMarker.pdf) at 100%, trim it and align its lower tick with the midpoint of the far edge. Keep the QR face up, with its center 60 mm beyond the edge and the arrow pointing away. Allow spatial data and look at the code. This uses [Meta MR Utility Kit QR detection](https://developers.meta.com/vr/documentation/unity/unity-mr-utility-kit-qrcode-detection/) and the payload `TOIO-PLAYGROUND`. |
| **Save / Load** | After checking the outline, choose **Save** on the alignment panel to store one [local spatial anchor](https://developers.meta.com/vr/documentation/unity/unity-spatial-anchors-best-practices/). Choose **Load** next time if the mat stayed in place. **Forget saved position** removes it. |

If you move the mat, choose **Align board** and repeat alignment. The printed QR places the board. Each cube still needs a [Position ID mat](https://toio.github.io/toio-spec/en/docs/ble_id/) to track its own motion.

## Interact and record

| Control | Action |
| --- | --- |
| **Move** | Tap a tracked rover or cycle the role button. Point at a destination and click, squeeze or pinch. Hold and drag the rover to make it follow the pointer. |
| **Draw** | Hold while tracing a route. Release to drive it. **Run path** repeats the latest route. |
| **Block** | Add or remove a striped virtual obstacle. The SDK navigator steers around its edges. **Clear marks** clears placed blocks and hides the drawn trail. |
| **Select all** | Cycle through line, circle and grid, then point at the formation center. Three or more cubes make the differences easier to see. |
| **Record / Save** | Capture mat coordinates, heading, tracking and button states at 10 Hz plus button transitions. Each recording gets a timestamped JSON file in `Application.persistentDataPath`. |
| **Replay** | Disconnect the cubes and play the last session as visual motion. Choose **Connect** to drive again. **Live Inspector → Open JSON** loads older recordings. Keep the same actor order and mat profile because recordings use the role index and mat dots. |

### Bring a Quest recording into Unity

Save the recording, reconnect the headset over USB and authorize debugging. List the files in [Unity's Android data folder](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/application/persistentdatapath), then replace `FILENAME.json` with the saved name in the [adb pull command](https://developer.android.com/tools/adb#copyfiles).

```sh
adb shell ls /sdcard/Android/data/com.toio.research.playground/files/
adb pull /sdcard/Android/data/com.toio.research.playground/files/FILENAME.json .
```

Open the matching scene in Play Mode. Choose **Tools → toio → Live Inspector → Open JSON**, select the downloaded file and press **Replay**.

## Adapt the scene

Choose **Board → Example path** in the Hierarchy and drag its numbered points in Scene view. Use **Add point**, **Remove last** and **Loop** in the Inspector. Move **Checkpoint** to change the goal. Connect its `ToioTrigger.onEnter` event to your own response. Distances in the scene use meters.

Replace a rover's **Visual** children or supply a visual prefab in Setup. Use a meter-scale model facing local +Z. Keep **Board** at unit scale with its pivot at the center. The board maps the top edge to local +Z and mat right to +X. Use `MatToWorld` and `WorldToMat` for conversion.

For a scripted movement, attach this component, assign the rover and a target inside the playable area, then connect the rover's `onPressed` event to `Go`.

```csharp
using Cysharp.Threading.Tasks;
using toio.Playground;
using UnityEngine;

public class CheckpointRun : MonoBehaviour
{
    public ToioActor rover;
    public Transform goal;

    public void Go() => Drive().Forget();

    async UniTask Drive()
    {
        if (!rover.IsConnected || !rover.IsTracked) return;
        rover.SetColor(Color.cyan);
        await rover.MoveTo(goal.position);
        await rover.RotateTo(90);
        rover.SetColor(Color.green);
    }
}
```

`MoveTo` accepts a world position. `RotateTo` accepts mat degrees, clockwise from the right edge. A new command, loss of tracking or `Stop()` cancels the previous move. Use `Follow(Transform)` for a moving target or `Patrol(Vector3[], bool)` for a world-space route. Inspector events can call `MoveToPoint`, `RotateToDegrees`, `Follow` or `Stop` directly. For lower-level tasks each actor exposes the SDK's `Cube`, `Handle` and `Navigator`.

The [embedded playground package](../toio-sdk-unity/Packages/com.toio.playground) uses the existing SDK in `Assets/toio-sdk`, UniTask, Unity Input System, uGUI and URP. The project includes Meta XR Core and MR Utility Kit 210, XR Plug-in Management 4.6.1 and OpenXR 1.18.1. Vendor-specific code lives in the separate Quest assemblies. Keep the existing SDK and Bluetooth plug-in when copying the playground to another project.
