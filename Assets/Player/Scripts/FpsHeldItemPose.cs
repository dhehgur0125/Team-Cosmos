/* [ 코드 설명 ] 기존 Humanoid 상체 애니메이션에 손 IK를 더해 권총을 양손으로 잡고 주사기를 오른손으로 듭니다. 스캐너는 오른손바닥을 위로 펴 원반을 얹고, 구급상자는 두 손으로 상자 양옆을 잡습니다(12-08). 손가락은 든 물건마다 쥐는 세기를 따로 둡니다. 배터리·임무 물건 8가지는 자세 표(TryHold)대로 한 손 쥐기·카드 집기·옆으로 늘어뜨리기·두 손 안기로 듭니다(12-09). 장비별 그립 회전과 가슴 기준 손 위치를 분리하며 하체·이동·원본 모델은 변경하지 않습니다. */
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
        [Header("든 물건 자세 (12-09): 전력 셀처럼 무거운 물건을 안으면 상체를 뒤로 젖히는 속도(도/초)")]
        [SerializeField, Min(1)] float leanSpeed = 30f;
        [Tooltip("기획서 걷기 표: 한 손 물건을 들면 왼팔은 걷기 동작대로 흔든다. 두 발 앞뒤 간격 1m당 팔 각도(도). 상체 레이어가 팔을 대기 자세로 잡고 있어서 따로 흔든다")]
        [SerializeField, Min(0)] float leftArmSwingPerMeter = 50f;
        Transform neck, head, spine, leftUpperArm, leftFoot, rightFoot;
        Quaternion neckBefore, headBefore, spineBefore, leftArmBefore;
        bool headApplied, spineApplied, leftArmApplied;
        HoldPose carryPose;
        bool carrying;
        float lean;
        Animator animator;
        FpsEquipment equipment;
        FpsInventory inventory;
        FpsMotor motor;
        FpsUniqueItem unique;
        Transform chest, player, cameraPivot;
        float rightWeight, leftWeight, aim, rightCurl, leftCurl, rightThumbCurl, rightIndexCurl, medkitThumb;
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
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot); rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            HelmetFollowsHead.Apply(animator);   // 12-09: 헬멧이 가슴뼈에 붙어 있어 고개를 숙여도 안 움직이던 것
        }
        void OnDisable() { RestoreHead(); rightWeight = leftWeight = aim = rightCurl = leftCurl = rightThumbCurl = rightIndexCurl = medkitThumb = lean = 0; carrying = false; }
        // 지난 프레임에 돌린 목·머리를 애니메이션 계산 전에 되돌린다 (애니메이터가 안 덮어쓰는 경우에도 쌓이지 않게)
        void Update() => RestoreHead();
        void RestoreHead()
        {
            if (spineApplied) { spineApplied = false; spine.localRotation = spineBefore; }
            if (leftArmApplied) { leftArmApplied = false; leftUpperArm.localRotation = leftArmBefore; }
            if (!headApplied) return;
            headApplied = false;
            if (neck != null) neck.localRotation = neckBefore;
            if (head != null) head.localRotation = headBefore;
        }
        /// <summary>한 손 물건: 오른발이 앞에 있으면 왼팔이 앞으로 (걷기처럼 엇갈려 흔든다). 서 있으면 두 발 간격이 없어 흔들지 않는다.</summary>
        void SwingLeftArm()
        {
            if (!carrying || carryPose.style == HoldStyle.TwoHand || leftUpperArm == null || leftFoot == null || rightFoot == null) return;
            float stride = Vector3.Dot(rightFoot.position - leftFoot.position, player.forward);
            float angle = Mathf.Clamp(stride * leftArmSwingPerMeter, -25, 25);
            if (Mathf.Abs(angle) < 0.5f) return;
            leftArmBefore = leftUpperArm.localRotation;
            leftUpperArm.rotation = Quaternion.AngleAxis(-angle, player.right) * leftUpperArm.rotation;
            leftArmApplied = true;
        }
        /// <summary>무거운 물건(전력 셀): 손 IK가 끝난 뒤 허리뼈를 뒤로 젖힌다. 팔·손·물건(손 뼈 아래)이 같이 따라간다.</summary>
        void LeanBack()
        {
            lean = Mathf.MoveTowards(lean, carrying ? carryPose.lean : 0, Time.deltaTime * leanSpeed);
            if (lean < 0.01f || spine == null) return;
            spineBefore = spine.localRotation;
            spine.rotation = Quaternion.AngleAxis(-lean, player.right) * spine.rotation;
            spineApplied = true;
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
            CurlFingers();
            SwingLeftArm();
            LeanBack();
        }
        // 구급상자를 잡은 엄지 3마디 (12-24): 굽히기만 하면 엄지가 상자 속을 지나 앞면으로 끝이 튀어나왔다 → 상자 바깥 옆면에 세워 붙인다.
        // 두 손의 엄지 뼈 축이 좌우 대칭이라 같은 값을 쓴다
        static readonly Quaternion[] MedkitThumb =
        {
            new Quaternion(-0.38461f, 0.33176f, -0.49061f, -0.70803f), new Quaternion(0.02876f, 0.22815f, 0.04291f, -0.97226f), new Quaternion(-0.01739f, 0.13729f, -0.01167f, -0.99031f)
        };
        void CurlFingers()
        {
            if (fingerBones == null || closedFingerRotations == null) return;
            // 손가락: 든 물건마다 쥐는 세기가 다르다. 구급상자는 두 손 모두 상자 옆면을 잡는다 (12-08).
            bool alive = !motor.IsDead;
            bool pistol = alive && equipment.SelectedSlot == FpsEquipment.EquipmentSlot.Pistol;
            var farming = inventory.ItemAt(inventory.SelectedIndex);
            bool scanner = alive && (farming == FarmingItemKind.Scanner || FpsUniqueItem.HoldsHandItem(inventory));
            bool medkit = alive && unique != null && unique.InHand(UniqueItemKind.Healer);
            bool carry = alive && carrying;
            float rightTarget = pistol ? pistolGrip : carry ? carryPose.curl : scanner ? scannerGrip : medkit ? medkitGrip : alive && farming != FarmingItemKind.None ? itemGrip : 0;
            rightCurl = Mathf.MoveTowards(rightCurl, rightTarget, Time.deltaTime * 8);
            // 카드 집기(12-09): 엄지·검지만 따로 굽혀 두 손가락 끝이 만나게 한다. 값이 없으면 다른 손가락과 같다
            rightThumbCurl = Mathf.MoveTowards(rightThumbCurl, carry && carryPose.thumbCurl >= 0 ? carryPose.thumbCurl : rightTarget, Time.deltaTime * 8);
            rightIndexCurl = Mathf.MoveTowards(rightIndexCurl, carry && carryPose.indexCurl >= 0 ? carryPose.indexCurl : rightTarget, Time.deltaTime * 8);
            leftCurl = Mathf.MoveTowards(leftCurl, pistol ? supportGrip : medkit ? medkitGrip : carry && carryPose.style == HoldStyle.TwoHand ? carryPose.curl : 0, Time.deltaTime * 8);
            medkitThumb = Mathf.MoveTowards(medkitThumb, medkit ? 1 : 0, Time.deltaTime * 8);
            for (int i = 0; i < fingerBones.Length && i < closedFingerRotations.Length; i++)
            {
                var bone = animator.GetBoneTransform(fingerBones[i]); if (bone == null) continue;
                var b = fingerBones[i];
                bool left = b >= HumanBodyBones.LeftThumbProximal && b <= HumanBodyBones.LeftLittleDistal;
                float curl = left ? leftCurl
                    : b >= HumanBodyBones.RightThumbProximal && b <= HumanBodyBones.RightThumbDistal ? rightThumbCurl
                    : b >= HumanBodyBones.RightIndexProximal && b <= HumanBodyBones.RightIndexDistal ? rightIndexCurl
                    : rightCurl;
                if (curl > 0.001f) bone.localRotation = Quaternion.SlerpUnclamped(bone.localRotation, closedFingerRotations[i], curl);
                int thumb = left ? b - HumanBodyBones.LeftThumbProximal : b - HumanBodyBones.RightThumbProximal;
                if (medkitThumb > 0.001f && thumb >= 0 && thumb < MedkitThumb.Length) bone.localRotation = Quaternion.Slerp(bone.localRotation, MedkitThumb[thumb], medkitThumb);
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
            // 배터리·임무 물건: 자세 표대로 든다 (12-09). 두 손 물건은 왼손도 쓴다
            carrying = !motor.IsDead && !pistol && TryHold(held, out carryPose);
            bool twoHands = carrying && carryPose.style == HoldStyle.TwoHand;
            rightWeight = Mathf.MoveTowards(rightWeight, pistol || syringe || medkit ? 1 : 0, Time.deltaTime * 8);
            leftWeight = Mathf.MoveTowards(leftWeight, pistol || medkit || twoHands ? 1 : 0, Time.deltaTime * 8);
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
            if (carrying) CarryTargets(facing);
            // 옆·뒤로 걸으면 걷기 동작이 허리를 진행 방향으로 돌린다. 손은 앞을 향한 총에 고정되어 있어 팔이 몸통을 뚫으므로
            // 총을 든 동안에는 상체(척추)를 바라보는 방향으로 되돌린다. LookAt은 손 IK보다 먼저 풀린다.
            animator.SetLookAtWeight(leftWeight, 1f, 0.7f, 0f, 0.2f);
            animator.SetLookAtPosition(chest.position + aimRotation * Vector3.forward * 10f);
            Hand(AvatarIKGoal.RightHand, RightTarget, rightGoal * rightIkOffset, rightWeight);
            Hand(AvatarIKGoal.LeftHand, LeftTarget, leftGoal * leftIkOffset, leftWeight);
            Hint(AvatarIKHint.RightElbow, chest.position + facing * (carrying && carryPose.elbow != Vector3.zero ? carryPose.elbow : new Vector3(0.4f, -0.25f, 0.05f)), rightWeight);
            Hint(AvatarIKHint.LeftElbow, chest.position + facing * new Vector3(-0.4f, -0.25f, 0.05f), leftWeight);
        }
        void CarryTargets(Quaternion facing)
        {
            var p = carryPose;
            Vector3 item = chest.position + facing * (p.item + CrouchOffset(inventory.ItemAt(inventory.SelectedIndex)) * Mathf.SmoothStep(0, 1, motor.CrouchFraction));
            item.y = Mathf.Max(item.y, player.position.y + FloorClearance);   // 앉아도 물건(바닥 원점)이 바닥에 안 닿게, 팔을 굽혀 들어 올린다
            Quaternion itemRotation = facing * Quaternion.Euler(p.itemEuler);
            Quaternion rightInItem = RightHandInItem(p);
            rightGoal = itemRotation * rightInItem;
            RightTarget = item + itemRotation * p.grip - rightGoal * PalmPoint(p.style);
            if (p.style != HoldStyle.TwoHand) return;
            // 왼손: 물건 기준 좌우(x) 대칭. 두 손 물건은 좌우 대칭 모양이다
            leftGoal = itemRotation * Basis(Mirror(p.fingers), Mirror(p.palm)) * Quaternion.Inverse(LeftHandBasis);
            LeftTarget = item + itemRotation * Mirror(p.grip) + leftGoal * PalmPoint(p.style);
        }

        // ───── 든 물건 자세 표 (12-09, 다른 대원 화면) ─────
        public enum HoldStyle { OneHand, Pinch, Hang, TwoHand }
        public struct HoldPose
        {
            public HoldStyle style;
            /// <summary>물건 원점(바닥 가운데) 자리: 가슴뼈 기준, 몸이 보는 방향 (x 오른쪽·y 위·z 앞, m)</summary>
            public Vector3 item;
            /// <summary>물건 회전 (몸 방향 기준, 도)</summary>
            public Vector3 itemEuler;
            /// <summary>오른손바닥 가운데(집기는 엄지와 검지 사이 오목한 곳)가 닿는 점: 물건 기준 (m)</summary>
            public Vector3 grip;
            /// <summary>오른손 손가락이 뻗는 방향, 손바닥이 보는 방향: 물건 기준</summary>
            public Vector3 fingers, palm;
            /// <summary>손가락 굽힘 (closedFingerRotations 배수)</summary>
            public float curl;
            /// <summary>상체를 뒤로 젖히는 각도 (도)</summary>
            public float lean;
            /// <summary>엄지·검지만 따로 굽히는 세기. 0보다 작으면 curl과 같다</summary>
            public float thumbCurl, indexCurl;
            /// <summary>오른쪽 팔꿈치가 향하는 곳: 가슴뼈 기준 (m). 0이면 기본 (0.4, -0.25, 0.05)</summary>
            public Vector3 elbow;
            /// <summary>3인칭 모델 크기 배수. 0이면 바닥 모델 크기 그대로</summary>
            public float scale;
        }
        static HoldPose Pose(HoldStyle style, Vector3 item, Vector3 itemEuler, Vector3 grip, Vector3 fingers, Vector3 palm, float curl, float lean = 0) =>
            new HoldPose { style = style, item = item, itemEuler = itemEuler, grip = grip, fingers = fingers, palm = palm, curl = curl, lean = lean, thumbCurl = -1, indexCurl = -1 };
        /// <summary>카드 집기 (12-09, 사용자 확인): 손목을 펴고 팔꿈치를 69°로 굽혀 손을 가슴 위 앞으로 올리고,
        /// 엄지 끝(뒷면)과 검지 끝(앞면)으로 세로로 세운 카드의 오른쪽 위 귀퉁이를 집는다. 카드 앞면이 앞을 본다. 실제 카드 크기(0.47배)</summary>
        static HoldPose CardPose()
        {
            var pose = Pose(HoldStyle.Pinch, new Vector3(0.0142f, 0.1426f, 0.2873f), new Vector3(0, 90, 90), new Vector3(0.0089f, -0.0315f, 0.0967f),
                new Vector3(0.612f, 0.764f, -0.204f), new Vector3(-0.325f, 0.008f, -0.946f), 0.6f);
            pose.thumbCurl = 0.55f; pose.indexCurl = 0.85f;
            pose.elbow = new Vector3(0.3f, -0.3f, -0.05f);
            pose.scale = 0.47f;
            return pose;
        }

        /// <summary>절단기 (12-24, 사용자 선택 3안): 예전에는 날이 아래로 30°라 손목이 새끼손가락 쪽으로 67° 꺾였다.
        /// 날을 위로 들어 손잡이가 팔뚝과 거의 직각이 되게 하면 손목이 약 29°만 꺾인다. 팔꿈치는 몸 뒤쪽을 향한다</summary>
        static HoldPose CutterPose()
        {
            var pose = Pose(HoldStyle.OneHand, new Vector3(0.235f, -0.394f, 0.36f), new Vector3(0, -90, 25), new Vector3(-0.16f, 0.2f, -0.015f), Vector3.down, Vector3.forward, 1.4f);
            pose.elbow = new Vector3(0.38f, -0.25f, -0.15f);
            return pose;
        }

        /// <summary>물건마다 드는 자세. 새 물건은 여기에 한 줄 더한다. 모델 원점은 바닥 가운데, 위가 +y.</summary>
        public static bool TryHold(FarmingItemKind kind, out HoldPose pose)
        {
            switch (kind)
            {
                // 한 손 쥐기: 원통 가운데를 감아 쥐고 오른쪽 허리 앞, 위쪽을 살짝 앞으로 (손전등 들 듯)
                case FarmingItemKind.Battery: pose = Pose(HoldStyle.OneHand, new Vector3(0.2f, -0.5f, 0.2f), new Vector3(15, 0, 0), new Vector3(0.057f, 0.109f, 0), Vector3.forward, Vector3.left, 1.3f); return true;
                // 집기: 엄지 끝·검지 끝으로 세로 카드 귀퉁이를 집어 가슴 위 앞에 든다 (CardPose)
                case FarmingItemKind.QuarantineCard:
                case FarmingItemKind.AdminCard: pose = CardPose(); return true;
                // 한 손 쥐기: 팔꿈치를 굽혀 손잡이를 허리 앞에 쥐고 날(+x)이 앞·위 25° (CutterPose)
                case FarmingItemKind.Cutter: pose = CutterPose(); return true;
                // 한 손 쥐기: 관 가운데를 쥐고 허리 옆, 긴 쪽이 앞뒤 (파이프 들고 다니듯)
                case FarmingItemKind.FuelCoupler: pose = Pose(HoldStyle.OneHand, new Vector3(0.29f, -0.55f, 0.1f), new Vector3(0, -90, 0), new Vector3(0, 0.15f, -0.06f), Vector3.down, Vector3.forward, 1.3f); return true;
                // 늘어뜨리기: 위 손잡이를 쥐고 팔을 내려 오른쪽 허벅지 바깥 (서류 가방 들듯)
                case FarmingItemKind.ToolKit: pose = Pose(HoldStyle.Hang, new Vector3(0.33f, -0.95f, 0), new Vector3(0, -90, 0), new Vector3(0, 0.225f, -0.012f), Vector3.down, Vector3.forward, 1.4f); return true;
                // 두 손 안기: 팔꿈치를 굽혀 양옆 뒤쪽을 잡고 배 앞 (12-24: 낮게 들면 팔이 다 펴져 뒤쪽이 배에 묻힘)
                case FarmingItemKind.PowerModule: pose = Pose(HoldStyle.TwoHand, new Vector3(0, -0.37f, 0.37f), Vector3.zero, new Vector3(0.205f, 0.13f, -0.06f), new Vector3(0, -0.2f, 1).normalized, Vector3.left, 0.7f); return true;
                // 두 손 안기: 끌어안듯 세워 가슴~배 앞, 상체를 뒤로 젖혀 무게감
                case FarmingItemKind.PowerCell: pose = Pose(HoldStyle.TwoHand, new Vector3(0, -0.6f, 0.21f), Vector3.zero, new Vector3(0.138f, 0.33f, 0.02f), Vector3.forward, Vector3.left, 0.9f, 6f); return true;
                default: pose = default; return false;
            }
        }
        /// <summary>앉았을 때만 더하는 자리 (12-24): 한쪽 무릎을 세우고 앉으면 오른쪽 허벅지가 허리 앞에 와서, 물건을 다리 바깥이나 위로 비켜 든다</summary>
        static Vector3 CrouchOffset(FarmingItemKind kind)
        {
            switch (kind)
            {
                case FarmingItemKind.Battery: return new Vector3(0.03f, 0.16f, 0.06f);
                case FarmingItemKind.Cutter: return new Vector3(0.08f, 0.01f, 0.08f);
                case FarmingItemKind.FuelCoupler: return new Vector3(0.12f, 0.08f, 0);
                case FarmingItemKind.ToolKit: return new Vector3(0.12f, 0, 0);
                case FarmingItemKind.PowerModule: return new Vector3(0.09f, 0.05f, 0);
                case FarmingItemKind.PowerCell: return new Vector3(0.07f, 0.13f, 0.05f);
                default: return Vector3.zero;
            }
        }
        const float FloorClearance = 0.08f;   // 발(플레이어 원점)에서 물건 바닥까지 최소 높이 (m)
        // 손 뼈 축 (이 모델): 오른손은 손가락 +x·손바닥 -y, 왼손은 손가락 -x·손바닥 +y (프리팹 손가락 뼈 위치로 잰 값)
        static readonly Quaternion RightHandBasis = Basis(Vector3.right, Vector3.down), LeftHandBasis = Basis(Vector3.left, Vector3.up);
        static Quaternion Basis(Vector3 fingers, Vector3 palm) => Quaternion.LookRotation(fingers, -palm);
        static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        /// <summary>오른손바닥 가운데(집기는 엄지와 검지 사이 오목한 곳): 손 뼈 기준. 왼손은 부호를 모두 뒤집은 값</summary>
        static Vector3 PalmPoint(HoldStyle style) => style == HoldStyle.Pinch ? new Vector3(0.06f, -0.03f, 0.03f) : new Vector3(0.075f, -0.03f, 0);
        static Quaternion RightHandInItem(HoldPose p) => Basis(p.fingers, p.palm) * Quaternion.Inverse(RightHandBasis);
        /// <summary>물건을 오른손 뼈 아래에 붙일 자리 (FpsCarriedItemView). 손이 어디로 가든 물건이 손을 따라간다.</summary>
        public static void ItemInRightHand(HoldPose p, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Inverse(RightHandInItem(p));
            position = PalmPoint(p.style) - rotation * p.grip;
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
