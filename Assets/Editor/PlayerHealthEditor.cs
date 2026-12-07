using UnityEditor;
using UnityEngine;

namespace Zombiez.EditorTools
{
    /// <summary>Adds test buttons to the PlayerHealth inspector.</summary>
    [CustomEditor(typeof(PlayerHealth))]
    public class PlayerHealthEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var health = (PlayerHealth)target;
            EditorGUILayout.Space();

            // Health is only initialised at runtime, so the buttons need Play mode.
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (Application.isPlaying)
                    EditorGUILayout.LabelField("Current Health", health.CurrentHealth.ToString("0"));

                if (GUILayout.Button("Apply Debug Damage"))
                    health.TakeDamage(health.DebugDamageAmount);

                if (GUILayout.Button("Kill Player"))
                    health.Kill();

                if (GUILayout.Button("Reset Health"))
                    health.ResetHealth();
            }
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;
    }
}
