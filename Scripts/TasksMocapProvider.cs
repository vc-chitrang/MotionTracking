using System.Collections;

using Mediapipe;
using Mediapipe.Tasks.Vision.FaceLandmarker;
using Mediapipe.Tasks.Vision.HandLandmarker;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Mediapipe.Unity;
using Mediapipe.Unity.Experimental;
using Mediapipe.Unity.Sample;
using Mediapipe.Unity.Sample.FaceLandmarkDetection;
using Mediapipe.Unity.Sample.HandLandmarkDetection;
using Mediapipe.Unity.Sample.PoseLandmarkDetection;

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Games.MotionTracking {
    /// <summary>
    /// MediaPipe Tasks API pipeline (working with your plugin version):
    /// - PoseLandmarker + HandLandmarker + FaceLandmarker
    /// - Uses the same options/config construction as the official sample runners
    /// - Converts Tasks results into protobuf LandmarkList/NormalizedLandmarkList
    /// </summary>
    public sealed class TasksMocapProvider : MonoBehaviour, IMocapSource {
        [Header("Dependencies")]
        [SerializeField] private Bootstrap bootstrap;

        [Header("Optional UI Preview (MediaPipe ImageSource)")]
        [SerializeField] private RawImage previewTarget;
        [SerializeField] private AspectRatioFitter previewAspectRatioFitter;

        [Header("Options")]
        [SerializeField] private bool expectedToBeMirrored = true;

        [Header("Pose")]
        [SerializeField] private PoseLandmarkDetectionConfig poseConfig = new PoseLandmarkDetectionConfig();

        [Header("Hands")]
        [SerializeField] private HandLandmarkDetectionConfig handConfig = new HandLandmarkDetectionConfig();

        [Header("Face")]
        [SerializeField] private FaceLandmarkDetectionConfig faceConfig = new FaceLandmarkDetectionConfig();

        private TextureFramePool textureFramePool;

        private PoseLandmarker poseLandmarker;
        private FaceLandmarker faceLandmarker;
        private HandLandmarker handLandmarker;

        private bool hasPose;
        private bool hasFace;
        private bool hasHands;

        private PoseLandmarkerResult latestPoseResult;
        private FaceLandmarkerResult latestFaceResult;
        private HandLandmarkerResult latestHandResult;

        public bool HasFrame {
            get { return hasPose || hasFace || hasHands; }
        }

        public MocapFrame LatestFrame {
            get {
                LandmarkList poseWorld = hasPose ? this.TryConvertPoseWorld(latestPoseResult) : null;
                NormalizedLandmarkList face = hasFace ? this.TryConvertFace(latestFaceResult) : null;

                NormalizedLandmarkList leftHand = null;
                NormalizedLandmarkList rightHand = null;
                if (hasHands) {
                    this.TryConvertHands(latestHandResult, out leftHand, out rightHand);
                }

                return new MocapFrame(poseWorld, face, leftHand, rightHand);
            }
        }

        private void OnEnable() {
            StartCoroutine(this.RunAsync());
        }

        private void OnDisable() {
            StopAllCoroutines();

            if (poseLandmarker != null) {
                poseLandmarker.Close();
                poseLandmarker = null;
            }

            if (handLandmarker != null) {
                handLandmarker.Close();
                handLandmarker = null;
            }

            if (faceLandmarker != null) {
                faceLandmarker.Close();
                faceLandmarker = null;
            }

            if (ImageSourceProvider.ImageSource != null) {
                ImageSourceProvider.ImageSource.Stop();
            }

            if (textureFramePool != null) {
                textureFramePool.Dispose();
                textureFramePool = null;
            }

            hasPose = false;
            hasFace = false;
            hasHands = false;
        }

        private IEnumerator RunAsync() {
            if (bootstrap == null) {
                Debug.LogError("TasksMocapProvider: Bootstrap is not assigned.");
                yield break;
            }

            yield return new WaitUntil(() => bootstrap.isFinished);

            ImageSourceProvider.Switch(ImageSourceType.WebCamera);
            ImageSource imageSource = ImageSourceProvider.ImageSource;
            if (imageSource == null) {
                Debug.LogError("TasksMocapProvider: ImageSourceProvider.ImageSource is null.");
                yield break;
            }

            yield return imageSource.Play();
            if (!imageSource.isPrepared) {
                Debug.LogError("TasksMocapProvider: Failed to start ImageSource.");
                yield break;
            }

            this.BindPreview(imageSource);

            // Prepare model assets (same names used by config classes).
            yield return AssetLoader.PrepareAssetAsync(poseConfig.ModelPath);
            yield return AssetLoader.PrepareAssetAsync(handConfig.ModelPath);
            yield return AssetLoader.PrepareAssetAsync(faceConfig.ModelPath);

            poseConfig.RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode.LIVE_STREAM;
            handConfig.RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode.LIVE_STREAM;
            faceConfig.RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode.LIVE_STREAM;

            PoseLandmarkerOptions poseOptions = poseConfig.GetPoseLandmarkerOptions(this.OnPoseOutput);
            HandLandmarkerOptions handOptions = handConfig.GetHandLandmarkerOptions(this.OnHandOutput);
            FaceLandmarkerOptions faceOptions = faceConfig.GetFaceLandmarkerOptions(this.OnFaceOutput);

            poseLandmarker = PoseLandmarker.CreateFromOptions(poseOptions, GpuManager.GpuResources);
            handLandmarker = HandLandmarker.CreateFromOptions(handOptions, GpuManager.GpuResources);
            faceLandmarker = FaceLandmarker.CreateFromOptions(faceOptions, GpuManager.GpuResources);

            textureFramePool = new TextureFramePool(imageSource.textureWidth, imageSource.textureHeight, TextureFormat.RGBA32, 4);

            AsyncGPUReadbackRequest request = default;
            WaitUntil waitUntilRequestDone = new WaitUntil(() => request.done);
            WaitForEndOfFrame waitForEndOfFrame = new WaitForEndOfFrame();

            // Same stabilization note as the PoseLandmarkerRunner sample: avoid rotation instability.
            Mediapipe.Tasks.Vision.Core.ImageProcessingOptions imageProcessingOptions = new Mediapipe.Tasks.Vision.Core.ImageProcessingOptions(rotationDegrees: 0);

            while (true) {
                if (!textureFramePool.TryGetTextureFrame(out TextureFrame textureFrame)) {
                    yield return null;
                    continue;
                }

                yield return waitForEndOfFrame;

                bool flipHorizontally = expectedToBeMirrored ^ imageSource.isHorizontallyFlipped ^ imageSource.isFrontFacing;
                bool flipVertically = imageSource.isVerticallyFlipped;

                request = textureFrame.ReadTextureAsync(imageSource.GetCurrentTexture(), flipHorizontally, flipVertically);
                yield return waitUntilRequestDone;

                if (request.hasError) {
                    textureFrame.Release();
                    yield return null;
                    continue;
                }

                Mediapipe.Image image = textureFrame.BuildCPUImage();
                textureFrame.Release();

                long timestamp = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                poseLandmarker.DetectAsync(image, timestamp, imageProcessingOptions);
                handLandmarker.DetectAsync(image, timestamp, imageProcessingOptions);
                faceLandmarker.DetectAsync(image, timestamp, imageProcessingOptions);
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

        private void OnPoseOutput(PoseLandmarkerResult result, Mediapipe.Image image, long timestamp) {
            latestPoseResult = result;
            hasPose = true;
        }

        private void OnHandOutput(HandLandmarkerResult result, Mediapipe.Image image, long timestamp) {
            latestHandResult = result;
            hasHands = true;
        }

        private void OnFaceOutput(FaceLandmarkerResult result, Mediapipe.Image image, long timestamp) {
            latestFaceResult = result;
            hasFace = true;
        }

        private LandmarkList TryConvertPoseWorld(PoseLandmarkerResult result) {
            if (result.poseWorldLandmarks == null || result.poseWorldLandmarks.Count == 0) {
                return null;
            }

            Mediapipe.Tasks.Components.Containers.Landmarks landmarks = result.poseWorldLandmarks[0];
            if (landmarks.landmarks == null || landmarks.landmarks.Count == 0) {
                return null;
            }

            LandmarkList list = new LandmarkList();
            for (int i = 0; i < landmarks.landmarks.Count; i++) {
                Mediapipe.Tasks.Components.Containers.Landmark src = landmarks.landmarks[i];
                Landmark dst = new Landmark();
                dst.X = src.x;
                dst.Y = src.y;
                dst.Z = src.z;
                dst.Visibility = src.visibility.GetValueOrDefault(0f);
                dst.Presence = src.presence.GetValueOrDefault(0f);
                list.Landmark.Add(dst);
            }

            return list;
        }

        private NormalizedLandmarkList TryConvertFace(FaceLandmarkerResult result) {
            if (result.faceLandmarks == null || result.faceLandmarks.Count == 0) {
                return null;
            }

            Mediapipe.Tasks.Components.Containers.NormalizedLandmarks landmarks = result.faceLandmarks[0];
            if (landmarks.landmarks == null || landmarks.landmarks.Count == 0) {
                return null;
            }

            NormalizedLandmarkList list = new NormalizedLandmarkList();
            for (int i = 0; i < landmarks.landmarks.Count; i++) {
                Mediapipe.Tasks.Components.Containers.NormalizedLandmark src = landmarks.landmarks[i];
                NormalizedLandmark dst = new NormalizedLandmark();
                dst.X = src.x;
                dst.Y = src.y;
                dst.Z = src.z;
                dst.Visibility = src.visibility.GetValueOrDefault(0f);
                dst.Presence = src.presence.GetValueOrDefault(0f);
                list.Landmark.Add(dst);
            }

            return list;
        }

        private void TryConvertHands(HandLandmarkerResult result, out NormalizedLandmarkList left, out NormalizedLandmarkList right) {
            left = null;
            right = null;

            if (result.handLandmarks == null || result.handLandmarks.Count == 0) {
                return;
            }

            // The Tasks API also provides handedness; for MVP we map the first two hands in list order.
            if (result.handLandmarks.Count > 0) {
                left = this.ConvertHand(result.handLandmarks[0]);
            }

            if (result.handLandmarks.Count > 1) {
                right = this.ConvertHand(result.handLandmarks[1]);
            }
        }

        private NormalizedLandmarkList ConvertHand(Mediapipe.Tasks.Components.Containers.NormalizedLandmarks landmarks) {
            if (landmarks.landmarks == null || landmarks.landmarks.Count == 0) {
                return null;
            }

            NormalizedLandmarkList list = new NormalizedLandmarkList();
            for (int i = 0; i < landmarks.landmarks.Count; i++) {
                Mediapipe.Tasks.Components.Containers.NormalizedLandmark src = landmarks.landmarks[i];
                NormalizedLandmark dst = new NormalizedLandmark();
                dst.X = src.x;
                dst.Y = src.y;
                dst.Z = src.z;
                dst.Visibility = src.visibility.GetValueOrDefault(0f);
                dst.Presence = src.presence.GetValueOrDefault(0f);
                list.Landmark.Add(dst);
            }

            return list;
        }
    }
}

