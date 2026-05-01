using UnityEngine;

using UniHumanoid;
using UniVRM10;

namespace Games.MotionTracking {
    /// <summary>
    /// Motion driver for a loaded humanoid avatar:
    /// - Subscribes to VRMLoader avatar events
    /// - Gets humanoid bones from Animator
    /// - Applies body + face motion from MediaPipeUnity (HolisticMocapProvider)
    ///
    /// MVP behavior:
    /// - Body: drives major bones (hips/spine/head, arms, legs) using pose world landmarks
    /// - Face: drives blink + mouth-open expressions using face landmarks (VRM10 Expression system)
    /// </summary>
    public sealed class MotionController : MonoBehaviour {
        [Header("Dependencies")]
        // The loader that emits AvatarLoaded events.
        [SerializeField] private VRMLoader vrmLoader;
        [SerializeField] private MocapCoordinator mocapCoordinator;

        [Header("Smoothing")]
        // Exponential smoothing coefficient (higher = snappier). Set <= 0 to disable.
        [SerializeField] private float smoothing = 12f;

        private Animator currentAnimator;
        private Vrm10Instance vrm10Instance;
        private Humanoid humanoid;

        private Transform hipsBone;
        private Transform spineBone;
        private Transform chestBone;
        private Transform neckBone;
        private Transform headBone;

        private Transform leftUpperArmBone;
        private Transform leftLowerArmBone;
        private Transform rightUpperArmBone;
        private Transform rightLowerArmBone;

        private Transform leftUpperLegBone;
        private Transform leftLowerLegBone;
        private Transform rightUpperLegBone;
        private Transform rightLowerLegBone;

        private Quaternion hipsRotationBaseline;
        private Quaternion spineRotationBaseline;
        private Quaternion chestRotationBaseline;
        private Quaternion neckRotationBaseline;
        private Quaternion headRotationBaseline;

        private Vector3 leftUpperArmDirBaseline;
        private Vector3 leftLowerArmDirBaseline;
        private Vector3 rightUpperArmDirBaseline;
        private Vector3 rightLowerArmDirBaseline;

        private Vector3 leftUpperLegDirBaseline;
        private Vector3 leftLowerLegDirBaseline;
        private Vector3 rightUpperLegDirBaseline;
        private Vector3 rightLowerLegDirBaseline;

        private bool trackingBaselineCaptured;
        private Quaternion trackedTorsoRotationBaseline;
        private Quaternion trackedHeadRotationBaseline;

        private void Awake() {
            if (vrmLoader == null) {
                Debug.LogError("MotionController: VRMLoader reference is not assigned.");
                return;
            }

            // Decoupled wiring: MotionController does not need to know about UI/loader internals.
            vrmLoader.AvatarLoaded += this.HandleAvatarLoaded;
        }

        private void OnDestroy() {
            if (vrmLoader != null) {
                vrmLoader.AvatarLoaded -= this.HandleAvatarLoaded;
            }
        }

        private void Update() {
            if (headBone == null) {
                return;
            }

            if (mocapCoordinator == null || !mocapCoordinator.HasFrame) {
                return;
            }

            MocapFrame frame = mocapCoordinator.LatestFrame;
            if (frame.HasPoseWorld) {
                this.ApplyBodyMotion(frame.PoseWorldLandmarks, mocapCoordinator.BodyTrackingMode);
            }

            if (frame.HasFace) {
                this.ApplyFaceMotion(frame.FaceLandmarks);
            }
        }

        private void ApplyBodyMotion(Mediapipe.LandmarkList poseWorldLandmarks, BodyTrackingMode bodyTrackingMode) {
            if (poseWorldLandmarks == null || poseWorldLandmarks.Landmark == null) {
                return;
            }

            if (poseWorldLandmarks.Landmark.Count < 33) {
                return;
            }

            Vector3 leftShoulder = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftShoulder]);
            Vector3 rightShoulder = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightShoulder]);
            Vector3 leftHip = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftHip]);
            Vector3 rightHip = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightHip]);

            Vector3 torsoUp = ((leftShoulder + rightShoulder) * 0.5f) - ((leftHip + rightHip) * 0.5f);
            Vector3 torsoRight = rightShoulder - leftShoulder;
            if (torsoUp.sqrMagnitude < 1e-6f || torsoRight.sqrMagnitude < 1e-6f) {
                return;
            }

            Quaternion trackedTorsoRotation = Quaternion.LookRotation(Vector3.Cross(torsoUp.normalized, torsoRight.normalized).normalized, torsoUp.normalized);

            Vector3 leftEar = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftEar]);
            Vector3 rightEar = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightEar]);
            Vector3 nose = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.Nose]);

            Vector3 headRight = rightEar - leftEar;
            Vector3 headUp = torsoUp;
            Vector3 headForward = Vector3.Cross(headUp.normalized, headRight.normalized).normalized;
            if (headForward.sqrMagnitude < 1e-6f) {
                headForward = trackedTorsoRotation * Vector3.forward;
            }

            Quaternion trackedHeadRotation = Quaternion.LookRotation(headForward, headUp.normalized);

            if (!trackingBaselineCaptured) {
                trackedTorsoRotationBaseline = trackedTorsoRotation;
                trackedHeadRotationBaseline = trackedHeadRotation;
                trackingBaselineCaptured = true;
            }

            Quaternion torsoDelta = trackedTorsoRotation * Quaternion.Inverse(trackedTorsoRotationBaseline);
            Quaternion headDelta = trackedHeadRotation * Quaternion.Inverse(trackedHeadRotationBaseline);

            this.ApplyBoneRotation(hipsBone, hipsRotationBaseline, torsoDelta);
            this.ApplyBoneRotation(spineBone, spineRotationBaseline, torsoDelta);
            this.ApplyBoneRotation(chestBone, chestRotationBaseline, torsoDelta);
            this.ApplyBoneRotation(neckBone, neckRotationBaseline, headDelta);
            this.ApplyBoneRotation(headBone, headRotationBaseline, headDelta);

            // Arms
            Vector3 leftElbow = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftElbow]);
            Vector3 leftWrist = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftWrist]);
            Vector3 rightElbow = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightElbow]);
            Vector3 rightWrist = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightWrist]);

            this.ApplyBoneDirection(leftUpperArmBone, leftUpperArmDirBaseline, leftElbow - leftShoulder);
            this.ApplyBoneDirection(leftLowerArmBone, leftLowerArmDirBaseline, leftWrist - leftElbow);
            this.ApplyBoneDirection(rightUpperArmBone, rightUpperArmDirBaseline, rightElbow - rightShoulder);
            this.ApplyBoneDirection(rightLowerArmBone, rightLowerArmDirBaseline, rightWrist - rightElbow);

            if (bodyTrackingMode == BodyTrackingMode.FullBody) {
                // Legs
                Vector3 leftKnee = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftKnee]);
                Vector3 leftAnkle = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.LeftAnkle]);
                Vector3 rightKnee = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightKnee]);
                Vector3 rightAnkle = this.ToUnity(poseWorldLandmarks.Landmark[(int)MediaPipePoseMapping.PoseLandmarkIndex.RightAnkle]);

                this.ApplyBoneDirection(leftUpperLegBone, leftUpperLegDirBaseline, leftKnee - leftHip);
                this.ApplyBoneDirection(leftLowerLegBone, leftLowerLegDirBaseline, leftAnkle - leftKnee);
                this.ApplyBoneDirection(rightUpperLegBone, rightUpperLegDirBaseline, rightKnee - rightHip);
                this.ApplyBoneDirection(rightLowerLegBone, rightLowerLegDirBaseline, rightAnkle - rightKnee);
            }
        }

        private void ApplyFaceMotion(Mediapipe.NormalizedLandmarkList faceLandmarks) {
            if (vrm10Instance == null) {
                return;
            }

            if (faceLandmarks == null || faceLandmarks.Landmark == null || faceLandmarks.Landmark.Count < 400) {
                return;
            }

            // Eye openness (face mesh indices):
            // Left: top=159, bottom=145. Right: top=386, bottom=374.
            float leftEyeOpen = this.Distance2D(faceLandmarks.Landmark[159], faceLandmarks.Landmark[145]);
            float rightEyeOpen = this.Distance2D(faceLandmarks.Landmark[386], faceLandmarks.Landmark[374]);

            // Mouth openness (upper/lower inner lip indices): 13 and 14.
            float mouthOpen = this.Distance2D(faceLandmarks.Landmark[13], faceLandmarks.Landmark[14]);

            float blinkLeft = Mathf.Clamp01(1f - (leftEyeOpen / 0.015f));
            float blinkRight = Mathf.Clamp01(1f - (rightEyeOpen / 0.015f));
            float aa = Mathf.Clamp01(mouthOpen / 0.04f);

            Vrm10RuntimeExpression expression = vrm10Instance.Runtime.Expression;
            expression.SetWeight(ExpressionKey.BlinkLeft, blinkLeft);
            expression.SetWeight(ExpressionKey.BlinkRight, blinkRight);
            expression.SetWeight(ExpressionKey.Aa, aa);
        }

        /// <summary>
        /// Called whenever the loader finishes importing a VRM avatar.
        /// Validates a humanoid rig and caches the head bone reference.
        /// </summary>
        private void HandleAvatarLoaded(GameObject avatarRoot) {
            if (avatarRoot == null) {
                this.ClearAvatarReferences();
                return;
            }

            Animator animator = avatarRoot.GetComponent<Animator>();
            if (animator == null) {
                Debug.LogWarning("MotionController: Loaded avatar has no Animator component.");
                this.ClearAvatarReferences();
                return;
            }

            if (!animator.isHuman) {
                Debug.LogWarning("MotionController: Loaded avatar Animator is not Humanoid. Cannot map HumanBodyBones.Head.");
                this.ClearAvatarReferences();
                return;
            }

            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) {
                Debug.LogWarning("MotionController: Could not resolve Head bone from humanoid avatar.");
                this.ClearAvatarReferences();
                return;
            }

            currentAnimator = animator;
            vrm10Instance = avatarRoot.GetComponent<Vrm10Instance>();
            humanoid = avatarRoot.GetComponent<Humanoid>();
            if (humanoid == null) {
                humanoid = avatarRoot.AddComponent<Humanoid>();
            }

            humanoid.AssignBonesFromAnimator();

            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
            neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
            headBone = head;

            leftUpperArmBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLowerArmBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rightUpperArmBone = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLowerArmBone = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);

            leftUpperLegBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            leftLowerLegBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            rightUpperLegBone = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            rightLowerLegBone = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);

            hipsRotationBaseline = hipsBone != null ? hipsBone.rotation : Quaternion.identity;
            spineRotationBaseline = spineBone != null ? spineBone.rotation : Quaternion.identity;
            chestRotationBaseline = chestBone != null ? chestBone.rotation : Quaternion.identity;
            neckRotationBaseline = neckBone != null ? neckBone.rotation : Quaternion.identity;
            headRotationBaseline = headBone.rotation;

            leftUpperArmDirBaseline = this.GetBaselineDirection(leftUpperArmBone, leftLowerArmBone);
            leftLowerArmDirBaseline = this.GetBaselineDirection(leftLowerArmBone, animator.GetBoneTransform(HumanBodyBones.LeftHand));
            rightUpperArmDirBaseline = this.GetBaselineDirection(rightUpperArmBone, rightLowerArmBone);
            rightLowerArmDirBaseline = this.GetBaselineDirection(rightLowerArmBone, animator.GetBoneTransform(HumanBodyBones.RightHand));

            leftUpperLegDirBaseline = this.GetBaselineDirection(leftUpperLegBone, leftLowerLegBone);
            leftLowerLegDirBaseline = this.GetBaselineDirection(leftLowerLegBone, animator.GetBoneTransform(HumanBodyBones.LeftFoot));
            rightUpperLegDirBaseline = this.GetBaselineDirection(rightUpperLegBone, rightLowerLegBone);
            rightLowerLegDirBaseline = this.GetBaselineDirection(rightLowerLegBone, animator.GetBoneTransform(HumanBodyBones.RightFoot));

            trackingBaselineCaptured = false;
        }

        /// <summary>
        /// Clears cached bone references so Update() becomes a no-op.
        /// </summary>
        private void ClearAvatarReferences() {
            currentAnimator = null;
            vrm10Instance = null;
            humanoid = null;

            hipsBone = null;
            spineBone = null;
            chestBone = null;
            neckBone = null;
            headBone = null;

            leftUpperArmBone = null;
            leftLowerArmBone = null;
            rightUpperArmBone = null;
            rightLowerArmBone = null;

            leftUpperLegBone = null;
            leftLowerLegBone = null;
            rightUpperLegBone = null;
            rightLowerLegBone = null;

            hipsRotationBaseline = Quaternion.identity;
            spineRotationBaseline = Quaternion.identity;
            chestRotationBaseline = Quaternion.identity;
            neckRotationBaseline = Quaternion.identity;
            headRotationBaseline = Quaternion.identity;

            leftUpperArmDirBaseline = Vector3.zero;
            leftLowerArmDirBaseline = Vector3.zero;
            rightUpperArmDirBaseline = Vector3.zero;
            rightLowerArmDirBaseline = Vector3.zero;

            leftUpperLegDirBaseline = Vector3.zero;
            leftLowerLegDirBaseline = Vector3.zero;
            rightUpperLegDirBaseline = Vector3.zero;
            rightLowerLegDirBaseline = Vector3.zero;

            trackingBaselineCaptured = false;
            trackedTorsoRotationBaseline = Quaternion.identity;
            trackedHeadRotationBaseline = Quaternion.identity;
        }

        private void ApplyBoneRotation(Transform bone, Quaternion baseline, Quaternion delta) {
            if (bone == null) {
                return;
            }

            Quaternion target = delta * baseline;
            bone.rotation = this.Smooth(bone.rotation, target);
        }

        private void ApplyBoneDirection(Transform bone, Vector3 baselineDirection, Vector3 targetDirection) {
            if (bone == null) {
                return;
            }

            if (baselineDirection.sqrMagnitude < 1e-6f) {
                return;
            }

            if (targetDirection.sqrMagnitude < 1e-6f) {
                return;
            }

            Quaternion delta = Quaternion.FromToRotation(baselineDirection.normalized, targetDirection.normalized);
            Quaternion target = delta * bone.rotation;
            bone.rotation = this.Smooth(bone.rotation, target);
        }

        private Quaternion Smooth(Quaternion current, Quaternion target) {
            if (smoothing <= 0f) {
                return target;
            }

            float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            return Quaternion.Slerp(current, target, t);
        }

        private Vector3 GetBaselineDirection(Transform from, Transform to) {
            if (from == null || to == null) {
                return Vector3.zero;
            }

            return (to.position - from.position);
        }

        private Vector3 ToUnity(Mediapipe.Landmark landmark) {
            // MediaPipe pose_world_landmarks: right-handed coordinates where Z generally points away from camera.
            // For a quick MVP, convert to Unity by flipping Z so forward is +Z in Unity.
            return new Vector3(landmark.X, landmark.Y, -landmark.Z);
        }

        private float Distance2D(Mediapipe.NormalizedLandmark a, Mediapipe.NormalizedLandmark b) {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}

