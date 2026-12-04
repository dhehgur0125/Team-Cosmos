/* [ 코드 설명 ] 숨을 수 있는 캐비닛 하나 (프리팹 VOID_LAST_HideCabinet 루트).
   - 번호(id)로 모든 PC에서 같은 캐비닛을 가리킨다. 층 씬에 놓는 메뉴(Hiding/1 Place Hide Cabinets)가 0부터 매긴다.
   - 누가 숨어 있는지는 대원 쪽(FpsHiding.Cabinet)에 있고, 이 스크립트는 그 값이 바뀔 때 문을 열었다 닫고 소리를 낸다.
     그래서 다른 PC에서도 문이 같이 움직인다 (따로 네트워크 물체가 필요 없음).
   - 문 위 표시등: 비어 있으면 희미한 초록, 누가 숨어 있으면 주황.
   좌표: 앞 = +Z(문 쪽), 원점 = 바닥 가운데. 안쪽 바닥 높이 0.14m. */
using System.Collections.Generic;
using UnityEngine;

namespace VoidLast.Player
{
    [DisallowMultipleComponent]
    public sealed class HideCabinet : MonoBehaviour
    {
        [Tooltip("층 안에서 캐비닛 번호 (0부터). 모든 PC에서 같아야 한다")]
        public int id = -1;
        [Tooltip("경첩 축에 원점이 있는 문 (Y축으로 돌면 열림)")]
        public Transform door;
        [Tooltip("문 위 표시등")]
        public Renderer statusLight;
        public AudioSource audioSource;
        public AudioClip openClip, closeClip;
        [Tooltip("문이 열리는 각도 (Y축, 바깥쪽)")]
        public float openAngle = 100f;

        public static readonly List<HideCabinet> All = new List<HideCabinet>();
        static readonly Dictionary<int, HideCabinet> byId = new Dictionary<int, HideCabinet>();
        static int nextTempId = 1000;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); byId.Clear(); nextTempId = 1000; }

        public static HideCabinet Find(int cabinetId) => cabinetId >= 0 && byId.TryGetValue(cabinetId, out var c) && c != null ? c : null;

        // 문 움직임: 열림 정도 0~1. 누가 드나들면 OpenFor(초) 동안 열렸다가 닫힌다
        float openAmount, openUntil = -1f;
        bool closeSoundPending;
        FpsHiding lastOccupant;
        bool started;
        MaterialPropertyBlock block;

        static readonly Color EmptyColor = new Color(0.12f, 1f, 0.4f) * 1.6f;
        static readonly Color TakenColor = new Color(1f, 0.5f, 0.08f) * 2.2f;

        /// <summary>안에 선 대원의 발 위치 (안쪽 바닥 위)</summary>
        public Vector3 InsidePoint => transform.TransformPoint(new Vector3(0f, 0.16f, 0.0f));
        /// <summary>문 바로 앞 (드나들 때 지나는 곳)</summary>
        public Vector3 DoorwayPoint => transform.TransformPoint(new Vector3(0f, 0.05f, 0.5f));
        /// <summary>나왔을 때 서는 곳</summary>
        public Vector3 OutsidePoint => transform.TransformPoint(new Vector3(0f, 0.02f, 0.9f));
        /// <summary>문이 바라보는 방향 (밖)</summary>
        public Vector3 Forward => transform.forward;
        public float Yaw => transform.eulerAngles.y;
        /// <summary>몬스터가 문을 열 때 서는 곳 (몸 반지름만큼 더 떨어져서)</summary>
        public Vector3 MonsterPoint(float radius) => transform.TransformPoint(new Vector3(0f, 0f, 1.0f + radius));

        /// <summary>지금 숨어 있는 대원 (없으면 null)</summary>
        public FpsHiding Occupant => FpsHiding.OccupantOf(id);

        void Awake()
        {
            if (door == null) door = transform.Find("Model/Cabinet_Door");
            if (statusLight == null) { var t = transform.Find("Model/Cabinet_StatusLight"); if (t != null) statusLight = t.GetComponent<Renderer>(); }
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
            block = new MaterialPropertyBlock();
        }

        void OnEnable()
        {
            if (id < 0) id = nextTempId++;   // 메뉴로 놓지 않은 시험용 캐비닛
            if (byId.TryGetValue(id, out var other) && other != null && other != this)
            {
                Debug.LogWarning("[HideCabinet] 번호가 겹침: " + id + " (" + other.name + ", " + name + ") → 임시 번호를 씀", this);
                id = nextTempId++;
            }
            byId[id] = this;
            All.Add(this);
            ApplyLight(false);
        }

        void OnDisable()
        {
            All.Remove(this);
            if (byId.TryGetValue(id, out var c) && c == this) byId.Remove(id);
        }

        /// <summary>문을 seconds 동안 열어 둔다 (열리는 데 0.2초, 닫히는 데 0.2초)</summary>
        public void OpenFor(float seconds)
        {
            if (openUntil < Time.time && audioSource != null && openClip != null) audioSource.PlayOneShot(openClip, 0.8f);
            openUntil = Mathf.Max(openUntil, Time.time + seconds);
            closeSoundPending = true;
        }

        void Update()
        {
            var occupant = Occupant;
            if (!started || occupant != lastOccupant)
            {
                if (started) OpenFor(occupant != null ? FpsHiding.EnterSeconds - 0.25f : FpsHiding.ExitSeconds - 0.25f);
                ApplyLight(occupant != null);
                lastOccupant = occupant;
                started = true;
            }

            bool open = Time.time < openUntil;
            float before = openAmount;
            openAmount = Mathf.MoveTowards(openAmount, open ? 1f : 0f, Time.deltaTime / 0.2f);
            if (door != null && !Mathf.Approximately(before, openAmount))
            {
                float t = openAmount * openAmount * (3f - 2f * openAmount);
                door.localRotation = Quaternion.Euler(0f, openAngle * t, 0f);
            }
            if (!open && closeSoundPending && openAmount < 0.35f)
            {
                closeSoundPending = false;
                if (audioSource != null && closeClip != null) audioSource.PlayOneShot(closeClip, 0.9f);
            }
        }

        void ApplyLight(bool taken)
        {
            if (statusLight == null) return;
            if (block == null) block = new MaterialPropertyBlock(); // editor reload may invoke OnEnable before Awake
            statusLight.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", taken ? TakenColor : EmptyColor);
            statusLight.SetPropertyBlock(block);
        }

        /// <summary>이 캐비닛 콜라이더인지 (조준 판정용)</summary>
        public static HideCabinet From(Collider collider) => collider != null ? collider.GetComponentInParent<HideCabinet>() : null;
    }
}
