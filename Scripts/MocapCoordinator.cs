using UnityEngine;

namespace Games.MotionTracking {
    /// <summary>
    /// Orchestrates which tracking pipeline is active and exposes a single IMocapSource surface.
    ///
    /// - HolisticLegacy: uses HolisticMocapProvider (Legacy graph)
    /// - TasksPoseHandsFace: uses TasksMocapProvider (Tasks API)
    /// </summary>
    public sealed class MocapCoordinator : MonoBehaviour, IMocapSource {
        [Header("Mode")]
        [SerializeField] private TrackingPipeline trackingPipeline = TrackingPipeline.HolisticLegacy;
        [SerializeField] private BodyTrackingMode bodyTrackingMode = BodyTrackingMode.FullBody;

        [Header("Providers")]
        [SerializeField] private HolisticMocapProvider holisticProvider;
        [SerializeField] private TasksMocapProvider tasksProvider;

        public TrackingPipeline TrackingPipeline {
            get { return trackingPipeline; }
        }

        public BodyTrackingMode BodyTrackingMode {
            get { return bodyTrackingMode; }
        }

        public bool HasFrame {
            get {
                IMocapSource source = this.GetActiveSource();
                return source != null && source.HasFrame;
            }
        }

        public MocapFrame LatestFrame {
            get {
                IMocapSource source = this.GetActiveSource();
                return source == null ? default : source.LatestFrame;
            }
        }

        private void OnEnable() {
            this.ApplyPipelineActivation();
        }

        private void OnValidate() {
            this.ApplyPipelineActivation();
        }

        private IMocapSource GetActiveSource() {
            switch (trackingPipeline) {
                case TrackingPipeline.TasksPoseHandsFace:
                    return tasksProvider;
                case TrackingPipeline.HolisticLegacy:
                default:
                    return holisticProvider;
            }
        }

        private void ApplyPipelineActivation() {
            if (holisticProvider != null) {
                holisticProvider.enabled = trackingPipeline == TrackingPipeline.HolisticLegacy;
            }

            if (tasksProvider != null) {
                tasksProvider.enabled = trackingPipeline == TrackingPipeline.TasksPoseHandsFace;
            }
        }
    }
}

