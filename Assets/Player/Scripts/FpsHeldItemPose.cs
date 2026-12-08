/* [ 코드 설명 ] 기존 Humanoid 상체 애니메이션에 손 IK를 더해 권총을 양손으로 잡고 주사기를 오른손으로 듭니다. 스캐너는 오른손바닥을 위로 펴 원반을 얹고, 구급상자는 두 손으로 상자 양옆을 잡습니다(12-08). 손가락은 든 물건마다 쥐는 세기를 따로 둡니다. 장비별 그립 회전과 가슴 기준 손 위치를 분리하며 하체·이동·원본 모델은 변경하지 않습니다. */
using UnityEngine;

namespace VoidLast.Player
{
    [RequireComponent(typeof(Animator))]
    public sealed class FpsHeldItemPose : MonoBehaviour
    {
        [SerializeField] Quaternion pistolRightRotation = Quaternion.identity;
        [SerializeField] Quaternion pistolLeftRotation = Quaternion.identity;
        [SerializeField] Quaternion syringeRightRotation = Quaternion.identity;
        [SerializeField] Vector3 pistolHandPosition = new Vector3(0.07f, -0.03f, 0.32f);
        [SerializeField] Vector3 pistolAimPosition = new Vector3(0.045f, 0.13f, 0.38f);
        [SerializeField] Vector3 supportHandOffset = new Vector3(-0.075f, -0.015f, 0.035f);
        [SerializeField] Vector3 syringeHandPosition = new Vector3(0.2f, -0.12f, 0.25f);
        [Tooltip("스캐너(손바닥 홀로그램 원반): 오른손바닥을 위로 펴 가슴 앞에 내민다 (가슴 기준 손목 위치, 손 뼈 회전). 12-08")]
        [SerializeField] Vector3 scannerHandPosition = new Vector3(0.2f, -0.05f, 0.38f);   // 12-09: 몸 오른쪽 앞으로 내밀어 원반이 보이게 (예전 0.13, -0.12, 0.28은 배꼽 앞)
        [SerializeField] Quaternion scannerRightRotation = new Quaternion(-0.53177f, -0.12536f, -0.83095f, 0.10502f);
        [Tooltip("구급상자: 손잡이 없이 두 손바닥으로 상자 양옆을 잡는다. 오른손 위치(가슴 기준), 왼손은 좌우 대칭. 12-08")]
        [SerializeField] Vector3 medkitHandPosition = new Vector3(0.14f, -0.185f, 0.30f);
        [SerializeField] Quaternion medkitRightRotation = new Quaternion(-0.42442f, -0.47577f, -0.52141f, 0.56713f);
        [SerializeField] Quaternion medkitLeftRotation = new Quaternion(0.56713f, 0.52141f, -0.47577f, 0.42442f);
        [SerializeField] HumanBodyBones[] fingerBones;
        [SerializeField] Quaternion[] closedFingerRotations;
        [Header("손가락 쥐는 세기 (closedFingerRotations 기준 배수, 1 = 기본 그립, 1.6 ≈ 꽉 쥔 주먹). 12-07")]
        [SerializeField] float pistolGrip = 1.5f;
        [SerializeField] float supportGrip = 1.2f;
        [SerializeField] float scannerGrip = 0.12f;   // 12-08: 원반을 얹은 손바닥, 손가락만 살짝
        [SerializeField] float medkitGrip = 0.6f;   // 12-08: 상자 옆면에 손바닥을 대고 손가락만 살짝 굽힌다 (양손)
        [SerializeField] float itemGrip = 1f;   // 주사기 등 파밍 아이템: 예전과 같은 세기
        [Header("고개 위아래 (12-09): 보는 방향(카메라 위아래)만큼 목·머리를 숙이고 든다. 다른 대원 화면에서 어디를 보는지 보이게")]
        [Tooltip("목이 맡는 비율")]
        [SerializeField, Range(0, 1)] float neckPitchShare = 0.4f;
        [Tooltip("머리가 맡는 비율")]
        [SerializeField, Range(0, 1)] float headPitchShare = 0.45f;
        [Tooltip("숙이거나 드는 최대 각도(도)")]
        [SerializeField, Range(0, 89)] float maxHeadPitch = 60f;
        Transform neck, head;
        Quaternion neckBefore, headBefore;
        bool headApplied;
        Animator animator;
        FpsEquipment equipment;
        FpsInventory inventory;
        FpsMotor motor;
        FpsUniqueItem unique;
        Transform chest, player, cameraPivot;
        float rightWeight, leftWeight, aim, rightCurl, leftCurl;
        Quaternion rightGoal, leftGoal, rightIkOffset = Quaternion.identity, leftIkOffset = Quaternion.identity;
        bool rightCalibrated, leftCalibrated;
        public Vector3 RightTarget { get; private set; }
        public Vector3 LeftTarget { get; private set; }
        public float RightWeight => rightWeight;
        public float LeftWeight => leftWeight;

        void Awake()
        {
            animator = GetComponent<Animator>(); equipment = GetComponentInParent<FpsEquipment>();
            inventory = GetComponentInParent<FpsInventory>(); motor = GetComponentInParent<FpsMotor>();
            unique = GetComponentInParent<FpsUniqueItem>();
            player = equipment.transform; cameraPivot = player.Find("CameraPivot");
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck); head = animator.GetBoneTransform(HumanBodyBones.Head);
            HelmetFollowsHead.Apply(animator);   // 12-09: 헬멧이 가슴뼈에 붙어 있어 고개를 숙여도 안 움직이던 것
        }
        void OnDisable() { RestoreHead(); rightWeight = leftWeight = aim = rightCurl = leftCurl = 0; }
        // 지난 프레임에 돌린 목·머리를 애니메이션 계산 전에 되돌린다 (애니메이터가 안 덮어쓰는 경우에도 쌓이지 않게)
        void Update() => RestoreHead();
        void RestoreHead()
        {
            if (!headApplied) return;
            headApplied = false;
            if (neck != null) neck.localRotation = neckBefore;
            if (head != null) head.localRotation = headBefore;
        }
        /// <summary>고개 위아래: 손 IK가 끝난 뒤 목·머리만 돌리므로 손·든 물건 위치는 바뀌지 않는다.
        /// 권총 조준 중에는 이미 상체 전체가 보는 방향을 따라가므로(OnAnimatorIK의 LookAt) 그만큼 뺀다.</summary>
        void PitchHead()
        {
            if (motor.IsDead || head == null || cameraPivot == null) return;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, cameraPivot.localEulerAngles.x), -maxHeadPitch, maxHeadPitch) * (1 - aim);
            if (Mathf.Abs(pitch) < 0.5f) return;
            Vector3 axis = player.right;
            neckBefore = neck != null ? neck.localRotation : Quaternion.identity;
            headBefore = head.localRotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(pitch * neckPitchShare, axis) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(pitch * headPitchShare, axis) * head.rotation;
            headApplied = true;
        }
        void LateUpdate()
        {
            PitchHead();
            // Humanoid IK goals use avatar axes, which differ from this model's wrist axes.
            // Measure the fixed difference only after a full-weight solve, then reuse it.
            if (!rightCalibrated && rightWeight >= 0.999f)
            {
                rightIkOffset = Quaternion.Inverse(animator.GetBoneTransform(HumanBodyBones.RightHand).rotation) * rightGoal;
                rightCalibrated = true;
            }
            if (!leftCalibrated && leftWeight >= 0.999f)
            {
                leftIkOffset = Quaternion.Inverse(animator.GetBoneTransform(HumanBodyBones.LeftHand).rotation) * leftGoal;
                leftCalibrated = true;
            }
            if (fingerBones == null || closedFingerRotations == null) return;
            // 손가락: 든 물건마다 쥐는 세기가 다르다. 구급상자는 두 손 모두 상자 옆면을 잡는다 (12-08).
            bool alive = !motor.IsDead;
            bool pistol = alive && equipment.SelectedSlot == FpsEquipment.EquipmentSlot.Pistol;
            var farming = inventory.ItemAt(inventory.SelectedIndex);
            bool scanner = alive && (farming == FarmingItemKind.Scanner || FpsUniqueItem.HoldsHandItem(inventory));
            bool medkit = alive && unique != null && unique.InHand(UniqueItemKind.Healer);
            float rightTarget = pistol ? pistolGrip : scanner ? scannerGrip : medkit ? medkitGrip : alive && farming != FarmingItemKind.None ? itemGrip : 0;
            rightCurl = Mathf.MoveTowards(rightCurl, rightTarget, Time.deltaTime * 8);
            leftCurl = Mathf.MoveTowards(leftCurl, pistol ? supportGrip : medkit ? medkitGrip : 0, Time.deltaTime * 8);
            for (int i = 0; i < fingerBones.Length && i < closedFingerRotations.Length; i++)
            {
                var bone = animator.GetBoneTransform(fingerBones[i]); if (bone == null) continue;
                bool left = fingerBones[i] >= HumanBodyBones.LeftThumbProximal && fingerBones[i] <= HumanBodyBones.LeftLittleDistal;
                float curl = left ? leftCurl : rightCurl;
                if (curl > 0.001f) bone.localRotation = Quaternion.SlerpUnclamped(bone.localRotation, closedFingerRotations[i], curl);
            }
        }
        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 1 || chest == null) return;
            bool pistol = !motor.IsDead && equipment.SelectedSlot == FpsEquipment.EquipmentSlot.Pistol;
            // 주사기·무전기 등 파밍 아이템은 오른손으로 든다. 스캐너는 손바닥을 위로 펴 원반을 얹고 가슴 앞에 내민다 (12-08)
            var held = inventory.ItemAt(inventory.SelectedIndex);
            bool scanner = !motor.IsDead && !pistol && (held == FarmingItemKind.Scanner || FpsUniqueItem.HoldsHandItem(inventory));
            bool syringe = !motor.IsDead && (held != FarmingItemKind.None || FpsUniqueItem.HoldsHandItem(inventory));
            // 구급상자: 손잡이 없이 두 손으로 상자 양옆을 잡고 가슴 앞에 든다 (12-08)
            bool medkit = !motor.IsDead && !pistol && !syringe && unique != null && unique.InHand(UniqueItemKind.Healer);
            rightWeight = Mathf.MoveTowards(rightWeight, pistol || syringe || medkit ? 1 : 0, Time.deltaTime * 8);
            leftWeight = Mathf.MoveTowards(leftWeight, pistol || medkit ? 1 : 0, Time.deltaTime * 8);
            aim = Mathf.MoveTowards(aim, pistol && equipment.IsAiming ? 1 : 0, Time.deltaTime * 8);
            Quaternion facing = player.rotation;
            float pitch = cameraPivot == null ? 0 : Mathf.Clamp(Mathf.DeltaAngle(0, cameraPivot.localEulerAngles.x), -35, 35);
            Quaternion aimRotation = facing * Quaternion.Euler(pitch * aim, 0, 0);
            Vector3 position = pistol ? Vector3.Lerp(pistolHandPosition, pistolAimPosition, aim) : scanner ? scannerHandPosition : medkit ? medkitHandPosition : syringeHandPosition;
            if (syringe && inventory.IsUsing) position += inventory.IsUsingOnOther ? new Vector3(-0.08f, 0.02f, 0.12f) : new Vector3(-0.1f, -0.02f, -0.04f);
            RightTarget = chest.position + aimRotation * position;
            LeftTarget = medkit ? chest.position + aimRotation * new Vector3(-position.x, position.y, position.z) : RightTarget + aimRotation * supportHandOffset;
            rightGoal = aimRotation * (pistol ? pistolRightRotation : scanner ? scannerRightRotation : medkit ? medkitRightRotation : syringeRightRotation);
            leftGoal = aimRotation * (medkit ? medkitLeftRotation : pistolLeftRotation);
            // 옆·뒤로 걸으면 걷기 동작이 허리를 진행 방향으로 돌린다. 손은 앞을 향한 총에 고정되어 있어 팔이 몸통을 뚫으므로
            // 총을 든 동안에는 상체(척추)를 바라보는 방향으로 되돌린다. LookAt은 손 IK보다 먼저 풀린다.
            animator.SetLookAtWeight(leftWeight, 1f, 0.7f, 0f, 0.2f);
            animator.SetLookAtPosition(chest.position + aimRotation * Vector3.forward * 10f);
            Hand(AvatarIKGoal.RightHand, RightTarget, rightGoal * rightIkOffset, rightWeight);
            Hand(AvatarIKGoal.LeftHand, LeftTarget, leftGoal * leftIkOffset, leftWeight);
            Hint(AvatarIKHint.RightElbow, chest.position + facing * new Vector3(0.4f, -0.25f, 0.05f), rightWeight);
            Hint(AvatarIKHint.LeftElbow, chest.position + facing * new Vector3(-0.4f, -0.25f, 0.05f), leftWeight);
        }
        void Hand(AvatarIKGoal hand, Vector3 position, Quaternion rotation, float weight)
        {
            animator.SetIKPositionWeight(hand, weight); animator.SetIKRotationWeight(hand, weight);
            animator.SetIKPosition(hand, position); animator.SetIKRotation(hand, rotation);
        }
        void Hint(AvatarIKHint hint, Vector3 position, float weight)
        {
            animator.SetIKHintPositionWeight(hint, weight); animator.SetIKHintPosition(hint, position);
        }
    }
}
