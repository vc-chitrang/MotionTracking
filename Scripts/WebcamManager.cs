using UnityEngine;
using UnityEngine.UI;

using Mediapipe.Unity.Sample;

namespace Games.MotionTracking {
    /// <summary>
    /// Simple webcam bootstrapper for MVP:
    /// - Starts the first available webcam automatically
    /// - Feeds it into a UI RawImage
    /// - Applies basic preview corrections (aspect ratio, mirroring, rotation)
    /// </summary>
    public sealed class WebcamManager : MonoBehaviour {
        [Header("UI")]
        // RawImage that displays the live webcam feed.
        [SerializeField] private RawImage webcamPreview;
        // Optional helper to keep the preview aspect ratio correct.
        [SerializeField] private AspectRatioFitter aspectRatioFitter;

        [Header("Options")]
        // If enabled, the preview uses MediaPipeUnity's ImageSourceProvider webcam to avoid camera conflicts.
        [SerializeField] private bool useMediaPipeImageSource = false;
        // Requested capture parameters. Actual values depend on device/driver.
        [SerializeField] private int requestedWidth = 1280;
        [SerializeField] private int requestedHeight = 720;
        [SerializeField] private int requestedFps = 30;

        private WebCamTexture webcamTexture;

        public WebCamTexture WebcamTexture {
            get { return webcamTexture; }
        }

        private void Start() {
            // Auto-start for the MVP so the user sees feedback immediately.
            this.StartWebcam();
        }

        private void OnDisable() {
            this.StopWebcam();
        }

        private void OnDestroy() {
            this.StopWebcam();
        }

        public void StartWebcam() {
            if (webcamPreview == null) {
                Debug.LogError("WebcamManager: Webcam preview RawImage is not assigned.");
                return;
            }

            if (useMediaPipeImageSource) {
                StartCoroutine(this.BindToMediaPipeImageSource());
                return;
            }

            if (webcamTexture != null) {
                if (!webcamTexture.isPlaying) {
                    webcamTexture.Play();
                }
                return;
            }

            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0) {
                Debug.LogWarning("WebcamManager: No webcam devices found.");
                return;
            }

            // MVP: pick the first device. In a real app, expose a device dropdown.
            string deviceName = devices[0].name;
            webcamTexture = new WebCamTexture(deviceName, requestedWidth, requestedHeight, requestedFps);
            webcamTexture.Play();

            webcamPreview.texture = webcamTexture;
            webcamPreview.color = Color.white;
        }

        private void Update() {
            if (webcamTexture == null) {
                return;
            }

            // The texture reports tiny placeholder sizes until the first frames are received.
            if (webcamTexture.width <= 16 || webcamTexture.height <= 16) {
                return;
            }

            if (aspectRatioFitter != null) {
                float aspectRatio = (float)webcamTexture.width / (float)webcamTexture.height;
                aspectRatioFitter.aspectRatio = aspectRatio;
            }

            // Mirror the preview (typical webcam UX) and correct vertical flip.
            RectTransform rectTransform = webcamPreview.rectTransform;
            Vector3 scale = rectTransform.localScale;
            scale.x = -Mathf.Abs(scale.x);
            scale.y = webcamTexture.videoVerticallyMirrored ? -Mathf.Abs(scale.y) : Mathf.Abs(scale.y);
            rectTransform.localScale = scale;

            // Compensate for device rotation.
            rectTransform.localEulerAngles = new Vector3(0f, 0f, -webcamTexture.videoRotationAngle);
        }

        private System.Collections.IEnumerator BindToMediaPipeImageSource() {
            while (ImageSourceProvider.ImageSource == null) {
                yield return null;
            }

            while (!ImageSourceProvider.ImageSource.isPrepared) {
                yield return null;
            }

            if (webcamPreview == null) {
                yield break;
            }

            webcamPreview.texture = ImageSourceProvider.ImageSource.GetCurrentTexture();
            webcamPreview.color = Color.white;

            if (aspectRatioFitter != null && ImageSourceProvider.ImageSource.textureHeight > 0) {
                aspectRatioFitter.aspectRatio = (float)ImageSourceProvider.ImageSource.textureWidth / (float)ImageSourceProvider.ImageSource.textureHeight;
            }
        }

        /// <summary>
        /// Stops and disposes the active WebCamTexture.
        /// Safe to call multiple times.
        /// </summary>
        public void StopWebcam() {
            if (useMediaPipeImageSource) {
                return;
            }

            if (webcamTexture == null) {
                return;
            }

            if (webcamTexture.isPlaying) {
                webcamTexture.Stop();
            }

            if (webcamPreview != null && webcamPreview.texture == webcamTexture) {
                webcamPreview.texture = null;
            }

            Destroy(webcamTexture);
            webcamTexture = null;
        }
    }
}

