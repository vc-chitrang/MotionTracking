using UnityEngine;
using UnityEngine.UI;

namespace Games.MotionTracking {
    /// <summary>
    /// Thin UI binder:
    /// - Connects the "Load Avatar" button to VRMLoader
    /// - Optionally shows a loading overlay and disables the button during import
    ///
    /// This keeps UI logic isolated from loading/animation systems.
    /// </summary>
    public sealed class UIManager : MonoBehaviour {
        [Header("UI")]
        // The button the user clicks to pick and load a VRM.
        [SerializeField] private Button loadAvatarButton;

        [Header("Optional Loading UI")]
        // Optional root GameObject for a loading indicator (e.g., panel + "Loading..." text).
        [SerializeField] private GameObject loadingRoot;

        [Header("Dependencies")]
        // Loader that performs the VRM import and emits loading state events.
        [SerializeField] private VRMLoader vrmLoader;

        private void Awake() {
            if (loadAvatarButton == null) {
                Debug.LogError("UIManager: Load Avatar button is not assigned.");
                return;
            }

            if (vrmLoader == null) {
                Debug.LogError("UIManager: VRMLoader reference is not assigned.");
                return;
            }

            loadAvatarButton.onClick.AddListener(this.HandleLoadAvatarClicked);
            vrmLoader.LoadingStateChanged += this.HandleLoadingStateChanged;

            // Ensure the UI starts in a non-loading state.
            this.SetLoading(false);
        }

        private void OnDestroy() {
            if (loadAvatarButton != null) {
                loadAvatarButton.onClick.RemoveListener(this.HandleLoadAvatarClicked);
            }

            if (vrmLoader != null) {
                vrmLoader.LoadingStateChanged -= this.HandleLoadingStateChanged;
            }
        }

        private void HandleLoadAvatarClicked() {
            if (vrmLoader == null) {
                return;
            }

            // Opens the file picker; if the user cancels, nothing happens.
            vrmLoader.LoadVrmFromFileDialog();
        }

        private void HandleLoadingStateChanged(bool isLoading) {
            this.SetLoading(isLoading);
        }

        private void SetLoading(bool isLoading) {
            if (loadingRoot != null) {
                loadingRoot.SetActive(isLoading);
            }

            if (loadAvatarButton != null) {
                loadAvatarButton.interactable = !isLoading;
            }
        }
    }
}

