using System.IO;
using UnityEditor;

namespace Zombiez.EditorTools
{
    /// <summary>Import settings for the Blender-made player clips, chosen by file name.</summary>
    public class PlayerClipImporter : AssetPostprocessor
    {
        private const string Folder = "Assets/Art/ThirdPersonController/Character/Animations/Custom/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder))
                return;

            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Folder))
                return;

            var importer = (ModelImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);

            bool loop = name == "Crouch_Idle" || name == "Crouch_Walk" || name.StartsWith("Strafe_");
            bool inPlace = loop || name == "Stand_To_Crouch" || name == "Crouch_To_Stand";
            bool turns = name.Contains("Turn");
            bool climbs = name.Contains("Vault") || name == "Step_Up_Low" || name == "Climb_Up";

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = name;
                clip.loopTime = loop;

                // Locked parts stay in the pose; unlocked parts become root motion.
                clip.lockRootRotation = !turns;
                clip.lockRootHeightY = !climbs;
                clip.lockRootPositionXZ = inPlace;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = true;
            }

            importer.clipAnimations = clips;
        }
    }
}
