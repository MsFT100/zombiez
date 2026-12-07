using System;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Zombiez.AI;

namespace Zombiez.EditorTools
{
    /// <summary>
    /// Turns the Blender level kit into prefabs and builds a test scene from them.
    /// </summary>
    public static class ObstacleLevelBuilder
    {
        private const string ModelFolder = "Assets/Models/LevelKit";
        private const string PrefabFolder = "Assets/Prefabs/LevelKit";
        private const string LayoutPath = "Assets/Editor/ObstacleLevelLayout.json";
        private const string ScenePath = "Assets/Scenes/ObstacleLevel.unity";

        [Serializable] private class Item { public string piece; public float x, y, z, rot; }
        [Serializable] private class Layout { public Item[] items; }

        [MenuItem("Zombiez/Build Obstacle Level")]
        public static void Build()
        {
            if (!Application.isBatchMode)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                if (File.Exists(ScenePath) &&
                    !EditorUtility.DisplayDialog("Rebuild level", "Replace " + ScenePath + "?", "Replace", "Cancel"))
                    return;
            }

            Layout layout = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var level = new GameObject("Level");

            foreach (Item item in layout.items)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(GetPrefab(item.piece), level.transform);
                // Blender is Z-up and right-handed: (x, y, z) becomes (-x, z, -y).
                instance.transform.SetPositionAndRotation(
                    new Vector3(-item.x, item.z, -item.y),
                    Quaternion.Euler(0f, -item.rot, 0f));
            }

            // Bake before adding characters so they don't end up in the NavMesh.
            var surface = level.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            AssetDatabase.CreateAsset(surface.navMeshData, "Assets/Scenes/ObstacleLevel-NavMesh.asset");

            GameObject player = CreatePlayer(new Vector3(0f, 0f, -12f));
            CreateZombie(new Vector3(8f, 0f, 8f), player.transform);

            Camera camera = Camera.main;
            camera.gameObject.AddComponent<TestFollowCamera>().Target = player.transform;
            camera.transform.position = player.transform.position + new Vector3(0f, 14f, -10f);
            camera.transform.LookAt(player.transform);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"Built {ScenePath} from {layout.items.Length} prefab instances.");
        }

        private static GameObject GetPrefab(string name)
        {
            string path = $"{PrefabFolder}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
                return existing; // Keeps any edits made to the prefab.

            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{name}.fbx");
            var root = new GameObject(name);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);

            foreach (MeshFilter filter in visual.GetComponentsInChildren<MeshFilter>())
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreatePlayer(Vector3 position)
        {
            var player = new GameObject("Player") { tag = "Player" };
            player.transform.position = position;

            var controller = player.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 1f, 0f);
            controller.height = 2f;
            controller.radius = 0.4f;

            player.AddComponent<PlayerHealth>();
            player.AddComponent<TestPlayerMover>();
            AddBody(player, false);
            return player;
        }

        private static void CreateZombie(Vector3 position, Transform target)
        {
            var zombie = new GameObject("Zombie");
            zombie.transform.position = position;
            zombie.AddComponent<AIController>().Target = target;

            var agent = zombie.GetComponent<NavMeshAgent>();
            agent.acceleration = 30f;
            agent.angularSpeed = 540f;

            AddBody(zombie, true);
        }

        private static void AddBody(GameObject owner, bool keepCollider)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(owner.transform, false);
            body.transform.localPosition = Vector3.up;

            if (!keepCollider)
                UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());

            // Shows which way the character faces.
            GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            UnityEngine.Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(owner.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.6f, 0.5f);
            nose.transform.localScale = new Vector3(0.2f, 0.2f, 0.3f);
        }
    }
}
