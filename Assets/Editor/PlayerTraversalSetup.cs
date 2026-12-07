using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Zombiez.Player;

namespace Zombiez.EditorTools
{
    /// <summary>Adds strafing and traversal to the classic third person animator and puts it on the player prefabs.</summary>
    public static class PlayerTraversalSetup
    {
        private const string Folder = "Assets/Art/ThirdPersonController/Character/Animations/";
        private const string ControllerPath =
            "Assets/Art/ThirdPersonController/Character/Standard/ThirdPersonAnimatorController.controller";

        private static readonly string[] TraversalClips = { "Step_Up_Low", "Vault_Over", "Climb_Up", "Running_Vault" };

        // Direction suffix and its unit vector (x = right, y = forward).
        private static readonly (string Name, Vector2 Direction)[] Directions =
        {
            ("F", new Vector2(0f, 1f)), ("FR", new Vector2(0.707f, 0.707f)),
            ("R", new Vector2(1f, 0f)), ("BR", new Vector2(0.707f, -0.707f)),
            ("B", new Vector2(0f, -1f)), ("BL", new Vector2(-0.707f, -0.707f)),
            ("L", new Vector2(-1f, 0f)), ("FL", new Vector2(-0.707f, 0.707f)),
        };

        private static readonly string[] PrefabPaths =
        {
            "Assets/Prefabs/ThirdPersonController/PlayerArmature.prefab",
            "Assets/Art/SpaceRobotKyle/Prefabs/KyleRobot.prefab",
        };

        [MenuItem("Zombiez/Setup Player Traversal")]
        private static void Setup()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            AnimatorStateMachine root = controller.layers[0].stateMachine;

            AnimatorState grounded = Find(root, "Grounded");
            AnimatorState crouching = Find(root, "Crouching");
            AnimatorState airborne = Find(root, "Airborne");

            RemoveGenerated(controller, root);

            AddParameter(controller, "MoveX", AnimatorControllerParameterType.Float);
            AddParameter(controller, "MoveY", AnimatorControllerParameterType.Float);
            AddParameter(controller, "Strafe", AnimatorControllerParameterType.Bool);

            AnimatorState strafe = root.AddState("Strafe");
            BlendTree standingTree = NewTree(controller, "Standing 8-Way");
            standingTree.AddChild(Load(Folder + "Stand--Idle.anim.fbx"), Vector2.zero);
            AddRing(standingTree, "Strafe_Walk_", Load(Folder + "Locomotion--Walk_N.anim.fbx"), 2f);
            AddRing(standingTree, "Strafe_Run_", Load(Folder + "Locomotion--Run_N.anim.fbx"), 5.335f);
            strafe.motion = standingTree;

            AnimatorState strafeCrouch = root.AddState("Strafe Crouch");
            BlendTree crouchTree = NewTree(controller, "Crouch 8-Way");
            crouchTree.AddChild(Custom("Crouch_Idle"), Vector2.zero);
            // 0.85 matches ThirdPersonController.CrouchSpeed.
            AddRing(crouchTree, "Strafe_Crouch_", Custom("Crouch_Walk"), 0.85f);
            strafeCrouch.motion = crouchTree;

            strafe.iKOnFeet = true;
            strafeCrouch.iKOnFeet = true;

            Link(grounded, strafe, "Strafe", true);
            Link(strafe, grounded, "Strafe", false);
            Link(crouching, strafeCrouch, "Strafe", true);
            Link(strafeCrouch, crouching, "Strafe", false);
            Link(strafe, strafeCrouch, "Crouch", true);
            Link(strafeCrouch, strafe, "Crouch", false);
            Link(strafe, airborne, "OnGround", false);

            AnimatorStateMachine traversal = root.AddStateMachine("Traversal");
            foreach (string name in TraversalClips)
                traversal.AddState(name).motion = Custom(name);

            // IK Pass lets FootIK work. The layers property returns a copy.
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = true;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);

            foreach (string path in PrefabPaths)
                AddToPrefab(path, controller);

            AssetDatabase.SaveAssets();
            Debug.Log("Player now uses the classic third person animator.");
        }

        private static AnimatorState Find(AnimatorStateMachine machine, string name) =>
            machine.states.Select(c => c.state).First(state => state.name == name);

        private static void Link(AnimatorState from, AnimatorState to, string parameter, bool value)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameter);
            transition.hasExitTime = false;
            transition.duration = 0.15f;
        }

        /// <summary>Removes what an earlier run added, leaving the original states alone.</summary>
        private static void RemoveGenerated(AnimatorController controller, AnimatorStateMachine root)
        {
            foreach (ChildAnimatorState child in root.states)
            {
                if (child.state.name.StartsWith("Strafe"))
                    root.RemoveState(child.state);
            }

            foreach (ChildAnimatorStateMachine child in root.stateMachines)
            {
                if (child.stateMachine.name == "Traversal")
                    root.RemoveStateMachine(child.stateMachine);
            }

            foreach (BlendTree tree in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>())
            {
                if (tree.name == "Standing 8-Way" || tree.name == "Crouch 8-Way")
                    Object.DestroyImmediate(tree, true);
            }
        }

        private static void AddParameter(
            AnimatorController controller, string name, AnimatorControllerParameterType type)
        {
            if (controller.parameters.All(p => p.name != name))
                controller.AddParameter(name, type);
        }

        private static BlendTree NewTree(AnimatorController controller, string name)
        {
            var tree = new BlendTree
            {
                name = name,
                hideFlags = HideFlags.HideInHierarchy,
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            return tree;
        }

        private static void AddRing(BlendTree tree, string prefix, AnimationClip forward, float speed)
        {
            foreach ((string name, Vector2 direction) in Directions)
                tree.AddChild(name == "F" ? forward : Custom(prefix + name), direction * speed);
        }

        private static AnimationClip Custom(string name) => Load($"{Folder}Custom/{name}.fbx");

        private static AnimationClip Load(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .First(c => !c.name.StartsWith("__preview__"));

        private static void AddToPrefab(string path, RuntimeAnimatorController controller)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var player = root.GetComponentInChildren<ThirdPersonController>();
                if (player == null)
                    return;

                if (!player.TryGetComponent(out PlayerTraversal _))
                    player.gameObject.AddComponent<PlayerTraversal>();

                if (!player.TryGetComponent(out FootIK _))
                    player.gameObject.AddComponent<FootIK>();

                player.GetComponent<Animator>().runtimeAnimatorController = controller;

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
