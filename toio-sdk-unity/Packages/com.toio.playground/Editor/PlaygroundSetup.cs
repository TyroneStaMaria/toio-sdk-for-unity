using System.IO;
using toio.Simulator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace toio.Playground.Editor
{
    public sealed class PlaygroundSetup : EditorWindow
    {
        const string Folder = "Assets/ToioPlayground";
        public const string ScenePath = Folder + "/Playground.unity";
        const string Sim = "Assets/toio-sdk/Scripts/Simulator/Prefabs/";
        const string Meta = "Packages/com.meta.xr.sdk.core/Prefabs/";
        Mat.MatType mat = Mat.MatType.simple_playmat;
        Mat.DeveloperMatType index;
        RectInt custom = new(98, 142, 304, 216);
        int count = 2;
        ConnectType connection = ConnectType.Auto;
        bool bind = true;
        GameObject model;

        [MenuItem("Tools/toio/Setup", priority = 1)]
        public static void Open() => GetWindow<PlaygroundSetup>("toio Setup");

        void OnGUI()
        {
            GUILayout.Space(10);
            EditorGUILayout.LabelField("Tabletop playground", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Auto uses simulated cubes in Play Mode and real Bluetooth cubes in the standalone Quest build.", MessageType.Info);
            mat = (Mat.MatType)EditorGUILayout.EnumPopup("Position ID mat", mat);
            if (mat == Mat.MatType.developer) index = (Mat.DeveloperMatType)EditorGUILayout.EnumPopup("Sheet", index);
            if (mat == Mat.MatType.custom) custom = EditorGUILayout.RectIntField("Dot bounds", custom);
            count = EditorGUILayout.IntSlider("Cube roles", count, 1, 6);
            connection = (ConnectType)EditorGUILayout.EnumPopup("Connection", connection);
            bind = EditorGUILayout.Toggle("Claim by button", bind);
            model = (GameObject)EditorGUILayout.ObjectField("Visual prefab", model, typeof(GameObject), false);
            EditorGUILayout.HelpBox("Use a meter-scale model facing +Z. Leave it blank for the included hover bot.", MessageType.None);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Create playground scene", GUILayout.Height(32)) &&
                    EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() &&
                    (!File.Exists(ScenePath) || EditorUtility.DisplayDialog("Replace playground?",
                        "This regenerates the sample scene, block prefab and sample materials in " + Folder + ".",
                        "Regenerate", "Cancel")))
                    CreateScene(mat, index, custom, count, connection, bind, model);
                if (File.Exists(ScenePath) && GUILayout.Button("Open playground") &&
                    EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(ScenePath);
                if (GUILayout.Button("Live inspector")) EditorApplication.ExecuteMenuItem("Tools/toio/Live Inspector");
                if (AssetDatabase.LoadAssetAtPath<GameObject>(Meta + "OVRCameraRig.prefab"))
                    EditorGUILayout.HelpBox("For Quest, switch to Android and use Tools > toio > Quest > Build APK. This configures Android, OpenXR and the Bluetooth manifest.", MessageType.Info);
            }
        }

        // Also usable with -executeMethod in a new checkout.
        public static void CreateDefault() =>
            CreateScene(Mat.MatType.simple_playmat, default, default, 2, ConnectType.Auto, true, null);

        static GameObject Child(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        static GameObject Prefab(string path, Transform parent) =>
            (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), parent);

        static Material Surface(string name, Color color, bool lit = false)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find(lit ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 position,
                               Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static ToioObstacle Block(Material dark, Material orange)
        {
            var go = Child("Virtual block");
            var obstacle = go.AddComponent<ToioObstacle>();
            obstacle.size = new Vector2(.052f, .032f);
            Part(go.transform, "Body", PrimitiveType.Cube, new Vector3(0, .009f, 0),
                new Vector3(obstacle.size.x, .018f, obstacle.size.y), dark);
            for (int i = -1; i <= 1; i++)
            {
                var stripe = Part(go.transform, "Stripe", PrimitiveType.Cube, new Vector3(i * .014f, .0182f, 0),
                    new Vector3(.006f, .001f, .026f), orange);
                stripe.transform.localRotation = Quaternion.Euler(0, 17, 0);
            }
            var asset = PrefabUtility.SaveAsPrefabAsset(go, Folder + "/VirtualBlock.prefab");
            DestroyImmediate(go);
            return asset.GetComponent<ToioObstacle>();
        }

        static void CreateScene(Mat.MatType type, Mat.DeveloperMatType index, RectInt custom,
                                int count, ConnectType connection, bool bind, GameObject model)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "ToioPlayground");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = Child("toio Playground");
            var board = Child("Board", root.transform).AddComponent<ToioBoard>();
            board.matType = type;
            board.developerMatType = index;
            if (type == Mat.MatType.custom) board.customRect = custom;
            var manager = root.AddComponent<ToioManager>();
            manager.board = board;
            manager.actors = new ToioActor[count];
            manager.connectType = connection;
            manager.bindByButton = bind;

            var stage = manager.simulationRoot = Child("Simulation", board.transform);
            var mat = Prefab(Sim + "Mat.prefab", stage.transform).GetComponent<Mat>();
            mat.matType = type;
            mat.developerMatType = index;
            mat.xMinCustom = custom.xMin;
            mat.yMinCustom = custom.yMin;
            mat.xMaxCustom = custom.xMax;
            mat.yMaxCustom = custom.yMax;
            PrefabUtility.RecordPrefabInstancePropertyModifications(mat);

            var setup = root.AddComponent<ToioMRSetup>();
            setup.board = board;
            setup.cameraRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Meta + "OVRCameraRig.prefab");
            setup.handPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Meta + "OVRHandPrefab.prefab");
            var camera = setup.desktopCamera = Child("Desktop camera", root.transform).AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.gameObject.AddComponent<AudioListener>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(27, 41, 55, 255);
            camera.nearClipPlane = .01f;
            camera.farClipPlane = 10;
            var size = board.SizeMeters;
            camera.orthographicSize = Mathf.Max(size.y * .60f, size.x * .48f);
            camera.transform.rotation = Quaternion.Euler(65, 0, 0);
            camera.transform.position = new Vector3(camera.orthographicSize * .46f, 0, 0) - camera.transform.forward;
            var light = Child("Table light", root.transform).AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = .65f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(52, -35, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.32f, .38f, .48f);

            var dark = Surface("Graphite", new Color32(19, 35, 52, 255), true);
            var porcelain = Surface("Porcelain", new Color32(227, 238, 248, 255), true);
            var ink = Surface("Ink", Color.white);
            var sky = Surface("Lagoon", new Color32(0, 183, 202, 255));
            var orange = Surface("Tangerine", new Color32(255, 132, 65, 255));
            var mint = Surface("Beacon", new Color32(38, 217, 137, 255));
            for (int i = 0; i < count; i++)
            {
                var accent = i % 2 == 0 ? sky : orange;
                var position = new Vector3(((i % 3) - (Mathf.Min(3, count) - 1) / 2f) * .085f,
                    .001f, -size.y * .22f + i / 3 * .074f);
                var cube = Prefab(Sim + "Cube.prefab", stage.transform);
                cube.name = "Sim Cube " + (i + 1);
                cube.transform.localPosition = position;
                cube.GetComponent<CubeInteraction>().enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(cube.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(cube.GetComponent<CubeInteraction>());

                var actor = manager.actors[i] = Child("Rover " + (i + 1), board.transform).AddComponent<ToioActor>();
                actor.manager = manager;
                actor.role = actor.name;
                actor.color = accent.color;
                actor.transform.localPosition = position;
                actor.visual = Child("Visual", actor.transform);
                var visual = actor.visual.transform;
                if (model) PrefabUtility.InstantiatePrefab(model, visual);
                else
                {
                    Part(visual, "Shell", PrimitiveType.Sphere, new Vector3(0, .047f, 0),
                        new Vector3(.041f, .030f, .032f), porcelain);
                    var face = Child("Face", visual).transform;
                    face.localPosition = new Vector3(0, .047f, 0);
                    face.localRotation = Quaternion.Euler(-62, 0, 0);
                    Part(face, "Visor", PrimitiveType.Sphere, new Vector3(0, 0, .010f),
                        new Vector3(.035f, .025f, .018f), dark);
                    foreach (int side in new[] { -1, 1 })
                    {
                        Part(face, "Eye", PrimitiveType.Sphere, new Vector3(side * .006f, 0, .018f),
                            new Vector3(.005f, .009f, .005f), accent);
                        Part(visual, "Fin", PrimitiveType.Sphere, new Vector3(side * .020f, .044f, 0),
                            new Vector3(.007f, .017f, .014f), accent);
                    }
                }
                Part(visual, "Heading", PrimitiveType.Cube, new Vector3(0, .002f, .031f),
                    new Vector3(.006f, .002f, .014f), accent);
            }

            var demo = root.AddComponent<ToioPlayground>();
            demo.manager = manager;
            demo.setup = setup;
            demo.lineMaterial = ink;
            demo.blockPrefab = Block(dark, orange);
            demo.group = root.AddComponent<ToioGroup>();
            demo.group.actors = manager.actors;
            demo.recorder = root.AddComponent<ToioRecorder>();
            demo.recorder.manager = manager;
            demo.route = Child("Example path", board.transform).AddComponent<ToioPath>();
            demo.route.board = board;
            demo.route.actor = manager.actors[0];
            var r = board.PlayableRect;
            demo.route.points = new[] { r.center, r.center + new Vector2(-r.width * .31f, -r.height * .30f),
                r.center + new Vector2(r.width * .31f, -r.height * .30f) };
            var zone = demo.checkpoint = Child("Checkpoint", board.transform).AddComponent<ToioTrigger>();
            zone.manager = manager;
            zone.radius = .032f;
            zone.transform.position = board.MatToWorld(demo.route.points[^1]);
            Part(zone.transform, "Outer pad", PrimitiveType.Cylinder, new Vector3(0, .001f, 0),
                new Vector3(.064f, .0005f, .064f), mint);
            Part(zone.transform, "Inset", PrimitiveType.Cylinder, new Vector3(0, .0018f, 0),
                new Vector3(.053f, .00025f, .053f), dark);
            Part(zone.transform, "Center", PrimitiveType.Cylinder, new Vector3(0, .0025f, 0),
                new Vector3(.022f, .00025f, .022f), mint);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save " + ScenePath);
            Selection.activeObject = root;
            Debug.Log("Playground ready. Enter Play Mode or build the Quest APK.");
        }
    }
}
