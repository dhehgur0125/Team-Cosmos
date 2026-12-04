using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using VoidLast.Player;

namespace VoidLast.Monster
{
    /// <summary>Host-owned, in-memory run state. Scene changes and client rejoins do not replace it.</summary>
    public sealed class AdaptiveChaseDirector : MonoBehaviour
    {
        [Serializable]
        public sealed class FloorTelemetry
        {
            public float playerSeconds, hiddenSeconds, runningSeconds, crouchingSeconds, aloneSeconds, pairDistanceSum;
            public int pairSamples, hideEntries, shots, cabinetPulls, completedChases, stuns, downs;
            public float quietVoiceSeconds, normalVoiceSeconds, loudVoiceSeconds;
            public int[] stunDirections = new int[8];
            public int[] tacticChoices = new int[49];
            public readonly Dictionary<Vector2Int, int> zoneEntries = new Dictionary<Vector2Int, int>();
            public readonly Dictionary<int, int> cabinetEntries = new Dictionary<int, int>();
            public float MeanPairDistance => pairSamples == 0 ? 0 : pairDistanceSum / pairSamples;
        }
        [Serializable]
        public sealed class Snapshot
        {
            public int version = 2, floor, maxPursuers, active, shots, hideEntries, downs;
            public bool enabled, adaptive = true;
            public float aggression, voiceSeconds, hiddenSeconds;
            public float[] scores;
            public int[] choices;
            public string recent, hint;
        }
        /// <summary>
        /// 상황 판단용 최근 기록. 값이 반감기(GameBalance.learningContextHalfLife)마다 절반으로 줄어,
        /// 팀이 방식을 바꾸면 판단도 따라 바뀌고, 오래전 사격 때문에 '무장'으로 묶이지 않는다.
        /// </summary>
        public sealed class RecentWindow
        {
            public float playerSeconds, hiddenSeconds, voiceSeconds, aloneSeconds, pairDistanceSum, pairSamples, shots;
            public void Decay(float dt, float halfLife)
            {
                if (halfLife <= 0 || dt <= 0) return;
                float k = Mathf.Pow(0.5f, dt / halfLife);
                playerSeconds *= k; hiddenSeconds *= k; voiceSeconds *= k; aloneSeconds *= k; pairDistanceSum *= k; pairSamples *= k; shots *= k;
            }
        }
        sealed class PlayerSample { public bool initialized; public Vector2Int zone; }
        RecentWindow window = new RecentWindow();
        static AdaptiveChaseDirector instance;
        static Snapshot remote;
        readonly Dictionary<int, FloorTelemetry> floors = new Dictionary<int, FloorTelemetry>();
        readonly Dictionary<int, PlayerSample> players = new Dictionary<int, PlayerSample>();
        readonly HashSet<int> prepared = new HashSet<int>(), rewardedFloors = new HashSet<int>();
        readonly Queue<string> recent = new Queue<string>();
        readonly LearningPolicy policy = new LearningPolicy();
        FloorTelemetry telemetry = new FloorTelemetry();
        float lastSample, nextSample;
        int currentFloor, adaptation, visitDowns, pendingFloor;
        bool pendingClear, prepareHiding, prepareVoice, prepareRoutes;
        Vector2Int preferredZone;
        public static bool Authority => NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsServer;
        public static int Floor => FloorOf(SceneManager.GetActiveScene().name);
        public static bool Recording => Application.isPlaying && Authority && Floor >= 1 && Floor <= 4;
        public static bool Enabled => Recording && GameBalance.Current.learningEnabled && GameSettings.LearningAI;
        /// <summary>3층 탈출 추격 중: 동시 추격 수 제한과 추격 쉬는 시간을 없앤다 (F3MissionDirector가 켜고, 층을 나가면 꺼진다)</summary>
        public static bool EscapeRush;
        public static int MaxPursuers => EscapeRush ? 99 : LearningPolicy.PursuitLimit(GameBalance.Players, Aggression);
        public static float Aggression
        {
            get
            {
                float start = Floor == 4 ? GameBalance.Current.learningFloor4Aggression : Floor == 3 ? GameBalance.Current.learningFloor3Aggression
                    : Floor == 1 ? GameBalance.Current.learningFloor1Aggression : GameBalance.Current.learningAggression;
                return Mathf.Clamp(start + (instance != null ? instance.adaptation : 0), 0, 100);
            }
        }
        public static FloorTelemetry Telemetry => instance != null ? instance.telemetry : null;
        public static LearningPolicy Policy => instance != null ? instance.policy : null;
        public static float PatrolWait(float original) => Enabled ? Curve(GameBalance.Current.learningPatrolWait) : original;
        public static float SearchSeconds(float original) => Enabled ? Curve(GameBalance.Current.learningSearchSeconds) : original;
        public static float ChaseInterval => Curve(GameBalance.Current.learningChaseInterval);
        static float Curve(Vector3 v) => LearningPolicy.Curve(Aggression, v.x, v.y, v.z);
        public static int FloorOf(string name)
        {
            const string prefix = "Stage2_Ship_";
            return name != null && name.StartsWith(prefix) && name.EndsWith("f") && int.TryParse(name.Substring(prefix.Length, name.Length - prefix.Length - 1), out int floor) && floor >= 1 && floor <= 5 ? floor : 0;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null; remote = null;
            SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { Ensure(); if (instance != null) instance.EnterFloor(Floor); }
        static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            int floor = FloorOf(scene.name);
            if (floor > 0) { Ensure(); instance.EnterFloor(floor); }
        }
        static AdaptiveChaseDirector Ensure()
        {
            if (!Application.isPlaying || Floor == 0) return instance;
            if (instance == null) instance = new GameObject("Adaptive Chase Run").AddComponent<AdaptiveChaseDirector>();
            return instance;
        }
        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this; DontDestroyOnLoad(gameObject); lastSample = Time.time;
            gameObject.AddComponent<LearningDebugHud>();
        }
        void OnEnable() { VoiceNoise.Emitted += OnVoice; CabinetHunter.PulledOut += OnPulledOut; MonsterChase.Ended += OnChaseEnded; }
        void OnDisable()
        {
            VoiceNoise.Emitted -= OnVoice; CabinetHunter.PulledOut -= OnPulledOut; MonsterChase.Ended -= OnChaseEnded;
            if (instance == this) instance = null;
        }
        public static void NewGame()
        {
            remote = null;
            if (instance == null) return;
            instance.policy.Clear(); instance.floors.Clear(); instance.players.Clear(); instance.prepared.Clear(); instance.rewardedFloors.Clear(); instance.recent.Clear();
            instance.telemetry = new FloorTelemetry(); instance.currentFloor = instance.adaptation = instance.pendingFloor = 0;
            instance.prepareHiding = instance.prepareVoice = instance.prepareRoutes = false;
        }
        void EnterFloor(int floor)
        {
            if (floor == currentFloor && currentFloor > 0) return;
            if (Authority && pendingFloor > 0 && pendingFloor != floor)
            {
                if (Enabled && GameSettings.AdaptiveDifficulty && pendingFloor >= 1 && pendingFloor <= 4)
                {
                    int downs = Mathf.Max(0, telemetry.downs - visitDowns);
                    bool firstClear = pendingClear && !rewardedFloors.Contains(pendingFloor);
                    adaptation = Mathf.Clamp(adaptation + LearningPolicy.PerformanceDelta(firstClear, downs, GameBalance.Players), -65, 65);
                    if (pendingClear) rewardedFloors.Add(pendingFloor);
                }
            }
            pendingFloor = 0; currentFloor = floor;
            if (!floors.TryGetValue(floor, out telemetry)) { telemetry = new FloorTelemetry(); floors.Add(floor, telemetry); }
            visitDowns = telemetry.downs; players.Clear(); prepared.Clear(); lastSample = Time.time; nextSample = Time.time; window = new RecentWindow();
        }
        public static void PrepareDeparture(bool cleared)
        {
            if (!Authority) return;
            var d = Ensure(); if (d == null) return;
            d.pendingFloor = Floor; d.pendingClear = cleared;
            var t = d.telemetry;
            d.prepareHiding = t.hideEntries >= 2 || t.hiddenSeconds > t.playerSeconds * 0.2f && t.hiddenSeconds > 5;
            d.prepareVoice = t.quietVoiceSeconds + t.normalVoiceSeconds + t.loudVoiceSeconds > 5;
            int maximum = 0;
            foreach (var entry in t.zoneEntries) if (entry.Value > maximum) { maximum = entry.Value; d.preferredZone = entry.Key; }
            d.prepareRoutes = maximum >= 3;
        }
        /// <summary>
        /// 이번 판에서 지금까지(지난 층들 포함) 팀이 '달려서 돌파'하는 쪽인지, '숨고 조심하는' 쪽인지.
        /// 달린 시간 > 숨은 시간 + 앉은 시간이면 달리는 팀 (둘을 합쳐 5초 미만이면 조심하는 팀). 1층 탈출 질주의 매복 자리를 고를 때 쓴다 (F1MissionDirector).
        /// 학습을 끈 판(고정 AI)이면 false와 함께 이유를 돌려준다.
        /// </summary>
        public static bool TeamRuns(out string reason)
        {
            var d = Enabled ? Ensure() : null;
            if (d == null) { reason = "고정 AI"; return false; }
            float run = 0, careful = 0, total = 0;
            foreach (var t in d.floors.Values) { run += t.runningSeconds; careful += t.hiddenSeconds + t.crouchingSeconds; total += t.playerSeconds; }
            bool runs = run + careful >= 5f && run > careful;   // 기록이 거의 없으면 조심하는 팀으로 본다
            reason = "달리기 " + Mathf.RoundToInt(run) + "초 · 숨기/앉기 " + Mathf.RoundToInt(careful) + "초 (기록 " + Mathf.RoundToInt(total) + "초)";
            return runs;
        }
        public static void CancelDeparture() { if (instance != null) instance.pendingFloor = 0; }
        void Update()
        {
            if (!Recording) { lastSample = Time.time; return; }
            if (currentFloor != Floor) EnterFloor(Floor);
            if (Time.time < nextSample) return;
            float dt = Mathf.Min(Time.time - lastSample, 2f); lastSample = Time.time;
            nextSample = Time.time + Mathf.Max(0.25f, GameBalance.Current.learningSampleSeconds);
            window.Decay(dt, GameBalance.Current.learningContextHalfLife);
            var all = FindObjectsByType<FpsHealth>(FindObjectsInactive.Exclude);
            var present = new HashSet<int>();
            foreach (var p in all)
            {
                if (p == null || p.IsDead || !p.isActiveAndEnabled) continue;
                int id = p.GetInstanceID(); present.Add(id);
                if (!players.TryGetValue(id, out var sample)) { sample = new PlayerSample(); players.Add(id, sample); }
                telemetry.playerSeconds += dt; window.playerSeconds += dt;
                if (FpsHiding.IsInCabinet(p)) { telemetry.hiddenSeconds += dt; window.hiddenSeconds += dt; }
                var motor = p.GetComponent<FpsMotor>();
                if (motor != null) { if (motor.IsRunning) telemetry.runningSeconds += dt; if (motor.IsCrouching) telemetry.crouchingSeconds += dt; }
                float nearest = float.PositiveInfinity; int others = 0;
                foreach (var other in all)
                {
                    if (other == p || other == null || other.IsDead || !other.isActiveAndEnabled) continue;
                    float distance = Vector3.Distance(p.transform.position, other.transform.position); nearest = Mathf.Min(nearest, distance); others++;
                    if (other.GetInstanceID() > id) { telemetry.pairDistanceSum += distance; telemetry.pairSamples++; window.pairDistanceSum += distance; window.pairSamples++; }
                }
                if (others > 0 && nearest > GameBalance.Current.learningAloneDistance) { telemetry.aloneSeconds += dt; window.aloneSeconds += dt; }
                var pos = p.transform.position; var zone = new Vector2Int(Mathf.FloorToInt(pos.x / 8), Mathf.FloorToInt(pos.z / 8));
                if (!sample.initialized || sample.zone != zone)
                { telemetry.zoneEntries.TryGetValue(zone, out int count); telemetry.zoneEntries[zone] = count + 1; sample.zone = zone; sample.initialized = true; }
            }
            var stale = new List<int>(); foreach (int id in players.Keys) if (!present.Contains(id)) stale.Add(id);
            foreach (int id in stale) players.Remove(id);
        }
        public static void RecordShot() { if (Recording && Ensure() != null) { instance.telemetry.shots++; instance.window.shots++; } }
        public static void RecordDown() { if (Recording && Ensure() != null) instance.telemetry.downs++; }
        public static void RecordHide(int cabinet)
        {
            if (!Recording || Ensure() == null) return;
            var t = instance.telemetry; t.hideEntries++; t.cabinetEntries.TryGetValue(cabinet, out int n); t.cabinetEntries[cabinet] = n + 1;
        }
        public static void RecordStun(Vector3 direction, bool known)
        {
            if (!Recording || Ensure() == null || !known) return;
            int sector = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360) / 45f) % 8;
            instance.telemetry.stunDirections[sector]++;
        }
        void OnVoice(Vector3 origin, float radius, VoiceNoise.Level level)
        {
            if (!Recording || StairSafeZone.Contains(origin)) return;
            float dt = Mathf.Max(0.1f, GameBalance.Current.voiceReportInterval);
            window.voiceSeconds += dt;
            if (level == VoiceNoise.Level.Quiet) telemetry.quietVoiceSeconds += dt;
            if (level == VoiceNoise.Level.Normal) telemetry.normalVoiceSeconds += dt;
            if (level == VoiceNoise.Level.Loud) telemetry.loudVoiceSeconds += dt;
        }
        void OnPulledOut(GameObject monster, HideCabinet cabinet, FpsHealth player) { if (Recording && player != null) telemetry.cabinetPulls++; }
        void OnChaseEnded(MonsterChase.Record r)
        {
            if (!Recording || r.reason == MonsterChase.EndReason.Removed) return;
            telemetry.completedChases++; telemetry.stuns += r.stuns;
            if (!Enabled || !r.learnedTactic) return;
            policy.Learn(r.learningContext, r.learningTactic, GameBalance.Current.learningRewardScale * LearningPolicy.Reward(r.damage, r.stuns, r.forcedHide,
                r.reason == MonsterChase.EndReason.Lost && r.duration < GameBalance.Current.learningQuickLossSeconds), GameBalance.Current.learningRate);
        }
        /// <summary>그 층에서 지금까지 쌓인 기록으로 팀의 상황을 고른다 (뒤 조건일수록 우선). 시뮬레이션 시험도 이 함수를 그대로 쓴다.</summary>
        public static ChaseContext DetectContext(FloorTelemetry t, RecentWindow w = null)
        {
            var context = ChaseContext.Normal;
            if (w == null)
            {
                // 층 전체 누적 (learningContextHalfLife = 0)
                if (t.pairSamples > 0 && t.MeanPairDistance < 8) context = ChaseContext.Grouped;
                if (t.playerSeconds > 0 && t.aloneSeconds / t.playerSeconds > 0.25f) context = ChaseContext.Separated;
                foreach (var z in t.zoneEntries) if (z.Value >= 4) { context = ChaseContext.RepeatedRoute; break; }
                if (t.quietVoiceSeconds + t.normalVoiceSeconds + t.loudVoiceSeconds > Mathf.Max(5f, t.playerSeconds * 0.15f)) context = ChaseContext.Noisy;
                if (t.hiddenSeconds > Mathf.Max(5f, t.playerSeconds * 0.2f)) context = ChaseContext.FrequentHiding;
                if (t.shots >= 3) context = ChaseContext.Armed;
                return context;
            }
            // 최근 기록 (반복 경로만 층 전체로 본다: 같은 길을 여러 번 지나는 것 자체가 긴 기록이므로)
            if (w.pairSamples > 0.5f && w.pairDistanceSum / w.pairSamples < 8) context = ChaseContext.Grouped;
            if (w.playerSeconds > 0 && w.aloneSeconds / w.playerSeconds > 0.25f) context = ChaseContext.Separated;
            foreach (var z in t.zoneEntries) if (z.Value >= 4) { context = ChaseContext.RepeatedRoute; break; }
            if (w.voiceSeconds > Mathf.Max(5f, w.playerSeconds * 0.15f)) context = ChaseContext.Noisy;
            if (w.hiddenSeconds > Mathf.Max(5f, w.playerSeconds * 0.2f)) context = ChaseContext.FrequentHiding;
            if (w.shots >= 3) context = ChaseContext.Armed;
            return context;
        }

        /// <summary>몬스터 종류의 감각으로 쓸 수 있는 전술 (눈 없는 몬스터만 귀 기울이기, 눈 있는 몬스터만 낙오자 노리기, 개구리는 수색 못 함)</summary>
        public static int TacticMask(GameBalance.MonsterKind kind)
        {
            bool blind = kind == GameBalance.MonsterKind.Tentacle || kind == GameBalance.MonsterKind.BlindLarge;
            int mask = 127;
            if (blind) mask &= ~(1 << (int)ChaseTactic.Isolate); else mask &= ~(1 << (int)ChaseTactic.Listen);
            if (kind == GameBalance.MonsterKind.Frog) mask &= ~(1 << (int)ChaseTactic.SearchHiding);
            return mask;
        }

        public static ChaseTactic Select(MonsterChase chase, out ChaseContext context)
        {
            context = ChaseContext.Normal; var d = Ensure(); if (d == null) return ChaseTactic.Direct;
            context = DetectContext(d.telemetry, GameBalance.Current.learningContextHalfLife > 0 ? d.window : null);
            d.policy.PriorBonus = GameBalance.Current.learningPriorBonus; d.policy.Greedy = GameBalance.Current.learningGreedy; d.policy.Temperature = GameBalance.Current.learningTemperature;
            var chosen = d.policy.Choose(context, GameBalance.Current.learningExploration, UnityEngine.Random.value, UnityEngine.Random.value,
                LearningPolicy.Curve(Aggression, 0.5f, 1f, 1.5f), Enabled ? TacticMask(chase.Kind) : 1);
            d.telemetry.tacticChoices[(int)context * 7 + (int)chosen]++;
            d.recent.Enqueue(GameBalance.KindName(chase.Kind) + " · " + LearningPolicy.Label(chosen)); while (d.recent.Count > 4) d.recent.Dequeue();
            return chosen;
        }
        public static bool PreparedPatrol(MonsterChase chase, NavMeshAgent agent, out Vector3 point)
        {
            point = Vector3.zero; var d = instance;
            if (!Enabled || d == null || chase == null || d.prepared.Contains(chase.GetInstanceID())) return false;
            d.prepared.Add(chase.GetInstanceID());
            var candidates = new List<Vector3>();
            if (d.prepareHiding)
                foreach (var c in FindObjectsByType<HideCabinet>(FindObjectsInactive.Exclude)) candidates.Add(c.MonsterPoint(agent.radius));
            bool blind = chase.Kind == GameBalance.MonsterKind.Tentacle || chase.Kind == GameBalance.MonsterKind.BlindLarge;
            if (d.prepareRoutes || d.prepareVoice && blind)
            {
                foreach (var m in FindObjectsByType<MissionInteractable>(FindObjectsInactive.Exclude)) candidates.Add(m.transform.position + Vector3.forward * 2);
                candidates.Add(new Vector3(d.preferredZone.x * 8 + 4, chase.transform.position.y, d.preferredZone.y * 8 + 4));
            }
            float best = float.PositiveInfinity; bool found = false;
            foreach (var candidate in candidates)
            {
                if (!MonsterChase.SafeGoal(agent, candidate, out var sampled)) continue;
                float distance = (sampled - chase.transform.position).sqrMagnitude;
                if (distance < best) { best = distance; point = sampled; found = true; }
            }
            return found;
        }
        public static string Hint
        {
            get
            {
                if (!Authority && remote != null) return remote.hint;
                if (!GameSettings.LearningAI || !GameBalance.Current.learningEnabled) return "고정 AI · 몬스터의 전술은 이번 판에서 학습하지 않습니다.";
                if (instance == null) return "놈들은 대원들의 행동을 기억합니다.";
                if (!GameSettings.AdaptiveDifficulty && !instance.prepareHiding && !instance.prepareVoice && !instance.prepareRoutes)
                    return "학습만 · 놈들은 행동을 기억하지만, 난이도는 판 결과로 바뀌지 않습니다.";
                if (instance.prepareHiding) return "놈들이 캐비닛을 의심하기 시작했다.";
                if (instance.prepareVoice) return "말소리가 잦았다. 눈 없는 놈들이 소리를 기다린다.";
                if (instance.prepareRoutes) return "자주 다니던 길을 들켰다. 다른 길을 찾아보자.";
                return "같은 행동을 반복하면 놈들도 대응을 바꿉니다.";
            }
        }
        public static Snapshot CurrentSnapshot()
        {
            if (!Authority) return remote;
            var d = Ensure(); if (d == null) return null; var t = d.telemetry;
            return new Snapshot { floor = Floor, enabled = Enabled, adaptive = GameSettings.AdaptiveDifficulty, aggression = Aggression, active = MonsterChase.ActiveCount, maxPursuers = MaxPursuers,
                scores = d.policy.ExportScores(), choices = (int[])t.tacticChoices.Clone(), recent = string.Join("\n", d.recent), hint = Hint,
                shots = t.shots, hideEntries = t.hideEntries, downs = t.downs, hiddenSeconds = t.hiddenSeconds,
                voiceSeconds = t.quietVoiceSeconds + t.normalVoiceSeconds + t.loudVoiceSeconds };
        }
        public static string SnapshotJson() { var s = CurrentSnapshot(); return s == null ? "" : JsonUtility.ToJson(s); }
        public static void ReceiveSnapshot(string json)
        {
            if (Authority || string.IsNullOrEmpty(json)) return;
            try { var s = JsonUtility.FromJson<Snapshot>(json); if (s != null && s.version == 2 && s.scores?.Length == 49 && s.choices?.Length == 49) remote = s; }
            catch (Exception e) { Debug.LogWarning("[Learning] Snapshot ignored: " + e.Message); }
        }
        public static string LogHeader()
        {
            string result = ",학습AI,공격성,추격수,추격상한";
            for (int c = 0; c < 7; c++) for (int t = 0; t < 7; t++) result += ",AI점수:" + (ChaseContext)c + ":" + LearningPolicy.Label((ChaseTactic)t) + ",AI횟수:" + (ChaseContext)c + ":" + LearningPolicy.Label((ChaseTactic)t);
            return result;
        }
        public static string LogValues()
        {
            var s = CurrentSnapshot();
            string value = "," + (s != null && s.enabled ? (s.adaptive ? "학습" : "학습만") : "고정") + "," + (s?.aggression ?? 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "," + (s?.active ?? 0) + "," + (s?.maxPursuers ?? 0);
            for (int i = 0; i < 49; i++) value += "," + (s == null ? "0" : s.scores[i].ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)) + "," + (s == null ? 0 : s.choices[i]);
            return value;
        }
    }
}
