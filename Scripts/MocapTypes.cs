using Mediapipe;

namespace Games.MotionTracking {
    public enum BodyTrackingMode {
        UpperBody = 0,
        FullBody = 1,
    }

    public enum TrackingPipeline {
        HolisticLegacy = 0,
        TasksPoseHandsFace = 1,
    }

    public readonly struct MocapFrame {
        public readonly LandmarkList PoseWorldLandmarks;
        public readonly NormalizedLandmarkList FaceLandmarks;
        public readonly NormalizedLandmarkList LeftHandLandmarks;
        public readonly NormalizedLandmarkList RightHandLandmarks;

        public MocapFrame(
            LandmarkList poseWorldLandmarks,
            NormalizedLandmarkList faceLandmarks,
            NormalizedLandmarkList leftHandLandmarks,
            NormalizedLandmarkList rightHandLandmarks
        ) {
            PoseWorldLandmarks = poseWorldLandmarks;
            FaceLandmarks = faceLandmarks;
            LeftHandLandmarks = leftHandLandmarks;
            RightHandLandmarks = rightHandLandmarks;
        }

        public bool HasPoseWorld {
            get { return PoseWorldLandmarks != null && PoseWorldLandmarks.Landmark != null && PoseWorldLandmarks.Landmark.Count > 0; }
        }

        public bool HasFace {
            get { return FaceLandmarks != null && FaceLandmarks.Landmark != null && FaceLandmarks.Landmark.Count > 0; }
        }
    }

    public interface IMocapSource {
        bool HasFrame { get; }
        MocapFrame LatestFrame { get; }
    }
}

