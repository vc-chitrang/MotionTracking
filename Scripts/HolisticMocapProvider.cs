using System;
using System.Collections;

using Mediapipe;
using Mediapipe.Unity;
using Mediapipe.Unity.Experimental;
using Mediapipe.Unity.Sample;
using Mediapipe.Unity.Sample.Holistic;

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Games.MotionTracking {
    /// <summary>
    /// Provides webcam-based full-body + face landmark streams using MediaPipeUnity's Legacy Holistic graph.
    ///
    /// Responsibilities:
    /// - Bootstraps MediaPipeUnity (via the sample Bootstrap + AppSettings)
    /// - Starts the Holistic graph and continuously feeds it camera frames
    /// - Exposes the latest pose world landmarks and face landmarks for consumers (e.g., MotionController)
    ///
    /// Notes:
    /// - This uses ImageSourceProvider's webcam to avoid fighting for the camera device.
    /// - Consumers should treat landmarks as optional (null) and handle missing frames gracefully.
    /// </summary>
    public sealed class HolisticMocapProvider : MonoBehaviour, IMocapSource {
        [Header("Dependencies")]
        [SerializeField] private Bootstrap bootstrap;
        [SerializeField] private HolisticTrackingGraph holisticGraph;

        [Header("Optional UI Preview (MediaPipe ImageSource)")]
        [SerializeField] private RawImage previewTarget;
        [SerializeField] private AspectRatioFitter previewAspectRatioFitter;

        [Header("Graph Config (Legacy Holistic)")]
        [SerializeField] private TextAsset holisticCpuConfig;
        [SerializeField] private TextAsset holisticGpuConfig;
        [SerializeField] private TextAsset holisticOpenGlesConfig;

        [Header("Options")]
        [SerializeField] private RunningMode runningMode = RunningMode.Async;
        [SerializeField] private bool expectedToBeMirrored = true;

        private TextureFramePool textureFramePool;

        private LandmarkList latestPoseWorldLandmarks;
        private NormalizedLandmarkList latestFaceLandmarks;

        public bool HasPoseWorldLandmarks {
            get { return latestPoseWorldLandmarks != null && latestPoseWorldLandmarks.Landmark != null && latestPoseWorldLandmarks.Landmark.Count > 0; }
        }

        public bool HasFaceLandmarks {
            get { return latestFaceLandmarks != null && latestFaceLandmarks.Landmark != null && latestFaceLandmarks.Landmark.Count > 0; }
        }

        public LandmarkList LatestPoseWorldLandmarks {
            get { return latestPoseWorldLandmarks; }
        }

        public NormalizedLandmarkList LatestFaceLandmarks {
            get { return latestFaceLandmarks; }
        }

        public bool HasFrame {
            get { return this.LatestFrame.HasPoseWorld || this.LatestFrame.HasFace; }
        }

        public MocapFrame LatestFrame {
            get { return new MocapFrame(latestPoseWorldLandmarks, latestFaceLandmarks, null, null); }
        }

        private void Awake() {
            if (holisticGraph == null) {
                Debug.LogError("HolisticMocapProvider: HolisticTrackingGraph is not assigned.");
                return;
            }

            this.TryApplyGraphConfigs();
        }

        private void OnEnable() {
            Coroutine coroutine = StartCoroutine(this.RunAsync());
            if (coroutine == null) {
                Debug.LogError("HolisticMocapProvider: Failed to start mocap coroutine.");
            }
        }

        private void OnDisable() {
            this.StopAllCoroutines();

            if (holisticGraph != null) {
                holisticGraph.Stop();
            }

            if (ImageSourceProvider.ImageSource != null) {
                ImageSourceProvider.ImageSource.Stop();
            }

            if (textureFramePool != null) {
                textureFramePool.Dispose();
                textureFramePool = null;
            }

            latestPoseWorldLandmarks = null;
            latestFaceLandmarks = null;
        }

        private void TryApplyGraphConfigs() {
            // GraphRunner stores configs in private serialized fields on the base class.
            // We set them here so you can keep all MediaPipe scene wiring inside your project scene.
            Type graphRunnerBaseType = typeof(GraphRunner);
            this.TrySetPrivateField(graphRunnerBaseType, holisticGraph, "_cpuConfig", holisticCpuConfig);
            this.TrySetPrivateField(graphRunnerBaseType, holisticGraph, "_gpuConfig", holisticGpuConfig);
            this.TrySetPrivateField(graphRunnerBaseType, holisticGraph, "_openGlEsConfig", holisticOpenGlesConfig);
        }

        private void TrySetPrivateField(Type declaringType, object instance, string fieldName, object value) {
            if (declaringType == null || instance == null || string.IsNullOrWhiteSpace(fieldName)) {
                return;
            }

            System.Reflection.FieldInfo fieldInfo = declaringType.GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (fieldInfo == null) {
                return;
            }

            fieldInfo.SetValue(instance, value);
        }

        private IEnumerator RunAsync() {
            if (bootstrap == null) {
                Debug.LogError("HolisticMocapProvider: Bootstrap is not assigned. Add Mediapipe.Unity.Sample.Bootstrap and assign AppSettings.asset.");
                yield break;
            }

            yield return new WaitUntil(() => bootstrap.isFinished);

            ImageSourceProvider.Switch(ImageSourceType.WebCamera);
            ImageSource imageSource = ImageSourceProvider.ImageSource;
            if (imageSource == null) {
                Debug.LogError("HolisticMocapProvider: ImageSourceProvider.ImageSource is null.");
                yield break;
            }

            WaitForResult initRequest = holisticGraph.WaitForInit(runningMode);
            yield return initRequest;
            if (initRequest.isError) {
                Debug.LogError(initRequest.error);
                yield break;
            }

            yield return imageSource.Play();
            if (!imageSource.isPrepared) {
                Debug.LogError("HolisticMocapProvider: Failed to start ImageSource.");
                yield break;
            }

            this.BindPreview(imageSource);

            // MVP: follow the same feeding strategy as the sample HolisticTrackingSolution.
            textureFramePool = new TextureFramePool(imageSource.textureWidth, imageSource.textureHeight, TextureFormat.RGBA32, 10);

            if (!runningMode.IsSynchronous()) {
                holisticGraph.OnPoseWorldLandmarksOutput += this.HandlePoseWorldLandmarksOutput;
                holisticGraph.OnFaceLandmarksOutput += this.HandleFaceLandmarksOutput;
            }

            holisticGraph.StartRun(imageSource);

            AsyncGPUReadbackRequest request = default;
            WaitUntil waitUntilRequestDone = new WaitUntil(() => request.done);

            while (true) {
                if (!textureFramePool.TryGetTextureFrame(out TextureFrame textureFrame)) {
                    yield return null;
                    continue;
                }

                // Copy current image into TextureFrame (async readback is used by the sample).
                request = textureFrame.ReadTextureAsync(imageSource.GetCurrentTexture(), expectedToBeMirrored ^ imageSource.isHorizontallyFlipped ^ imageSource.isFrontFacing, imageSource.isVerticallyFlipped);
                yield return waitUntilRequestDone;

                if (request.hasError) {
                    textureFrame.Release();
                    yield return null;
                    continue;
                }

                holisticGraph.AddTextureFrameToInputStream(textureFrame, null);
            }
        }

        private void BindPreview(ImageSource imageSource) {
            if (previewTarget == null) {
                return;
            }

            previewTarget.texture = imageSource.GetCurrentTexture();
            previewTarget.color = UnityEngine.Color.white;

            if (previewAspectRatioFitter != null && imageSource.textureHeight > 0) {
                previewAspectRatioFitter.aspectRatio = (float)imageSource.textureWidth / (float)imageSource.textureHeight;
            }
        }

        private void HandleFaceLandmarksOutput(object stream, OutputStream<NormalizedLandmarkList>.OutputEventArgs eventArgs) {
            Packet<NormalizedLandmarkList> packet = eventArgs.packet;
            NormalizedLandmarkList value = packet == null ? null : packet.Get(NormalizedLandmarkList.Parser);
            latestFaceLandmarks = value;
        }

        private void HandlePoseWorldLandmarksOutput(object stream, OutputStream<LandmarkList>.OutputEventArgs eventArgs) {
            Packet<LandmarkList> packet = eventArgs.packet;
            LandmarkList value = packet == null ? null : packet.Get(LandmarkList.Parser);
            latestPoseWorldLandmarks = value;
        }
    }
}

