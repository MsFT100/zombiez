using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace Zombiez.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class DebugStats : MonoBehaviour
    {

        [Header("Update Interval")]
        [Tooltip("How often (in Seconds) the display metrics refresh.")]
        [SerializeField] private float updateInterval = 0.25f;

        // UI Elements
        private Label _fpslabel;
        private Label _drawCallsLabel;
        private Label _ramLabel;

        [SerializeField] private Color lowFpsColor;
        [SerializeField] private Color mediumFpsColor;
        [SerializeField] private Color highFpsColor;

        //Profiler Recorders
        private ProfilerRecorder _batchesRecorder;

        //Calculation Variables
        private float _timeAccumulator = 0f;
        private int _frameCount = 0;

        public static DebugStats Instance {get; private set;}

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
                return;
            }
        }

        private void OnEnable()
        {
            // Subsscribe to Unity Profiler counter for bacthes
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");

            // Get UI toolkit documentComponents
            var uiDocument = GetComponent<UIDocument>();
            if (uiDocument != null && uiDocument.rootVisualElement != null)
            {
                var root = uiDocument.rootVisualElement;
                _fpslabel = root.Q<Label>("fps-label");
                _drawCallsLabel = root.Q<Label>("drawcalls-label");
                _ramLabel = root.Q<Label>("ram-label");

            }
            else
            {
                Debug.LogError("[StatsHUD] UI Document component or Root missing!");
            }
        }

        private void OnDisable()
        {
            //Dispose profiler
            _batchesRecorder.Dispose();

        }
    
        void Update()
        {
            _frameCount++;
            _timeAccumulator += Time.unscaledDeltaTime;

            if (_timeAccumulator >= updateInterval)
            {
                UpdateMetrics();
                _timeAccumulator = 0f;
                _frameCount = 0;

            }
        }

        private void UpdateFPSColor(float fps)
        {
            Color color = fps >= 30f ? highFpsColor : fps >= 20f ? mediumFpsColor : lowFpsColor;
            _fpslabel.style.color = color;
        }


        private void UpdateMetrics()
        {
            // 1.Calculate FPS
            float currentFps = _frameCount / _timeAccumulator;

            if (_fpslabel != null)
            {
                UpdateFPSColor(currentFps);
                _fpslabel.text = $"FPS: {Mathf.RoundToInt(currentFps)}";

            }

            // 2.Fetch Draw Calls (Batches)
            if (_drawCallsLabel != null)
            {
                long drawCalls = _batchesRecorder.Valid ? _batchesRecorder.LastValue : 0;
                _drawCallsLabel.text = $"Draw Calls: {drawCalls}";

            }

            // 3. Fetch RAM Usage (Total allocated Managed and Native Memory)
            if (_ramLabel != null)
            {
                long totalMemoryBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                float totalMemoryMb = totalMemoryBytes / (1024f * 1024f);
                _ramLabel.text = $"RAM: {totalMemoryMb:F1} MB";
            }
        }
    }
}
