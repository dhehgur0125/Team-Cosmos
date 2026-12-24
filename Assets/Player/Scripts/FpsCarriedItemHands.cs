/* [ 코드 설명 ] 내 화면(1인칭)에서 배터리·임무 물건 8가지를 쥔 장갑 손입니다(12-24). 프리팹에 이미 있는 장갑 팔(ItemArms)을 실행 중에 복사해 오른손·왼손(거울)으로 쓰고,
   물건마다 "물건 자리, 손바닥이 닿는 점, 손 방향, 팔꿈치 쪽, 손가락 굽힘"을 표(Poses)에서 읽어 맞춥니다. 새 물건은 표에 한 줄 더하면 됩니다. 다른 대원 화면(3인칭)은 FpsHeldItemPose가 맡습니다. */
using System.Collections.Generic;
using UnityEngine;

namespace VoidLast.Player
{
    public sealed class FpsCarriedItemHands
    {
        public sealed class Pose
        {
            /// <summary>물건 원점(바닥 가운데) 자리·회전·크기: 카메라 기준 (x 오른쪽·y 위·z 앞, m)</summary>
            public Vector3 item, itemEuler;
            public float scale = 1;
            /// <summary>오른손바닥이 닿는 점(원래 크기 물건 기준, m), 손가락이 뻗는 방향, 손바닥이 보는 방향: 물건 기준</summary>
            public Vector3 grip, fingers, palm;
            /// <summary>손목에서 팔꿈치로 가는 방향: 카메라 기준</summary>
            public Vector3 elbow = new Vector3(0.35f, -0.5f, -0.8f);
            /// <summary>손가락 굽힘 (0 = 폄, 1 = 주먹). index가 0보다 작으면 curl과 같다</summary>
            public float curl = 0.6f, index = -1;
            /// <summary>엄지 첫 마디·끝 마디를 더 돌리는 각도 (도)</summary>
            public Vector3 thumb, thumbTip;
            /// <summary>왼손도 물건 반대쪽(좌우 대칭)을 잡는다</summary>
            public bool twoHands;
        }

        public static readonly Dictionary<FarmingItemKind, Pose> Poses = new Dictionary<FarmingItemKind, Pose>
        {
            { FarmingItemKind.Battery, new Pose { item = new Vector3(0.2f, -0.29f, 0.44f), itemEuler = new Vector3(8, -15, 6), scale = 0.75f,
                grip = new Vector3(0.05f, 0.062f, -0.03f), fingers = new Vector3(0.45f, 0, 0.9f), palm = new Vector3(-0.9f, 0, 0.45f), curl = 0.55f, thumb = new Vector3(0, 0, 40) } },
            { FarmingItemKind.QuarantineCard, CardPose() },
            { FarmingItemKind.AdminCard, CardPose() },
            { FarmingItemKind.Cutter, new Pose { item = new Vector3(0.12f, -0.36f, 0.5f), itemEuler = new Vector3(0, -165, 0), scale = 0.7f,
                grip = new Vector3(-0.16f, 0.215f, 0.01f), fingers = Vector3.back, palm = Vector3.down, curl = 0.95f } },
            { FarmingItemKind.FuelCoupler, new Pose { item = new Vector3(0.18f, -0.33f, 0.48f), itemEuler = new Vector3(0, -10, 0), scale = 0.6f,
                grip = new Vector3(0, 0.2f, -0.02f), fingers = Vector3.forward, palm = Vector3.down, curl = 0.6f } },
            { FarmingItemKind.ToolKit, new Pose { item = new Vector3(0.2f, -0.4f, 0.48f), itemEuler = new Vector3(0, -12, 0), scale = 0.65f,
                grip = new Vector3(0, 0.245f, -0.02f), fingers = Vector3.forward, palm = Vector3.down, curl = 0.95f } },
            { FarmingItemKind.PowerModule, new Pose { item = new Vector3(0, -0.39f, 0.52f), itemEuler = new Vector3(15, 0, 0), scale = 0.6f,
                grip = new Vector3(0.205f, 0.2f, -0.13f), fingers = new Vector3(0, 0.37f, 0.93f), palm = Vector3.left, curl = 0.3f, twoHands = true } },
            { FarmingItemKind.PowerCell, new Pose { item = new Vector3(0, -0.46f, 0.5f), itemEuler = new Vector3(12, 0, 0), scale = 0.55f,
                grip = new Vector3(0.138f, 0.3f, -0.02f), fingers = Vector3.forward, palm = Vector3.left, curl = 0.4f, twoHands = true } },
        };

        /// <summary>카드 집기: 3인칭(FpsHeldItemPose.CardPose)과 같은 손 방향으로, 세로로 세운 카드의 오른쪽 위 귀퉁이를 엄지 끝(내 쪽)과 검지 끝(바깥쪽)으로 집는다.
        /// 3인칭과 달리 카드 앞면이 나를 본다. 손가락 각도는 두 손끝이 카드를 사이에 두고 맞닿게 계산한 값</summary>
        static Pose CardPose() => new Pose { item = new Vector3(0.1f, -0.13f, 0.36f), itemEuler = new Vector3(0, 278, 82), scale = 0.5f,
            grip = new Vector3(-0.025f, -0.001f, -0.156f), fingers = new Vector3(0.709f, -0.636f, 0.305f), palm = new Vector3(-0.337f, 0.075f, 0.939f),
            curl = 0.6f, index = 0.67f, thumb = new Vector3(-9, 31, 1), thumbTip = new Vector3(-6, -4, 6) };

        // 장갑 팔(원래 권총 쥔 자세)에서 잰 값: 팔 원점 기준. 손가락은 +z, 손바닥은 -x, 엄지 쪽이 +y
        static readonly Vector3 PalmPoint = new Vector3(0.162f, 1.595f, 0.175f);
        static readonly Quaternion HandBasis = Basis(Vector3.forward, Vector3.left);
        static readonly string[] FingerNames = { "Pointer", "Middle", "Second", "Pinky" };
        static readonly Vector3 Fist = new Vector3(35, 80, 55);   // 마디 3개의 굽힘 각도 (curl = 1)
        const string RightArms = "ItemArms (AmmoPack)";

        sealed class Arm
        {
            public Transform root, hand, thumb, thumbTip;
            public readonly Transform[] fingers = new Transform[12];
            public readonly Quaternion[] fingerRest = new Quaternion[12];
            public Vector3 wrist, elbow;
            public Quaternion forearm, handRest, thumbRest, thumbTipRest;
        }

        readonly Arm _right, _left;
        /// <summary>FpsLocalVisibility에 1인칭으로 등록할 렌더러</summary>
        public readonly List<Renderer> Renderers = new List<Renderer>();

        /// <summary>camera 아래 있는 장갑 팔을 복사해 holder(카메라와 같은 자리·방향) 아래에 둔다. 팔이 없으면 null</summary>
        public static FpsCarriedItemHands Create(Transform camera, Transform holder)
        {
            var source = camera != null ? camera.Find(RightArms) : null;
            return source == null ? null : new FpsCarriedItemHands(source, holder);
        }

        FpsCarriedItemHands(Transform source, Transform holder)
        {
            _right = Build(source, holder, "Carried Item Hand R");
            _left = Build(source, holder, "Carried Item Hand L");
        }

        Arm Build(Transform source, Transform holder, string name)
        {
            var go = Object.Instantiate(source.gameObject, holder, false);
            go.name = name;
            var arm = new Arm { root = go.transform };
            arm.root.localPosition = Vector3.zero; arm.root.localRotation = Quaternion.identity; arm.root.localScale = Vector3.one;
            Transform forearm = null;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Forearm.R") forearm = t;
                else if (t.name == "Hand.R") arm.hand = t;
                else if (t.name == "Thumb1.R") arm.thumb = t;
                else if (t.name == "Thumb3.R") arm.thumbTip = t;
                else for (int f = 0; f < 4; f++) for (int j = 0; j < 3; j++)
                    if (t.name == FingerNames[f] + (j + 1) + ".R") { arm.fingers[f * 3 + j] = t; arm.fingerRest[f * 3 + j] = t.localRotation; }
            }
            arm.wrist = arm.root.InverseTransformPoint(arm.hand.position);
            arm.elbow = arm.root.InverseTransformPoint(forearm.position);
            arm.forearm = Quaternion.Inverse(arm.root.rotation) * forearm.rotation;
            arm.handRest = Quaternion.Inverse(arm.root.rotation) * arm.hand.rotation;
            arm.thumbRest = arm.thumb.localRotation; arm.thumbTipRest = arm.thumbTip.localRotation;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                // 손목·손가락을 원래 자세에서 많이 돌리므로 저장된 크기로 화면 밖 판정을 하면 손이 사라질 수 있다
                if (r is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
                Renderers.Add(r);
            }
            go.SetActive(false);
            return arm;
        }

        public void Hide() { _right.root.gameObject.SetActive(false); _left.root.gameObject.SetActive(false); }

        public void Show(Pose pose)
        {
            Place(_right, pose, false);
            _right.root.gameObject.SetActive(true);
            if (pose.twoHands) Place(_left, pose, true);
            _left.root.gameObject.SetActive(pose.twoHands);
        }

        static void Place(Arm arm, Pose pose, bool left)
        {
            Quaternion item = Quaternion.Euler(pose.itemEuler);
            Vector3 grip = pose.item + item * (pose.scale * (left ? Mirror(pose.grip) : pose.grip));
            Vector3 fingers = item * (left ? Mirror(pose.fingers) : pose.fingers), palm = item * (left ? Mirror(pose.palm) : pose.palm);
            // 왼손은 거울에 비친 오른손으로 풀고 마지막에 뒤집는다
            if (left) { grip = Mirror(grip); fingers = Mirror(fingers); palm = Mirror(palm); }
            Quaternion hand = Basis(fingers, palm) * Quaternion.Inverse(HandBasis);
            Vector3 wrist = grip + hand * (arm.wrist - PalmPoint);
            // 팔뚝은 화면 아래 바깥으로 빠지게 돌리고, 손은 손목에서 따로 돌린다
            Quaternion root = Quaternion.FromToRotation(hand * (arm.elbow - arm.wrist), pose.elbow) * hand;
            Vector3 position = wrist - root * arm.wrist;
            arm.root.localPosition = left ? Mirror(position) : position;
            arm.root.localRotation = left ? new Quaternion(root.x, -root.y, -root.z, root.w) : root;
            arm.root.localScale = left ? new Vector3(-1, 1, 1) : Vector3.one;
            arm.hand.localRotation = Quaternion.Inverse(arm.forearm) * (Quaternion.Inverse(root) * hand * arm.handRest);
            for (int i = 0; i < arm.fingers.Length; i++)
            {
                if (arm.fingers[i] == null) continue;
                float curl = i < 3 && pose.index >= 0 ? pose.index : pose.curl;
                float rest = Mathf.DeltaAngle(0, arm.fingerRest[i].eulerAngles.z);
                arm.fingers[i].localRotation = arm.fingerRest[i] * Quaternion.Euler(0, 0, Fist[i % 3] * curl - rest);
            }
            arm.thumb.localRotation = arm.thumbRest * Quaternion.Euler(pose.thumb);
            arm.thumbTip.localRotation = arm.thumbTipRest * Quaternion.Euler(pose.thumbTip);
        }

        static Quaternion Basis(Vector3 fingers, Vector3 palm) => Quaternion.LookRotation(fingers, -palm);
        static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
    }
}
