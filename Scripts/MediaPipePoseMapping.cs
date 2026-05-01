using UnityEngine;

namespace Games.MotionTracking {
    /// <summary>
    /// Canonical MediaPipe Pose landmark indices and connection pairs.
    /// This matches the standard "POSE_CONNECTIONS" skeleton used by MediaPipe visual annotations.
    ///
    /// Reference: MediaPipe Pose (33 landmarks) topology.
    /// </summary>
    public static class MediaPipePoseMapping {
        public enum PoseLandmarkIndex {
            Nose = 0,
            LeftEyeInner = 1,
            LeftEye = 2,
            LeftEyeOuter = 3,
            RightEyeInner = 4,
            RightEye = 5,
            RightEyeOuter = 6,
            LeftEar = 7,
            RightEar = 8,
            MouthLeft = 9,
            MouthRight = 10,
            LeftShoulder = 11,
            RightShoulder = 12,
            LeftElbow = 13,
            RightElbow = 14,
            LeftWrist = 15,
            RightWrist = 16,
            LeftPinky = 17,
            RightPinky = 18,
            LeftIndex = 19,
            RightIndex = 20,
            LeftThumb = 21,
            RightThumb = 22,
            LeftHip = 23,
            RightHip = 24,
            LeftKnee = 25,
            RightKnee = 26,
            LeftAnkle = 27,
            RightAnkle = 28,
            LeftHeel = 29,
            RightHeel = 30,
            LeftFootIndex = 31,
            RightFootIndex = 32,
        }

        /// <summary>
        /// Flattened connection pairs (a,b,a,b,...) representing the canonical pose skeleton.
        /// </summary>
        public static readonly int[] PoseConnections = new int[] {
            // Face
            (int)PoseLandmarkIndex.Nose, (int)PoseLandmarkIndex.LeftEyeInner,
            (int)PoseLandmarkIndex.LeftEyeInner, (int)PoseLandmarkIndex.LeftEye,
            (int)PoseLandmarkIndex.LeftEye, (int)PoseLandmarkIndex.LeftEyeOuter,
            (int)PoseLandmarkIndex.LeftEyeOuter, (int)PoseLandmarkIndex.LeftEar,

            (int)PoseLandmarkIndex.Nose, (int)PoseLandmarkIndex.RightEyeInner,
            (int)PoseLandmarkIndex.RightEyeInner, (int)PoseLandmarkIndex.RightEye,
            (int)PoseLandmarkIndex.RightEye, (int)PoseLandmarkIndex.RightEyeOuter,
            (int)PoseLandmarkIndex.RightEyeOuter, (int)PoseLandmarkIndex.RightEar,

            (int)PoseLandmarkIndex.MouthLeft, (int)PoseLandmarkIndex.MouthRight,

            // Torso
            (int)PoseLandmarkIndex.LeftShoulder, (int)PoseLandmarkIndex.RightShoulder,
            (int)PoseLandmarkIndex.LeftShoulder, (int)PoseLandmarkIndex.LeftHip,
            (int)PoseLandmarkIndex.RightShoulder, (int)PoseLandmarkIndex.RightHip,
            (int)PoseLandmarkIndex.LeftHip, (int)PoseLandmarkIndex.RightHip,

            // Left arm
            (int)PoseLandmarkIndex.LeftShoulder, (int)PoseLandmarkIndex.LeftElbow,
            (int)PoseLandmarkIndex.LeftElbow, (int)PoseLandmarkIndex.LeftWrist,
            (int)PoseLandmarkIndex.LeftWrist, (int)PoseLandmarkIndex.LeftPinky,
            (int)PoseLandmarkIndex.LeftWrist, (int)PoseLandmarkIndex.LeftIndex,
            (int)PoseLandmarkIndex.LeftWrist, (int)PoseLandmarkIndex.LeftThumb,
            (int)PoseLandmarkIndex.LeftPinky, (int)PoseLandmarkIndex.LeftIndex,

            // Right arm
            (int)PoseLandmarkIndex.RightShoulder, (int)PoseLandmarkIndex.RightElbow,
            (int)PoseLandmarkIndex.RightElbow, (int)PoseLandmarkIndex.RightWrist,
            (int)PoseLandmarkIndex.RightWrist, (int)PoseLandmarkIndex.RightPinky,
            (int)PoseLandmarkIndex.RightWrist, (int)PoseLandmarkIndex.RightIndex,
            (int)PoseLandmarkIndex.RightWrist, (int)PoseLandmarkIndex.RightThumb,
            (int)PoseLandmarkIndex.RightPinky, (int)PoseLandmarkIndex.RightIndex,

            // Left leg
            (int)PoseLandmarkIndex.LeftHip, (int)PoseLandmarkIndex.LeftKnee,
            (int)PoseLandmarkIndex.LeftKnee, (int)PoseLandmarkIndex.LeftAnkle,
            (int)PoseLandmarkIndex.LeftAnkle, (int)PoseLandmarkIndex.LeftHeel,
            (int)PoseLandmarkIndex.LeftHeel, (int)PoseLandmarkIndex.LeftFootIndex,
            (int)PoseLandmarkIndex.LeftAnkle, (int)PoseLandmarkIndex.LeftFootIndex,

            // Right leg
            (int)PoseLandmarkIndex.RightHip, (int)PoseLandmarkIndex.RightKnee,
            (int)PoseLandmarkIndex.RightKnee, (int)PoseLandmarkIndex.RightAnkle,
            (int)PoseLandmarkIndex.RightAnkle, (int)PoseLandmarkIndex.RightHeel,
            (int)PoseLandmarkIndex.RightHeel, (int)PoseLandmarkIndex.RightFootIndex,
            (int)PoseLandmarkIndex.RightAnkle, (int)PoseLandmarkIndex.RightFootIndex,

            // Cross-ankle (helps visualize stance)
            (int)PoseLandmarkIndex.LeftAnkle, (int)PoseLandmarkIndex.RightAnkle,
        };

        public static bool TryGetPosePoint(Mediapipe.LandmarkList poseWorldLandmarks, PoseLandmarkIndex index, out Vector3 point) {
            point = Vector3.zero;

            if (poseWorldLandmarks == null || poseWorldLandmarks.Landmark == null) {
                return false;
            }

            int i = (int)index;
            if (i < 0 || i >= poseWorldLandmarks.Landmark.Count) {
                return false;
            }

            Mediapipe.Landmark landmark = poseWorldLandmarks.Landmark[i];
            point = new Vector3(landmark.X, landmark.Y, -landmark.Z);
            return true;
        }
    }
}

