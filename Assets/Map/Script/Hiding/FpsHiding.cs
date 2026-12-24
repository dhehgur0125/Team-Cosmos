/* [ 코드 설명 ] 대원 한 명의 캐비닛 숨기 (FpsHealth.Awake가 모든 대원에게 붙임).
   기획서 "VOID LAST 개편 기획서: 학습형 추격 AI" — 숨는 곳 규칙.
   - F로 들어가고 나온다(각 0.8초). 한 칸에 한 명. 안에서는 문틈으로 밖을 본다(좌우 ±35°, 위아래 조금만).
   - 숨어 있으면(들어간 뒤 0.8초) 몬스터가 보지도·느끼지도·때리지도 못한다 → 쫓던 몬스터는 놓치고 마지막 위치 주변을 뒤진다.
     (StairSafeZone.Contains(FpsHealth)가 IsConcealed를 함께 본다. 모든 몬스터 AI가 그 판정을 쓴다)
   - 눈 있는 몬스터가 들어가는 모습을 봤으면(들어가기 시작할 때·다 들어갔을 때) 그 캐비닛을 열러 온다.
   - (2026-12-07 삭제) 눈 없는 몬스터가 문 소리를 듣고 열러 오던 규칙은 없앴다. 캐비닛 문 소리도 없음.
   - 나올 때는 문 앞에서 몬스터·벽과 겹치지 않는 빈자리로 나온다(ExitSpot). 몬스터에 밀려 캐비닛 안에 끼면 저절로 다시 꺼낸다(TickStuck, 2026-12-24).
   - 끌려 나오면 그 몬스터의 피해만큼 입고, 몬스터는 2~3초 멈춘다(그 틈에 도망).
   - 숨어 있는 동안 임무 방을 지키는 것으로 치지 않는다(F2·F3·F4 MissionDirector).
   판정(누가 어느 칸에 들어갔나, 몬스터 반응)은 방장(혼자 시험이면 자기 PC)이 하고, 번호는 FpsNetworkPlayer._hideCabinet로 모두에게 간다.
   들어가고 나오는 움직임·시점·화면 안내는 내 대원에서만 한다. 다른 PC는 위치(NetworkTransform)와 문 움직임(HideCabinet)으로 본다. */
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VoidLast.Monster;

namespace VoidLast.Player
{
    [DisallowMultipleComponent]
    public sealed class FpsHiding : MonoBehaviour
    {
        public const float EnterSeconds = 0.8f, ExitSeconds = 0.8f, PulledSeconds = 0.45f;
        /// <summary>캐비닛을 조준해 F를 누를 수 있는 거리</summary>
        public const float ReachDistance = 2.2f;

        static readonly List<FpsHiding> all = new List<FpsHiding>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); Local = null; }

        /// <summary>이 PC에서 조작하는 대원</summary>
        public static FpsHiding Local { get; private set; }

        FpsNetworkPlayer net;
        FpsHealth health;
        CharacterController controller;
        FpsLook look;
        FpsInput input;
        Camera view;

        int localCabinet = -1;            // 혼자 시험(네트워크 없음)일 때의 번호
        float serverEnteredAt, serverLeftAt = -10f;
        bool serverSealed;                // 방장: 다 들어가 몬스터에게서 숨겨졌는지
        int restoreViewCabinet = -1;
        float restoreViewUntil;
        int observed = -1;
        float observedAt;

        enum Anim { None, Entering, Hidden, Exiting }
        Anim anim;
        float animStart, animLength, yawFrom, pitchFrom;
        Vector3 animFrom, exitPoint;
        float stuckSince = -1f;
        HideCabinet animCabinet;
        bool bodyHidden;
        readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        float pendingUntil, pulledAt = -10f;

        bool Networked => net != null && net.IsSpawned;
        /// <summary>이 PC가 숨기 판정을 하는지 (방장, 또는 네트워크 없는 혼자 시험)</summary>
        public bool IsServerSide => !Networked || net.IsServer;
        bool IsLocalOwner => Networked ? net.IsOwner : (input != null && input.enabled);

        /// <summary>숨어 있는 캐비닛 번호 (-1 = 없음). 모든 PC에서 같다</summary>
        public int Cabinet => Networked ? net.HideCabinetId : localCabinet;
        public bool InCabinet => Cabinet >= 0;
        public FpsHealth Health => health;
        /// <summary>다 들어가서 몬스터에게서 숨겨졌는지 (들어가는 0.8초 동안은 아직 보임)</summary>
        public bool Concealed => InCabinet && (IsServerSide ? serverSealed : Time.time - observedAt >= EnterSeconds);
        /// <summary>내 대원: 들어가기·나오기 움직임 중이거나 숨어 있는지</summary>
        public bool Busy => anim != Anim.None;

        public static bool IsConcealed(FpsHealth player)
        {
            if (player == null) return false;
            var h = player.GetComponent<FpsHiding>();
            return h != null && h.Concealed;
        }

        public static bool IsInCabinet(FpsHealth player)
        {
            if (player == null) return false;
            var h = player.GetComponent<FpsHiding>();
            return h != null && h.InCabinet;
        }

        public static FpsHiding OccupantOf(int cabinetId)
        {
            if (cabinetId < 0) return null;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].Cabinet == cabinetId) return all[i];
            return null;
        }

        void Awake()
        {
            health = GetComponent<FpsHealth>();
            controller = GetComponent<CharacterController>();
            look = GetComponent<FpsLook>();
            input = GetComponent<FpsInput>();
            all.Add(this);
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (Local == this) { ReleaseLocal(); Local = null; }
        }

        void OnDisable()
        {
            if (anim != Anim.None && Local == this) ReleaseLocal();
        }

        void Update()
        {
            if (net == null) net = GetComponent<FpsNetworkPlayer>();
            if (restoreViewCabinet >= 0 && IsLocalOwner)
            {
                var restored = HideCabinet.Find(restoreViewCabinet);
                if (restored != null && Cabinet == restoreViewCabinet)
                {
                    observed = Cabinet; observedAt = Time.time - EnterSeconds;
                    anim = Anim.Hidden; animCabinet = restored; HideBody(true);
                    look?.SetView(restored.Yaw, 0); look?.SetLimit(restored.Yaw, 35f, -22f, 14f);
                    FpsInput.HideLock = true; restoreViewCabinet = -1;
                }
                else if (Time.unscaledTime < restoreViewUntil) return;
                else { if (restored != null) Teleport(restored.OutsidePoint); restoreViewCabinet = -1; ReleaseLocal(); }
            }
            int now = Cabinet;
            if (now != observed)
            {
                int before = observed;
                observed = now; observedAt = Time.time;
                if (IsLocalOwner) OnMyCabinetChanged(before, now);
            }
            if (IsServerSide) ServerTick();
            if (IsLocalOwner) { Local = this; OwnerTick(); }
        }

        // ------------------------------------------------------------------ 방장(판정)

        /// <summary>방장: 이 대원을 캐비닛에 들인다. 비어 있고 가까워야 한다</summary>
        public bool ServerEnter(int cabinetId)
        {
            if (!IsServerSide || InCabinet || health == null || health.IsDead) return false;
            if (Time.time - serverLeftAt < 0.3f) return false;
            var cabinet = HideCabinet.Find(cabinetId);
            if (cabinet == null || OccupantOf(cabinetId) != null) return false;
            if ((transform.position - cabinet.OutsidePoint).sqrMagnitude > 3.2f * 3.2f) return false;
            SetCabinet(cabinetId);
            VoidLast.Monster.AdaptiveChaseDirector.RecordHide(cabinetId);
            serverEnteredAt = Time.time;
            serverSealed = false;
            Notice(cabinet, true);
            Debug.Log("[Hide] " + name + " → 캐비닛 " + cabinetId + " (" + cabinet.name + ")");
            return true;
        }

        /// <summary>Server-only rejoin reservation: no new entry sound or learning reward.</summary>
        public bool ServerRestoreCabinet(int cabinetId)
        {
            if (net == null) net = GetComponent<FpsNetworkPlayer>();
            if (!IsServerSide || InCabinet || health == null || health.IsDead) return false;
            var cabinet = HideCabinet.Find(cabinetId);
            if (cabinet == null || !cabinet.isActiveAndEnabled || cabinet.gameObject.scene != gameObject.scene || OccupantOf(cabinetId) != null) return false;
            SetCabinet(cabinetId); serverEnteredAt = Time.time - EnterSeconds; serverSealed = true;
            return true;
        }

        public void ReceiveRejoinPosition(int cabinetId, Vector3 position)
        {
            if (net == null) net = GetComponent<FpsNetworkPlayer>();
            if (!IsLocalOwner || health == null || health.IsDead) return;
            Teleport(position);
            restoreViewCabinet = cabinetId;
            restoreViewUntil = Time.unscaledTime + 2f;
            if (cabinetId < 0) ReleaseLocal();
            else FpsInput.HideLock = true;
        }

        /// <summary>방장: 캐비닛에서 내보낸다. pulled = 몬스터가 열어 끌어냄</summary>
        public void ServerExit(bool pulled, GameObject by)
        {
            if (!IsServerSide || !InCabinet) return;
            int was = Cabinet;
            SetCabinet(-1);
            serverSealed = false;
            serverLeftAt = Time.time;
            Debug.Log("[Hide] " + name + " ← 캐비닛 " + was + (pulled ? " (끌려 나옴: " + (by != null ? by.name : "?") + ")" : ""));
            if (pulled)
            {
                Vector3 from = by != null ? by.transform.position : transform.position;
                if (Networked) net.SendPulledOut(from); else OnPulledOut(from);
            }
        }

        void SetCabinet(int cabinetId)
        {
            if (Networked) net.ServerSetHideCabinet(cabinetId);
            else localCabinet = cabinetId;
        }

        void ServerTick()
        {
            if (!InCabinet) return;
            var cabinet = HideCabinet.Find(Cabinet);
            if (cabinet == null || health == null || health.IsDead) { ServerExit(false, null); return; }
            if (!serverSealed && Time.time >= serverEnteredAt + EnterSeconds)
            {
                Notice(cabinet, false);   // 다 들어가는 순간에도 보고 있던 눈 있는 몬스터
                serverSealed = true;
            }
        }

        /// <summary>들어가는 모습을 본(눈 있는) 몬스터는 그 캐비닛을 열러 온다 (문 소리 규칙은 2026-12-07 삭제)</summary>
        void Notice(HideCabinet cabinet, bool doorSound)
        {
            foreach (var monster in FindObjectsByType<MonsterHealth>(FindObjectsInactive.Exclude))
            {
                if (monster == null || monster.IsDead) continue;
                var go = monster.gameObject;
                if (Mathf.Abs(go.transform.position.y - cabinet.transform.position.y) > 4f) continue;   // 다른 층
                bool notices = false;
                if (go.GetComponent<EyedMonsterAI>() != null)
                {
                    var vision = go.GetComponent<MonsterVision>();
                    notices = vision != null && vision.CanSee(health);
                }
                if (notices && CabinetHunter.Assign(go, cabinet, this))
                    Debug.Log("[Hide] " + go.name + "가 " + (doorSound ? "들어가는 것을 봄" : "다 들어가는 것을 봄") + " → 캐비닛 " + cabinet.id + "을 열러 감");
            }
        }

        // ------------------------------------------------------------------ 내 대원 (움직임·시점·안내)

        /// <summary>방장이 알려 줌: 몬스터가 캐비닛을 열어 끌려 나왔다 (소리 때문에 모든 화면에서 불린다)</summary>
        public void OnPulledOut(Vector3 monsterPosition)
        {
            pulledAt = Time.time;
            if (IsLocalOwner)
            {
                HideCabinetHud.Toast("몬스터가 캐비닛 문을 열었다!");
                Debug.Log("[Hide] 끌려 나옴 알림 받음 (몬스터 위치 " + monsterPosition.ToString("F1") + ")");
                GameSounds.Play2D(GameSound.PulledFromCabinet);
            }
            else GameSounds.PlayAt(GameSound.PulledFromCabinet, transform.position);   // 가까이 있는 동료도 듣는다
            VoidLast.Monster.MonsterSounds.Nearest(monsterPosition)?.PlayAttack();
        }

        void OnMyCabinetChanged(int before, int now)
        {
            pendingUntil = 0f;
            if (now >= 0) Begin(Anim.Entering, HideCabinet.Find(now), EnterSeconds);
            else
            {
                bool pulled = Time.time - pulledAt < 1.5f;
                Begin(Anim.Exiting, animCabinet != null ? animCabinet : HideCabinet.Find(before), pulled ? PulledSeconds : ExitSeconds);
            }
        }

        void Begin(Anim kind, HideCabinet cabinet, float length)
        {
            if (cabinet == null) { if (kind == Anim.Exiting) ReleaseLocal(); return; }
            anim = kind; animCabinet = cabinet; animStart = Time.time; animLength = length;
            animFrom = transform.position;
            if (kind == Anim.Exiting) exitPoint = ExitSpot(cabinet);
            stuckSince = -1f;
            yawFrom = transform.eulerAngles.y;
            pitchFrom = look != null ? look.Pitch : 0f;
            FpsInput.HideLock = true;
            look?.ClearLimit();
            if (kind == Anim.Exiting) HideBody(false);
            if (kind == Anim.Exiting && health != null && health.IsDead) { Teleport(cabinet.OutsidePoint); ReleaseLocal(); }
        }

        void OwnerTick()
        {
            switch (anim)
            {
                case Anim.None: TickIdle(); break;
                case Anim.Entering: TickMove(true); break;
                case Anim.Exiting: TickMove(false); break;
                case Anim.Hidden: TickHidden(); break;
            }
        }

        void TickIdle()
        {
            // 방장은 숨어 있다고 보는데 내 화면만 풀려 있으면 다시 안으로 (안 그러면 F가 듣지 않는다)
            if (InCabinet && health != null && !health.IsDead) { Begin(Anim.Entering, HideCabinet.Find(Cabinet), 0.3f); if (anim != Anim.None) return; }
            if (TickStuck()) return;
            var target = AimedCabinet();
            if (target == null) { HideCabinetHud.Prompt(""); return; }
            var occupant = target.Occupant;
            if (occupant != null && occupant != this) { HideCabinetHud.Prompt("다른 대원이 숨어 있음"); return; }
            HideCabinetHud.Prompt("[" + GameKeys.Label(GameAction.Interact) + "] 숨기");
            if (input != null && input.Interact && Time.time >= pendingUntil)
            {
                pendingUntil = Time.time + 1f;   // 방장 답을 기다리는 동안 다시 보내지 않음
                if (Networked) net.RequestHideEnter(target.id); else ServerEnter(target.id);
            }
        }

        void TickHidden()
        {
            if (!InCabinet) { Begin(Anim.Exiting, animCabinet, PulledSeconds); return; }   // 방장은 이미 나온 것으로 본다
            HideCabinetHud.Prompt("[" + GameKeys.Label(GameAction.Interact) + "] 나가기", true);
            // 몸이 밀려 나가지 않게 (중력·밀림)
            if (animCabinet != null && (transform.position - animCabinet.InsidePoint).sqrMagnitude > 0.3f * 0.3f) Teleport(animCabinet.InsidePoint);
            if (input != null && input.Interact && Time.time >= pendingUntil && !PauseMenu.IsOpen)
            {
                pendingUntil = Time.time + 1f;
                if (Networked) net.RequestHideExit(); else ServerExit(false, null);
            }
        }

        void TickMove(bool entering)
        {
            HideCabinetHud.Prompt("");
            var c = animCabinet;
            if (c == null) { ReleaseLocal(); return; }
            float t = Mathf.Clamp01((Time.time - animStart) / Mathf.Max(0.05f, animLength));
            // 문이 열리는 동안 조금 기다렸다가 문턱을 지나 들어간다(나온다)
            float u = Smooth(Mathf.InverseLerp(0.15f, 0.8f, t));
            Vector3 start = entering ? animFrom : c.InsidePoint, mid = c.DoorwayPoint, end = entering ? c.InsidePoint : exitPoint;
            if (!entering) start = animFrom;
            Teleport(u < 0.5f ? Vector3.Lerp(start, mid, u * 2f) : Vector3.Lerp(mid, end, (u - 0.5f) * 2f));
            if (entering && look != null)
            {
                float r = Smooth(Mathf.InverseLerp(0.05f, 0.85f, t));
                look.SetView(Mathf.LerpAngle(yawFrom, c.Yaw, r), Mathf.Lerp(pitchFrom, 0f, r));
            }
            if (entering && t >= 0.5f) HideBody(true);
            if (t < 1f) return;
            if (entering)
            {
                anim = Anim.Hidden;
                look?.SetLimit(c.Yaw, 35f, -22f, 14f);
            }
            else
            {
                if (!IsFree(exitPoint)) Teleport(ExitSpot(c));   // 나오는 사이 몬스터가 그 자리로 온 경우
                ReleaseLocal();
            }
        }

        /// <summary>숨은 상태가 아닌데 몸이 캐비닛 안에 있으면(몬스터에 밀려 들어감) 문을 열고 빈자리로 꺼낸다</summary>
        bool TickStuck()
        {
            if (health == null || health.IsDead) { stuckSince = -1f; return false; }
            HideCabinet inside = null;
            foreach (var c in HideCabinet.All)
                if (c != null && c.IsInside(transform.position)) { inside = c; break; }
            if (inside == null) { stuckSince = -1f; return false; }
            if (stuckSince < 0f) stuckSince = Time.time;
            if (Time.time - stuckSince < 0.25f) return false;
            Debug.Log("[Hide] 캐비닛 " + inside.id + " 안에 끼어 다시 꺼냄");
            inside.OpenFor(PulledSeconds);
            Begin(Anim.Exiting, inside, PulledSeconds);
            return true;
        }

        // 나올 자리 후보 (캐비닛 기준 옆, 앞). 문 바로 앞이 먼저, 막혀 있으면 몬스터 옆 → 더 먼 곳
        static readonly Vector2[] exitSpots =
        {
            new Vector2(0f, 0.9f), new Vector2(1.05f, 0.9f), new Vector2(-1.05f, 0.9f), new Vector2(1.3f, 1.3f), new Vector2(-1.3f, 1.3f),
            new Vector2(1.7f, 0.9f), new Vector2(-1.7f, 0.9f), new Vector2(2.2f, 1.2f), new Vector2(-2.2f, 1.2f), new Vector2(1.8f, 2f), new Vector2(-1.8f, 2f),
            new Vector2(0f, 2.6f), new Vector2(0f, 3.4f), new Vector2(2.8f, 1f), new Vector2(-2.8f, 1f), new Vector2(1.2f, 3.4f), new Vector2(-1.2f, 3.4f),
        };
        static readonly Collider[] overlapBuffer = new Collider[32];
        static readonly RaycastHit[] lineBuffer = new RaycastHit[32];

        Vector3 ExitSpot(HideCabinet c)
        {
            Vector3 chest = c.DoorwayPoint + Vector3.up;
            foreach (var s in exitSpots)
            {
                Vector3 p = c.transform.TransformPoint(new Vector3(s.x, 0.02f, s.y));
                if (IsFree(p) && HasFloor(p) && NoWallBetween(chest, p + Vector3.up, c)) return p;
            }
            return c.OutsidePoint;
        }

        /// <summary>내 몸이 그 자리에 섰을 때 몬스터·벽·소품·다른 대원과 겹치지 않는지</summary>
        bool IsFree(Vector3 feet)
        {
            float r = controller != null ? controller.radius : 0.35f, h = controller != null ? Mathf.Max(controller.height, r * 2f + 0.2f) : 1.8f;
            int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * (r + 0.12f), feet + Vector3.up * (h - r), r, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!overlapBuffer[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        static bool HasFloor(Vector3 feet) => Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, 0.8f, ~0, QueryTriggerInteraction.Ignore);

        /// <summary>문에서 그 자리까지 벽·소품이 없는지 (몬스터·대원·이 캐비닛은 빼고 봄)</summary>
        static bool NoWallBetween(Vector3 from, Vector3 to, HideCabinet c)
        {
            Vector3 d = to - from;
            int n = Physics.RaycastNonAlloc(from, d.normalized, lineBuffer, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hit = lineBuffer[i].collider;
                if (HideCabinet.From(hit) == c || hit.GetComponentInParent<MonsterHealth>() != null || hit.GetComponentInParent<FpsHealth>() != null) continue;
                return false;
            }
            return true;
        }

        HideCabinet AimedCabinet()
        {
            if (health == null || health.IsDead || FloorTransition.InCutscene || FpsInput.Blocked || PauseMenu.IsOpen) return null;
            if (Cursor.lockState != CursorLockMode.Locked) return null;
            if (view == null || !view.isActiveAndEnabled) view = net != null && net.ViewCamera != null ? net.ViewCamera : GetComponentInChildren<Camera>();
            if (view == null) return null;
            if (!Physics.Raycast(view.transform.position, view.transform.forward, out var hit, ReachDistance, ~0, QueryTriggerInteraction.Ignore)) return null;
            var cabinet = HideCabinet.From(hit.collider);
            if (cabinet == null) return null;
            // 문 쪽(앞)에서만
            Vector3 d = transform.position - cabinet.transform.position; d.y = 0f;
            return Vector3.Dot(cabinet.Forward, d) > 0.25f ? cabinet : null;
        }

        void Teleport(Vector3 position)
        {
            bool had = controller != null && controller.enabled;
            if (had) controller.enabled = false;
            transform.position = position;
            if (had) controller.enabled = true;
        }

        /// <summary>내 화면에서 내 몸·손·총을 숨긴다 (캐비닛 안이 좁아 시야를 가리지 않게)</summary>
        void HideBody(bool hide)
        {
            if (hide == bodyHidden) return;
            bodyHidden = hide;
            if (hide)
            {
                hiddenRenderers.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                    if (!r.forceRenderingOff) { r.forceRenderingOff = true; hiddenRenderers.Add(r); }
            }
            else
            {
                foreach (var r in hiddenRenderers) if (r != null) r.forceRenderingOff = false;
                hiddenRenderers.Clear();
            }
        }

        void ReleaseLocal()
        {
            anim = Anim.None;
            HideBody(false);
            look?.ClearLimit();
            FpsInput.HideLock = false;
            HideCabinetHud.Prompt("");
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }

    /// <summary>캐비닛 안내 글자 (내 화면에만). 처음 쓸 때 만든다</summary>
    public static class HideCabinetHud
    {
        static Canvas canvas;
        static HudPrompt aimPrompt, insidePrompt;
        static TMP_Text toast;
        static float toastUntil;

        static bool Ensure()
        {
            if (canvas != null) return true;
            var go = new GameObject("Hide Cabinet HUD");
            Object.DontDestroyOnLoad(go);
            canvas = HudStyle.Canvas(go.transform, "Canvas", 33);
            aimPrompt = new HudPrompt(canvas.transform, -60f, HudStyle.Font);
            insidePrompt = new HudPrompt(canvas.transform, -400f, HudStyle.Font);
            toast = HudStyle.Text(canvas.transform, "Toast", "", 24, HudStyle.Danger, TextAlignmentOptions.Center, HudStyle.Font);
            HudStyle.Place(toast.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 140f), new Vector2(1200, 40));
            go.AddComponent<Ticker>();
            return true;
        }

        public static void Prompt(string text, bool inside = false)
        {
            if (canvas == null && string.IsNullOrEmpty(text)) return;
            Ensure();
            (inside ? insidePrompt : aimPrompt).Set(text);
            (inside ? aimPrompt : insidePrompt).Set("");
        }

        public static void Toast(string text)
        {
            Ensure();
            toast.text = text;
            toastUntil = Time.unscaledTime + 3f;
        }

        sealed class Ticker : MonoBehaviour
        {
            void Update()
            {
                if (toast != null && toast.text.Length > 0 && Time.unscaledTime > toastUntil) toast.text = "";
                // 내 대원이 없어지면(로비 등) 안내를 지운다
                if (FpsHiding.Local == null) { aimPrompt?.Set(""); insidePrompt?.Set(""); }
            }
        }
    }
}
