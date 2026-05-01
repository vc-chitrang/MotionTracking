using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using SFB;

using UniGLTF;

using UnityEngine;

using UniVRM10;

namespace Games.MotionTracking {
    /// <summary>
    /// Runtime VRM loader:
    /// - Lets the user pick a local .vrm file (StandaloneFileBrowser)
    /// - Loads it through UniVRM at runtime
    /// - Replaces the previous avatar under a configurable AvatarRoot
    ///
    /// This class owns avatar lifetime (destroy/reparent) and exposes events so other systems
    /// (motion, UI, etc.) can react without tight coupling.
    /// </summary>
    public sealed class VRMLoader : MonoBehaviour {
        [Header("Scene References")]
        // Parent transform where the loaded avatar is placed. Usually an empty GameObject in the scene.
        [SerializeField] private Transform avatarRoot;

        [Header("Options")]
        // If enabled, the loaded avatar will be reset to (0,0,0) local position/rotation/scale under AvatarRoot.
        [SerializeField] private bool setPositionToZero = true;

        // Currently active avatar GameObject (destroyed and replaced on each load).
        private GameObject currentAvatar;

        // Used to cancel an in-flight load when the user triggers another load.
        private CancellationTokenSource loadCancellation;

        /// <summary>
        /// Fired after an avatar is successfully loaded and parented under AvatarRoot.
        /// </summary>
        public event Action<GameObject> AvatarLoaded;

        /// <summary>
        /// Fired when loading starts/ends. Intended for loading indicators and button disabling.
        /// </summary>
        public event Action<bool> LoadingStateChanged;

        /// <summary>
        /// Fired when a load fails due to an exception or invalid data.
        /// </summary>
        public event Action<string> LoadFailed;

        public GameObject CurrentAvatar {
            get { return currentAvatar; }
        }

        private void OnDestroy() {
            // Prevents background file reads from continuing during shutdown / scene unload.
            this.CancelAnyInFlightLoad();
            this.DestroyCurrentAvatar();
        }

        /// <summary>
        /// Opens a native file picker dialog for a single ".vrm" file and begins an async load.
        /// Safe if the user cancels the dialog (no-op).
        /// </summary>
        public void LoadVrmFromFileDialog() {
            if (avatarRoot == null) {
                Debug.LogError("VRMLoader: AvatarRoot is not assigned.");
                return;
            }

            ExtensionFilter[] extensions = new ExtensionFilter[] {
                new ExtensionFilter("VRM Avatar", "vrm")
            };

            string[] paths = StandaloneFileBrowser.OpenFilePanel("Select a VRM avatar", "", extensions, false);
            if (paths == null || paths.Length == 0) {
                return;
            }

            string path = paths[0];
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }

            this.LoadVrmFromPath(path);
        }

        /// <summary>
        /// Starts loading a VRM from a direct file path (useful for automated flows/tests).
        /// Safe to call repeatedly; cancels and replaces any in-flight load.
        /// </summary>
        public void LoadVrmFromPath(string path) {
            if (string.IsNullOrWhiteSpace(path)) {
                return;
            }

            if (!File.Exists(path)) {
                Debug.LogWarning("VRMLoader: File does not exist at path: " + path);
                return;
            }

            this.CancelAnyInFlightLoad();

            CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
            loadCancellation = cancellationTokenSource;

            LoadingStateChanged?.Invoke(true);
            this.LoadVrmInternalAsync(path, cancellationTokenSource.Token);
        }

        /// <summary>
        /// Asynchronously reads the VRM bytes off-thread, then imports on the Unity main thread.
        /// UniVRM creates Unity objects during the import, so the import itself must stay on main thread.
        /// </summary>
        private async void LoadVrmInternalAsync(string path, CancellationToken cancellationToken) {
            try {
                if (cancellationToken.IsCancellationRequested) {
                    return;
                }

                Vrm10Instance vrm = await Vrm10.LoadPathAsync(
                    path,
                    canLoadVrm0X: true,
                    showMeshes: false,
                    awaitCaller: new ImmediateCaller());

                if (cancellationToken.IsCancellationRequested) {
                    if (vrm != null) {
                        Destroy(vrm.gameObject);
                    }
                    return;
                }

                if (vrm == null) {
                    this.FailLoad("VRMLoader: UniVRM10 returned null Vrm10Instance.");
                    return;
                }

                RuntimeGltfInstance runtimeInstance = vrm.GetComponent<RuntimeGltfInstance>();
                if (runtimeInstance == null) {
                    this.FailLoad("VRMLoader: Loaded avatar is missing RuntimeGltfInstance component.");
                    Destroy(vrm.gameObject);
                    return;
                }

                runtimeInstance.ShowMeshes();

                GameObject loadedAvatar = vrm.gameObject;

                this.DestroyCurrentAvatar();
                this.ParentAndReset(loadedAvatar);

                currentAvatar = loadedAvatar;

                AvatarLoaded?.Invoke(currentAvatar);
            } catch (OperationCanceledException) {
                // Intentionally ignored. A new load request cancels the previous one.
            } catch (Exception exception) {
                this.FailLoad("VRMLoader: Failed to load VRM.\n" + exception);
            } finally {
                LoadingStateChanged?.Invoke(false);
            }
        }

        /// <summary>
        /// Parents the loaded avatar under AvatarRoot and optionally resets local transform.
        /// </summary>
        private void ParentAndReset(GameObject avatar) {
            avatar.transform.SetParent(avatarRoot, false);

            if (setPositionToZero) {
                avatar.transform.localPosition = Vector3.zero;
                avatar.transform.localRotation = Quaternion.identity;
                avatar.transform.localScale = Vector3.one;
            }
        }

        /// <summary>
        /// Destroys the currently loaded avatar instance (if any).
        /// </summary>
        private void DestroyCurrentAvatar() {
            if (currentAvatar == null) {
                return;
            }

            Destroy(currentAvatar);
            currentAvatar = null;
        }

        /// <summary>
        /// Cancels an in-flight load (if any) and disposes the token source.
        /// This prevents multiple overlapping loads and keeps state consistent.
        /// </summary>
        private void CancelAnyInFlightLoad() {
            if (loadCancellation == null) {
                return;
            }

            try {
                loadCancellation.Cancel();
            } catch (ObjectDisposedException) {
                // Ignored: can happen during domain reload or shutdown.
            } finally {
                loadCancellation.Dispose();
                loadCancellation = null;
            }
        }

        /// <summary>
        /// Centralized failure reporting: logs and notifies listeners.
        /// </summary>
        private void FailLoad(string message) {
            Debug.LogError(message);
            LoadFailed?.Invoke(message);
        }
    }
}

