using System;
using UnityEngine;

namespace Zombiez
{
    /// <summary>
    /// Joint angles of a relaxed body, in degrees from standing straight. Defaults approximate
    /// NASA's neutral body posture; they come from secondary sources, so tune them freely.
    /// </summary>
    [Serializable]
    public class NeutralPosture
    {
        public float SpineFlexion = 10f;
        public float HeadFlexion = 15f;
        public float ShoulderFlexion = 36f;
        public float ShoulderAbduction = 50f;
        public float ElbowFlexion = 90f;
        public float HipFlexion = 52f;
        public float HipAbduction = 10f;
        public float KneeFlexion = 47f;
    }
}
