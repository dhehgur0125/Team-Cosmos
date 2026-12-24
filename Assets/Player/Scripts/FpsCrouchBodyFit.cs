using UnityEngine;

namespace VoidLast.Player
{
    // Match the visible astronaut to the existing crouched controller without scaling its bones.
    // Animator still supplies the gait; this final pose correction lowers the pelvis and folds the legs.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FpsMotor), typeof(CharacterController))]
    [DefaultExecutionOrder(100)]
    public sealed class FpsCrouchBodyFit : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField, Min(0)] float helmetAboveHead = 0.27f;
        [SerializeField, Min(0)] float ceilingMargin = 0.04f;
        [SerializeField, Min(0)] float ankleHeight = 0.145f;
        [Tooltip("골반을 추가로 내릴 수 있는 최대 거리(m). 앉기 애니메이션 자체가 충분히 낮으면(Human Animations 무릎 꿇기) 크게 내리면 다리가 몸통을 뚫습니다.")]
        [SerializeField, Min(0)] float maxHipDrop = 0.05f;

        [Header("다리 오므리기 (2026-12-24): 앉기 동작이 무릎을 너무 넓게 벌려서, 골반 가운데에서 이 폭 안쪽으로 모은다. 서 있을 때는 안 건드림")]
        [Tooltip("골반 가운데에서 무릎까지 옆으로 벌어지는 최대 거리(m)")]
        [SerializeField, Min(0.05f)] float kneeHalfWidth = 0.18f;
        [Tooltip("골반 가운데에서 발목까지 옆으로 벌어지는 최대 거리(m)")]
        [SerializeField, Min(0.05f)] float footHalfWidth = 0.14f;
        [Tooltip("발끝이 바깥을 향하는 최대 각도(도)")]
        [SerializeField, Range(0, 60)] float footOutAngle = 15f;

        [Tooltip("바닥에 댄 무릎 관절의 최소 높이(m). 이보다 내려가면 무릎이 바닥에 파묻힌다")]
        [SerializeField, Min(0)] float kneeHeight = 0.1f;

        FpsMotor motor;
        CharacterController controller;
        Transform hips, head;
        Leg left, right;
        Vector3 hipBefore;
        bool initialized, applied, captured;
        float moving; // 0 = standing still in the crouch, 1 = crouch-walking

        sealed class Leg
        {
            public Transform upper, lower, foot, toes;
            public float side; // +1 = right, -1 = left
            public Quaternion upperBefore, lowerBefore, footBefore, flatRotation;
            public Vector3 target;
        }

        void Awake() => Initialize();

        public bool Initialize()
        {
            if (initialized) return true;
            motor = GetComponent<FpsMotor>();
            controller = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman || animator.avatar == null || !animator.avatar.isValid)
                return false;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            left = CreateLeg(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, -1);
            right = CreateLeg(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 1);
            initialized = hips != null && head != null && left != null && right != null;
            return initialized;
        }

        Leg CreateLeg(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, HumanBodyBones toes, float side)
        {
            var u = animator.GetBoneTransform(upper);
            var l = animator.GetBoneTransform(lower);
            var f = animator.GetBoneTransform(foot);
            if (u == null || l == null || f == null) return null;
            return new Leg { upper = u, lower = l, foot = f, toes = animator.GetBoneTransform(toes), side = side,
                flatRotation = Quaternion.Inverse(transform.rotation) * f.rotation };
        }

        // Clear last frame's correction before Animator evaluates, including when culled.
        void Update() => RestorePose();
        void OnDisable() => RestorePose();
        void LateUpdate()
        {
            if (!Initialize() || motor.IsDead) return;
            // The crouch-walk clips carry their own leg cycle; re-solving the knees every frame while moving
            // fights it, so the correction fades out as soon as the player moves and back in when they stop.
            moving = Mathf.MoveTowards(moving, motor.LocalVelocity.sqrMagnitude > 0.01f ? 1 : 0, Time.deltaTime * 6);
            ApplyPose(motor.CrouchFraction * (1 - moving));
            TuckLegs(motor.CrouchFraction * (1 - moving));   // 앉아 걷기 동작은 다리가 이미 모여 있고, 옆걸음은 벌려야 해서 그대로 둔다
        }

        /// <summary>앉은 자세의 벌어진 무릎·발을 안쪽으로 모은다 (모든 앉은 자세 공통, 든 물건과 상관없음)</summary>
        void TuckLegs(float crouchFraction)
        {
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(crouchFraction));
            if (weight <= 0.001f) return;
            CaptureBefore();
            Tuck(left, weight);
            Tuck(right, weight);
            applied = true;
        }

        void Tuck(Leg leg, float weight)
        {
            float scale = Mathf.Abs(transform.lossyScale.y);
            Vector3 outward = transform.right * leg.side;
            float center = Vector3.Dot(hips.position, outward);
            Vector3 hip = leg.upper.position, knee = leg.lower.position, foot = leg.foot.position;
            Quaternion footRotation = leg.foot.rotation;
            float a = Vector3.Distance(hip, knee), b = Vector3.Distance(knee, foot);
            float footOut = Vector3.Dot(foot, outward) - center;
            Vector3 target = foot + outward * ((Limit(footOut, footHalfWidth * scale) - footOut) * weight);
            float kneeOut = Vector3.Dot(knee, outward) - center;
            float wantedKnee = center + Limit(kneeOut, kneeHalfWidth * scale);
            float over = Mathf.Clamp01((kneeOut - kneeHalfWidth * scale) / 0.05f);

            // The knee can only move on the circle around the hip-foot line; pick the point on it with the wanted width.
            Vector3 delta = target - hip;
            if (a < 0.001f || b < 0.001f || delta.sqrMagnitude < 0.000001f) return;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            Vector3 direction = delta.normalized;
            float along = (a * a + distance * distance - b * b) / (2 * distance);
            float radius = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Vector3 middle = hip + direction * along;
            Vector3 across = Vector3.ProjectOnPlane(outward, direction);
            if (radius < 0.001f || across.magnitude < 0.05f) return;
            float slope = across.magnitude; // = Dot(across.normalized, outward)
            across /= slope;
            Vector3 front = Vector3.Cross(direction, across);
            if (Vector3.Dot(front, transform.forward) < 0) front = -front;   // knees always point forward
            float cos = Mathf.Clamp((wantedKnee - Vector3.Dot(middle, outward)) / (radius * slope), -0.95f, 0.95f);
            // Swing the knee from the clip's angle to the wanted one, so entering and leaving the crouch stays smooth.
            float from = Mathf.Atan2(Vector3.Dot(knee - middle, front), Vector3.Dot(knee - middle, across));
            float angle = Mathf.Lerp(from, Mathf.Acos(cos), weight * over);
            Vector3 newKnee = middle + (across * Mathf.Cos(angle) + front * Mathf.Sin(angle)) * radius;
            // A kneeling knee rests on the floor instead of sinking into it: push it forward and bring the foot along.
            float lift = transform.position.y + kneeHeight * scale - newKnee.y;
            Vector3 thigh = newKnee - hip, flat = Vector3.ProjectOnPlane(thigh, Vector3.up);
            float drop = thigh.y + lift * weight;
            if (lift > 0 && flat.sqrMagnitude > 0.0001f && Mathf.Abs(drop) < a)
            {
                newKnee = hip + flat.normalized * Mathf.Sqrt(a * a - drop * drop) + Vector3.up * drop;
                target = newKnee + (target - newKnee).normalized * b;
            }

            leg.upper.rotation = Quaternion.FromToRotation(knee - hip, newKnee - hip) * leg.upper.rotation;
            leg.lower.rotation = Quaternion.FromToRotation(leg.foot.position - leg.lower.position, target - leg.lower.position) * leg.lower.rotation;
            leg.foot.rotation = footRotation;
            if (leg.toes == null) return;
            Vector3 toe = Vector3.ProjectOnPlane(leg.toes.position - leg.foot.position, Vector3.up);
            if (toe.sqrMagnitude < 0.0001f) return;
            float turnedOut = Vector3.SignedAngle(transform.forward, toe, Vector3.up) * leg.side;
            if (turnedOut > footOutAngle && turnedOut < 120)
                leg.foot.rotation = Quaternion.AngleAxis((footOutAngle - turnedOut) * leg.side * weight, Vector3.up) * footRotation;
        }

        // Beyond the limit keep a little of the clip's own motion so the legs do not look locked in place.
        static float Limit(float value, float limit) => value <= limit ? value : limit + (value - limit) * 0.15f;

        void CaptureBefore()
        {
            if (captured) return;
            hipBefore = hips.localPosition;
            CaptureRotations(left);
            CaptureRotations(right);
            captured = true;
        }

        static void CaptureRotations(Leg leg)
        {
            leg.upperBefore = leg.upper.localRotation;
            leg.lowerBefore = leg.lower.localRotation;
            leg.footBefore = leg.foot.localRotation;
        }

        public void ApplyPose(float crouchFraction)
        {
            if (!Initialize() || crouchFraction <= 0.001f || motor.IsDead) return;
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(crouchFraction * 4));
            if (weight <= 0) return;
            float worldScale = Mathf.Abs(transform.lossyScale.y);
            float modelScale = Mathf.Abs(animator.transform.lossyScale.y);
            float top = transform.position.y + (controller.center.y + controller.height * 0.5f - ceilingMargin) * worldScale;
            // Controller height already eases through the transition; nudge the helmet toward it, but only a little:
            // folding the legs further than the crouch clip itself pushes the knees into the torso.
            float excess = Mathf.Min(Mathf.Max(0, head.position.y + helmetAboveHead * modelScale - top), maxHipDrop * worldScale) * weight;
            if (excess < 0.001f) return; // The clip already fits (or the player is moving); leave its leg pose untouched.
            weight = excess / Mathf.Max(0.001f, maxHipDrop * worldScale);
            CaptureBefore();
            Capture(left);
            Capture(right);
            hips.position -= Vector3.up * excess;
            Solve(left, weight);
            Solve(right, weight);
            applied = true;
        }

        void Capture(Leg leg)
        {
            leg.target = leg.foot.position;
            leg.target.y = Mathf.Max(leg.target.y, transform.position.y + ankleHeight * Mathf.Abs(transform.lossyScale.y));
        }

        void Solve(Leg leg, float weight)
        {
            Vector3 target = Vector3.Lerp(leg.foot.position, leg.target, weight);
            Quaternion footRotation = Quaternion.Slerp(leg.foot.rotation, transform.rotation * leg.flatRotation, weight);
            float a = Vector3.Distance(leg.upper.position, leg.lower.position);
            float b = Vector3.Distance(leg.lower.position, leg.foot.position);
            Vector3 delta = target - leg.upper.position;
            if (a < 0.001f || b < 0.001f || delta.sqrMagnitude < 0.000001f) return;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            Vector3 direction = delta.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(transform.forward + Vector3.up * 2, direction).normalized;
            if (bend.sqrMagnitude < 0.01f) bend = Vector3.ProjectOnPlane(transform.right, direction).normalized;
            // Ease in from the clip's own knee direction; without this the knees popped for one frame
            // whenever a crouch-walk started or stopped (12-24).
            Vector3 clipBend = Vector3.ProjectOnPlane(leg.lower.position - leg.upper.position, direction);
            if (clipBend.sqrMagnitude > 0.0001f) bend = Vector3.Slerp(clipBend.normalized, bend, weight).normalized;
            float along = (a * a + distance * distance - b * b) / (2 * distance);
            float side = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Vector3 knee = leg.upper.position + direction * along + bend * side;
            leg.upper.rotation = Quaternion.FromToRotation(leg.lower.position - leg.upper.position, knee - leg.upper.position) * leg.upper.rotation;
            leg.lower.rotation = Quaternion.FromToRotation(leg.foot.position - leg.lower.position, target - leg.lower.position) * leg.lower.rotation;
            leg.foot.rotation = footRotation;
        }

        public void RestorePose()
        {
            if (!applied || !initialized) return;
            hips.localPosition = hipBefore;
            Restore(left);
            Restore(right);
            applied = captured = false;
        }

        static void Restore(Leg leg)
        {
            leg.upper.localRotation = leg.upperBefore;
            leg.lower.localRotation = leg.lowerBefore;
            leg.foot.localRotation = leg.footBefore;
        }
    }
}
