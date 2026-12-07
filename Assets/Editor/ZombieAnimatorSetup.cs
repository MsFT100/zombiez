using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Zombiez.AI;

namespace Zombiez.EditorTools
{
    /// <summary>Builds ZombieAnimator.controller and hooks it up to the zombies in the open scene.</summary>
    public static class ZombieAnimatorSetup
    {
        private const string AnimationFolder = "Assets/Art/Zombies/Animations/";
        private const string ControllerPath = AnimationFolder + "ZombieAnimator.controller";
        private const string ModelPath = "Assets/Tensori/SkinlessZombie/Prefabs/skinless zombie.prefab";

        [MenuItem("Zombiez/Setup Zombie Animator")]
        private static void Setup()
        {
            AnimatorController controller = BuildController();
            int count = ConnectSceneZombies(controller);
            EnableFootIK(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"Zombie animator built and connected to {count} zombie(s). Save the scene to keep it.");
        }

        private static readonly string[] FidgetClips =
            { "zombie idle (2)", "zombie idle (3)", "zombie idle (4)", "zombie scratch idle", "zombie agonizing" };
        private static readonly string[] AttackClips =
        {
            "zombie attack", "zombie headbutt", "zombie kicking", "zombie kicking (2)",
            "zombie punching", "zombie punching (2)",
        };
        private static readonly string[] HitClips =
            { "zombie reaction hit", "zombie reaction hit (2)", "zombie stumbling" };
        private static readonly string[] AlertClips = { "zombie transition", "zombie transition (2)" };
        private static readonly string[] StandUpClips =
            { "zombie stand up", "zombie stand up (2)", "zombie stand up (3)" };

        private static AnimatorController BuildController()
        {
            AnimationClip idle = LoadClip("zombie idle", loop: true, inPlace: true);
            AnimationClip walkA = LoadClip("walking", loop: true);
            AnimationClip walkB = LoadClip("walking (2)", loop: true);
            AnimationClip run = LoadClip("zombie running", loop: true);

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            // Rebuild from scratch so the command can be run again.
            while (controller.layers.Length > 0)
                controller.RemoveLayer(0);
            while (controller.parameters.Length > 0)
                controller.RemoveParameter(0);

            // Removing a layer leaves its blend trees behind in the asset.
            foreach (BlendTree old in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>())
                Object.DestroyImmediate(old, true);

            controller.AddLayer("Base Layer");
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("WalkStyle", AnimatorControllerParameterType.Float);
            controller.AddParameter("MirrorTurn", AnimatorControllerParameterType.Bool);

            AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;

            // Thresholds only select the gait. Clips play at their authored speed,
            // and their root motion decides how fast the zombie travels.
            tree.AddChild(idle, 0f);
            BlendTree walks = tree.CreateBlendTreeChild(1.2f);
            walks.blendParameter = "WalkStyle";
            walks.useAutomaticThresholds = false;
            walks.AddChild(walkA, 0f);
            walks.AddChild(walkB, 1f);
            tree.AddChild(run, 2.6f);

            WarnIfInPlace(walkA);
            WarnIfInPlace(walkB);
            WarnIfInPlace(run);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            machine.defaultState = locomotion;
            return controller;
        }

        private static void WarnIfInPlace(AnimationClip clip)
        {
            Debug.Log($"'{AssetDatabase.GetAssetPath(clip)}' moves at {clip.averageSpeed.z:F2} m/s.");

            if (clip.averageSpeed.z <= 0.1f)
            {
                Debug.LogWarning($"'{AssetDatabase.GetAssetPath(clip)}' has no forward root motion, " +
                    "so it will not move the zombie. Download it again with In Place unchecked.");
            }
        }

        private static void AddActionClips(AnimatorController controller, AIAnimator bridge)
        {
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            bridge.Fidgets = AddStates(machine, FidgetClips, inPlace: true);
            bridge.Attacks = AddStates(machine, AttackClips);
            bridge.Hits = AddStates(machine, HitClips);
            bridge.Alerts = AddStates(machine, AlertClips);
            bridge.StandUps = AddStates(machine, StandUpClips);

            AnimationClip turn = LoadClip("zombie turn", loop: false, turns: true);
            AnimatorState turnState = machine.AddState("zombie turn");
            turnState.motion = turn;
            turnState.mirrorParameterActive = true;
            turnState.mirrorParameter = "MirrorTurn";
            // MirrorTurn is true for left turns, so flip it if the clip itself turns left.
            if (turn.averageAngularSpeed < 0f)
                Debug.LogWarning("'zombie turn' turns left: swap the MirrorTurn condition in AIAnimator.");
            bridge.Turn = new AIAnimator.Clip { State = "zombie turn", Length = turn.length };

            AnimatorState death = machine.AddState("Death");
            death.motion = LoadClip(StandUpClips[0], loop: false);
            death.speed = -1f;
        }

        private static AIAnimator.Clip[] AddStates(
            AnimatorStateMachine machine, string[] names, bool inPlace = false)
        {
            return names.Select(name =>
            {
                AnimationClip clip = LoadClip(name, loop: false, inPlace: inPlace);
                machine.AddState(name).motion = clip;
                return new AIAnimator.Clip { State = name, Length = clip.length };
            }).ToArray();
        }

        private static AnimationClip LoadClip(string fileName, bool loop, bool inPlace = false, bool turns = false)
        {
            string path = AnimationFolder + fileName + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips.Length == 0)
                clips = importer.defaultClipAnimations;

            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.loopTime = loop;
                clip.lockRootRotation = !turns;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = true;
                // Baked XZ stays on the spot; unbaked XZ becomes root motion.
                clip.lockRootPositionXZ = inPlace;
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .First(c => !c.name.StartsWith("__preview__"));
        }

        private static void EnableFootIK(AnimatorController controller)
        {
            // The layers property returns a copy, so assign it back.
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = true;
            controller.layers = layers;

            foreach (ChildAnimatorState child in layers[0].stateMachine.states)
            {
                child.state.iKOnFeet = true;
                EditorUtility.SetDirty(child.state);
            }

            EditorUtility.SetDirty(controller);
        }

        private static void CopyClips(AIAnimator from, AIAnimator to)
        {
            to.Fidgets = from.Fidgets;
            to.Attacks = from.Attacks;
            to.Hits = from.Hits;
            to.Alerts = from.Alerts;
            to.StandUps = from.StandUps;
            to.Turn = from.Turn;
        }

        private static int ConnectSceneZombies(AnimatorController controller)
        {
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            int count = 0;
            AIAnimator first = null;

            foreach (AIController ai in Object.FindObjectsByType<AIController>(FindObjectsSortMode.None))
            {
                if (!ai.IsZombie)
                    continue;

                Animator animator = ai.GetComponentInChildren<Animator>();
                if (animator == null)
                {
                    // Hide the placeholder shapes, then add the zombie model with its feet on the ground.
                    foreach (MeshRenderer renderer in ai.GetComponentsInChildren<MeshRenderer>())
                    {
                        Undo.RecordObject(renderer, "Hide placeholder");
                        renderer.enabled = false;
                    }

                    var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, ai.transform);
                    Undo.RegisterCreatedObjectUndo(model, "Add zombie model");

                    float offset = ai.TryGetComponent(out NavMeshAgent agent) ? agent.baseOffset : 0f;
                    model.transform.localPosition = Vector3.down * offset;
                    model.transform.localRotation = Quaternion.identity;

                    animator = model.GetComponentInChildren<Animator>();
                    if (animator == null)
                        animator = Undo.AddComponent<Animator>(model);
                }

                if (animator.avatar == null)
                {
                    animator.avatar = AssetDatabase
                        .LoadAllAssetsAtPath("Assets/Tensori/SkinlessZombie/Art/Mesh/skinless zombie.fbx")
                        .OfType<Avatar>()
                        .FirstOrDefault();
                }

                Undo.RecordObject(animator, "Assign zombie controller");
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);

                if (!ai.TryGetComponent(out AIAnimator bridge))
                    bridge = Undo.AddComponent<AIAnimator>(ai.gameObject);
                bridge.Animator = animator;

                if (!animator.TryGetComponent(out AIRootMotion rootMotion))
                    rootMotion = Undo.AddComponent<AIRootMotion>(animator.gameObject);
                rootMotion.Owner = bridge;
                EditorUtility.SetDirty(rootMotion);

                if (!animator.TryGetComponent(out FootIK _))
                    Undo.AddComponent<FootIK>(animator.gameObject);

                // The states are shared by every zombie, so only add them once.
                if (count == 0)
                    AddActionClips(controller, bridge);
                else
                    CopyClips(first, bridge);
                first = count == 0 ? bridge : first;

                EditorUtility.SetDirty(bridge);
                EditorSceneManager.MarkSceneDirty(ai.gameObject.scene);
                count++;
            }

            return count;
        }
    }
}
