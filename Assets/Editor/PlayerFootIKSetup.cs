using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Zombiez.Player;

namespace Zombiez.EditorTools
{
    /// <summary>Adds FootIK to the third person character prefabs and enables IK Pass on their controller.</summary>
    public static class PlayerFootIKSetup
    {
        private static readonly string[] PrefabPaths =
        {
            "Assets/Prefabs/ThirdPersonController/PlayerArmature.prefab",
            "Assets/Art/SpaceRobotKyle/Prefabs/KyleRobot.prefab",
        };

        [MenuItem("Zombiez/Add Foot IK To Third Person Player")]
        private static void Setup()
        {
            foreach (string path in PrefabPaths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var player = root.GetComponentInChildren<ThirdPersonController>();
                    if (player == null || !player.TryGetComponent(out Animator animator) || !animator.isHuman)
                    {
                        Debug.LogWarning($"Skipped {path}: no Humanoid ThirdPersonController.");
                        continue;
                    }

                    if (!player.TryGetComponent(out FootIK _))
                        player.gameObject.AddComponent<FootIK>();

                    EnableIKPass(animator.runtimeAnimatorController as AnimatorController);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"Foot IK added to {path}.");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
        }

        private static void EnableIKPass(AnimatorController controller)
        {
            if (controller == null)
                return;

            // The layers property returns a copy, so assign it back.
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = true;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);
        }
    }
}
