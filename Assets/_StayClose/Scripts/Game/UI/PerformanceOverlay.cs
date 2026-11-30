using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;
using StayClose.Game.Core;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using Process = System.Diagnostics.Process;
#endif

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    internal sealed class PerformanceOverlay : MonoBehaviour
    {
        private const float SampleInterval = 0.5f;
        private const double BytesPerMiB = 1024d * 1024d;

        private Canvas overlayCanvas;
        private Text metrics;
        private int frames;
        private float elapsed;
        private float slowestFrame;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private Process process;
        private bool processMemoryUnavailable;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartOverlay()
        {
            var root = new GameObject("Performance monitor", typeof(RectTransform));
            DontDestroyOnLoad(root);
            root.AddComponent<PerformanceOverlay>();
        }

        private void Update()
        {
            if (GameInput.WasPerformanceOverlayPressed())
            {
                if (overlayCanvas != null && overlayCanvas.enabled)
                {
                    overlayCanvas.enabled = false;
                }
                else
                {
                    if (overlayCanvas == null)
                        CreatePanel();
                    metrics.text = "Meriam výkon...";
                    overlayCanvas.enabled = true;
                }
                ResetSample();
                return;
            }

            if (overlayCanvas == null || !overlayCanvas.enabled)
                return;

            float frameTime = Time.unscaledDeltaTime;
            frames++;
            elapsed += frameTime;
            slowestFrame = Mathf.Max(slowestFrame, frameTime);
            if (elapsed < SampleInterval)
                return;

            UpdateMetrics();
            ResetSample();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugSetVisible(bool visible)
        {
            if (overlayCanvas == null && visible) CreatePanel();
            if (overlayCanvas != null) overlayCanvas.enabled = visible;
            ResetSample();
        }
#endif

        private void CreatePanel()
        {
            overlayCanvas = gameObject.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 200;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var size = new Vector2(284f, 130f);
            var background = new Color(0.055f, 0.08f, 0.065f, 0.93f);
            RectTransform panel = UIFactory.Box("PerformanceOverlay", transform, Vector2.zero, size, background, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
            panel.anchoredPosition = new Vector2(-16f, -16f);
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            metrics = UIFactory.Label(panel, font, string.Empty, Vector2.zero, size - new Vector2(24f, 16f),
                17, TextAnchor.MiddleLeft);
        }

        private void UpdateMetrics()
        {
            float fps = frames / elapsed;
            float averageMs = elapsed * 1000f / frames;
            long unityMemory = Profiler.GetTotalAllocatedMemoryLong();
            string unityUsage = unityMemory > 0 ? $"{unityMemory / BytesPerMiB:N0} MiB" : "nedostupná";
            string text = $"{fps:F1} FPS   |   {averageMs:F1} ms\n" +
                $"Najpomalšia snímka   {slowestFrame * 1000f:F1} ms\n" +
                $"Pamäť Unity   {unityUsage}\n" +
                $"Pamäť C#   {GC.GetTotalMemory(false) / BytesPerMiB:N0} MiB";
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            long residentMemory = ReadProcessMemory();
            string processName = Application.isEditor ? "RAM editora" : "RAM hry";
            if (residentMemory > 0)
                text += $"\n{processName}   {residentMemory / BytesPerMiB:N0} MiB";
#endif
            metrics.text = text;
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private long ReadProcessMemory()
        {
            if (processMemoryUnavailable)
                return 0;

            try
            {
                if (process == null)
                    process = Process.GetCurrentProcess();
                process.Refresh();
                return process.WorkingSet64;
            }
            catch (Exception exception) when (exception is NotSupportedException
                or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                processMemoryUnavailable = true;
                return 0;
            }
        }
#endif

        private void ResetSample()
        {
            frames = 0;
            elapsed = 0f;
            slowestFrame = 0f;
        }

        private void OnDisable()
        {
            if (overlayCanvas != null)
                overlayCanvas.enabled = false;
            ResetSample();
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        private void OnDestroy() => process?.Dispose();
#endif
    }
}
