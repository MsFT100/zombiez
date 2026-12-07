using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Zombiez.Player;

namespace Zombiez.EditorTools
{
    /// <summary>Builds the 8-way blend trees, groups the player's animator states and adds PlayerTraversal.</summary>
    public static class PlayerTraversalSetup
    {
        private const string Folder = "Assets/Art/ThirdPersonController/Character/Animations/";
        private const string ControllerPath = Folder + "StarterAssetsThirdPerson.controller";

        private static readonly (string Group, string[] States)[] Groups =
        {
            ("Crouch", new[] { "Stand_To_Crouch", "Crouch_To_Stand", "Crouch_Turn_Left_90", "Crouch_Turn_Right_90" }),
            ("Turns", new[] { "Turn_Left_90", "Turn_Right_90", "Turn_Left_180", "Turn_Right_180" }),
            ("Traversal", new[] { "Step_Up_Low", "Vault_Over", "Climb_Up", "Running_Vault" }),
        };

        // Direction suffix and its unit vector (x = right, y = forward).
        private static readonly (string Name, Vector2 Direction)[] Directions =
        {
            ("F", new Vector2(0f, 1f)), ("FR", new Vector2(0.707f, 0.707f)),
            ("R", new Vector2(1f, 0f)), ("BR", new Vector2(0.707f, -0.707f)),
            ("B", new Vector2(0f, -1f)), ("BL", new Vector2(-0.707f, -0.707f)),
            ("L", new Vector2(-1f, 0f)), ("FL", new Vector2(-0.707f, 0.707f)),
        };

        private static readonly string[] JumpStates = { "JumpStart", "InAir", "JumpLand" };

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

            AnimatorState standing = root.states.Select(c => c.state)
                .First(state => state.name == "Idle Walk Run Blend");

            RemoveGenerated(root);
            AddParameter(controller, "MoveX");
            AddParameter(controller, "MoveY");

            // Standing 8-way: idle in the middle, a walk ring and a run ring.
            Motion oldStanding = standing.motion;
            BlendTree tree = NewTree(controller, "Standing 8-Way");
            tree.AddChild(Load(Folder + "Stand--Idle.anim.fbx"), Vector2.zero);
            AddRing(tree, "Strafe_Walk_", Load(Folder + "Locomotion--Walk_N.anim.fbx"), 2f);
            AddRing(tree, "Strafe_Run_", Load(Folder + "Locomotion--Run_N.anim.fbx"), 5.335f);
            standing.motion = tree;
            standing.iKOnFeet = true;
            if (oldStanding is BlendTree old)
                Object.DestroyImmediate(old, true);

            foreach ((string group, string[] states) in Groups)
            {
                AnimatorStateMachine machine = root.AddStateMachine(group);

                if (group == "Crouch")
                {
                    AnimatorState crouch = machine.AddState("Crouch Locomotion");
                    BlendTree crouchTree = NewTree(controller, "Crouch 8-Way");
                    crouchTree.AddChild(Custom("Crouch_Idle"), Vector2.zero);
                    // 0.85 matches PlayerTraversal.CrouchSpeed.
                    AddRing(crouchTree, "Strafe_Crouch_", Custom("Crouch_Walk"), 0.85f);
                    crouch.motion = crouchTree;
                    crouch.iKOnFeet = true;
                }

                foreach (string name in states)
                    machine.AddState(name).motion = Custom(name);
            }

            MoveJumpStates(root);
            root.defaultState = standing;
            RemoveUnusedTrees(root);
            EditorUtility.SetDirty(controller);

            foreach (string path in PrefabPaths)
                AddToPrefab(path);

            AssetDatabase.SaveAssets();
            Debug.Log("Player animator organised and traversal connected.");
        }

        /// <summary>Removes what earlier runs added, so the command can be run again.</summary>
        private static void RemoveGenerated(AnimatorStateMachine root)
        {
            // States from the first version sat loose in the base layer.
            var loose = Groups.SelectMany(g => g.States)
                .Concat(new[] { "Crouch Locomotion", "Walk_Start", "Walk_Stop", "Run_Stop" })
                .ToArray();

            foreach (ChildAnimatorState child in root.states)
            {
                if (loose.Contains(child.state.name))
                    root.RemoveState(child.state);
            }

            foreach (ChildAnimatorStateMachine child in root.stateMachines)
            {
                if (child.stateMachine.name == "Jump")
                {
                    // Bring the jump states home before removing their folder.
                    root.states = root.states.Concat(child.stateMachine.states).ToArray();
                    child.stateMachine.states = new ChildAnimatorState[0];
                }
                else if (!Groups.Any(g => g.Group == child.stateMachine.name))
                {
                    continue;
                }

                root.RemoveStateMachine(child.stateMachine);
            }
        }

        // Moving the entries (rather than recreating the states) keeps their transitions.
        private static void MoveJumpStates(AnimatorStateMachine root)
        {
            ChildAnimatorState[] jumps = root.states.Where(c => JumpStates.Contains(c.state.name)).ToArray();
            AnimatorStateMachine jump = root.AddStateMachine("Jump");
            root.states = root.states.Where(c => !JumpStates.Contains(c.state.name)).ToArray();
            jump.states = jumps;
            EditorUtility.SetDirty(root);
            EditorUtility.SetDirty(jump);
        }

        private static void AddParameter(AnimatorController controller, string name)
        {
            if (controller.parameters.All(p => p.name != name))
                controller.AddParameter(name, AnimatorControllerParameterType.Float);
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

        private static void RemoveUnusedTrees(AnimatorStateMachine root)
        {
            var used = root.states.Concat(root.stateMachines.SelectMany(m => m.stateMachine.states))
                .Select(c => c.state.motion)
                .ToArray();

            foreach (BlendTree tree in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>())
            {
                if (!used.Contains(tree))
                    Object.DestroyImmediate(tree, true);
            }
        }

        private static AnimationClip Custom(string name) => Load($"{Folder}Custom/{name}.fbx");

        private static AnimationClip Load(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .First(c => !c.name.StartsWith("__preview__"));

        private static void AddToPrefab(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var player = root.GetComponentInChildren<ThirdPersonController>();
                if (player == null)
                    return;

                if (!player.TryGetComponent(out PlayerTraversal _))
                    player.gameObject.AddComponent<PlayerTraversal>();

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
