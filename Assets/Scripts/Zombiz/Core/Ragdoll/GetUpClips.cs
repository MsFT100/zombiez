using UnityEngine;

namespace Zombiez
{
    /// <summary>Stand up animations shared by every ragdoll. Lives in Resources/GetUpClips.</summary>
    public class GetUpClips : ScriptableObject
    {
        public AnimationClip[] Clips;
    }
}
