using System;
using UnityEngine;
using VoidLast.Monster;

/// <summary>
/// 밸런스 수치를 한곳에 모은 설정 파일 (Resources/GameBalance.asset).
/// 기획서 "VOID LAST 밸런스 패치 제안"(claude.ai/artifact/P63MB7ZfYKxn6pog1m9FBB)의 값. Inspector에서 바꾸면 다음 실행부터 적용된다.
///  - 몬스터: HP·추격 속도·공격 피해 (프리팹 값 대신 이 값을 쓴다), 맞으면 느려짐·움찔, 안 맞으면 체력 회복, 쓰러지면 다시 일어나는지
///  - 대원: 달리기 지구력
///  - 버티기 임무: 소음 반경·간격
///  - 인원별 보정: 게임을 시작할 때의 인원(StartPlayers)으로 정하고, 도중에 누가 나가도 바꾸지 않는다
/// 파일이 없으면 아래 기본값을 쓴다.
/// </summary>
[CreateAssetMenu(fileName = "GameBalance", menuName = "VOID LAST/Game Balance")]
public sealed class GameBalance : ScriptableObject
{
    [Header("5단계: 학습형 추격 AI")]
    [Tooltip("1~4층. 끄면 고정 AI로 비교합니다. 5층은 학습하지 않습니다.")]
    public bool learningEnabled = true;
    public bool learningShowDemoHud = true;
    [Range(0,100)] public float learningFloor4Aggression = 35;
    [Range(0,100)] public float learningFloor3Aggression = 45;
    [Range(0,100)] public float learningFloor1Aggression = 65;
    public Vector3 learningChaseInterval = new Vector3(40,20,8);
    [Min(1)] public float learningAmbushSeconds = 8;
    [Min(0)] public float learningListenSeconds = 1.5f;
    [Range(0, 100)] public float learningAggression = 55;
    [Range(0, 1)] public float learningExploration = 0.15f;
    [Range(0, 1)] public float learningRate = 0.2f;
    [Min(0.25f)] public float learningSampleSeconds = 1f;
    [Min(1)] public float learningAloneDistance = 12f;
    [Min(0)] public float learningQuickLossSeconds = 5f;
    [Tooltip("공격성 0 / 50 / 100에서 순찰 대기 초")]
    public Vector3 learningPatrolWait = new Vector3(12f, 6f, 2f);
    [Tooltip("공격성 0 / 50 / 100에서 놓친 뒤 수색 초")]
    public Vector3 learningSearchSeconds = new Vector3(8f, 15f, 25f);
    [Min(0.5f)] public float learningFlankDistance = 3f;
    [Min(0.5f)] public float learningSteerSeconds = 4f;
    [Header("학습 효과 조정 (Tools/VOID LAST/Learning/Run Step 8 Simulation 으로 비교해 정함)")]
    [Tooltip("상황에 맞는 전술에 미리 얹는 기본 가중치. 낮을수록 학습한 점수가 순위를 쉽게 바꾼다")]
    [Min(0)] public float learningPriorBonus = 0.8f;
    [Tooltip("추격 결과 점수 배율. 클수록 한 번의 결과가 점수에 크게 반영된다")]
    [Min(0.1f)] public float learningRewardScale = 3f;
    [Tooltip("켜면 (1 - 탐색) 확률로 가장 무거운 전술을 고르고, 탐색 확률로 다른 전술을 시도한다. 끄면 무게 비율로 추첨")]
    public bool learningGreedy = false;
    [Tooltip("0보다 크면 softmax 추첨: 무게 차이를 이 온도로 키운다 (작을수록 1등에 몰림). 1등 위주(learningGreedy)를 켜면 쓰지 않는다")]
    [Min(0)] public float learningTemperature = 0.4f;
    [Tooltip("상황 판단(숨기·말소리·뭉침·사격)에 쓰는 최근 기록의 반감기(초). 0이면 층 전체 누적")]
    [Min(0)] public float learningContextHalfLife = 60f;

    public enum MonsterKind { Small, Frog, Tentacle, EyedLarge, BlindLarge, Unknown }

    [Serializable]
    public struct MonsterStats
    {
        [Min(1)] public float health;
        [Tooltip("쫓아올 때 속도 (m/초). 눈 없는 대형은 소리 난 곳으로 갈 때 속도")]
        [Min(0.1f)] public float chaseSpeed;
        [Tooltip("공격 한 번의 피해 (개구리는 할퀴기)")]
        [Min(0)] public float damage;
        [Tooltip("총에 맞을 때마다: 이 비율(0~1)의 속도로 느려진다")]
        [Range(0, 1)] public float hitSlowTo;
        [Tooltip("총에 맞을 때마다: 느려지는 시간 (초)")]
        [Min(0)] public float hitSlowSeconds;
        [Tooltip("움찔: 짧은 시간(flinchWindow) 안에 이만큼 맞으면 멈칫한다. 0이면 움찔하지 않음")]
        [Min(0)] public int flinchHits;
        [Tooltip("움찔: 멈추는 시간 (초)")]
        [Min(0)] public float flinchSeconds;
        [Tooltip("개편(죽지 않는 몬스터): 총에 맞으면 이 시간(초) 동안 멈춘다")]
        [Min(0)] public float stunSeconds;
    }

    [Header("몬스터 (3인 기준. 인원별 HP 배율은 아래)")]
    // 기획서 "VOID LAST 개편 기획서: 학습형 추격 AI"(2026-12-02) 값. 체력(health)·움찔은 죽지 않는 몬스터(monstersImmortal)에서는 쓰지 않는다
    public MonsterStats small = new MonsterStats { health = 300, chaseSpeed = 4.8f, damage = 15, hitSlowTo = 0.4f, hitSlowSeconds = 0.4f, flinchHits = 3, flinchSeconds = 1f, stunSeconds = 5f };
    public MonsterStats frog = new MonsterStats { health = 450, chaseSpeed = 3.5f, damage = 20, hitSlowTo = 0.4f, hitSlowSeconds = 0.4f, flinchHits = 4, flinchSeconds = 1f, stunSeconds = 5f };
    [Tooltip("개구리 점프 착지 피해")]
    [Min(0)] public float frogLandDamage = 45;
    public MonsterStats tentacle = new MonsterStats { health = 900, chaseSpeed = 5.2f, damage = 35, hitSlowTo = 0.5f, hitSlowSeconds = 0.3f, flinchHits = 5, flinchSeconds = 0.8f, stunSeconds = 5f };
    public MonsterStats eyedLarge = new MonsterStats { health = 1200, chaseSpeed = 4.0f, damage = 60, hitSlowTo = 0.6f, hitSlowSeconds = 0.25f, flinchHits = 6, flinchSeconds = 0.8f, stunSeconds = 5f };
    public MonsterStats blindLarge = new MonsterStats { health = 1800, chaseSpeed = 1.6f, damage = 100, hitSlowTo = 0.7f, hitSlowSeconds = 0.2f, flinchHits = 8, flinchSeconds = 0.6f, stunSeconds = 5f };

    [Header("몬스터 개편 (쓰러뜨릴 수 없음)")]
    [Tooltip("켜면 몬스터는 체력이 줄지 않고 쓰러지지 않는다. 총에 맞으면 종류별 stunSeconds 동안 멈춘다")]
    public bool monstersImmortal = true;
    [Tooltip("스턴이 끝난 뒤 이 시간(초) 동안은 맞아도 다시 멈추지 않고 잠깐 느려지기만 한다 (총으로 계속 묶어 두기 방지)")]
    [Min(0)] public float stunResistSeconds = 8;   // 스턴 5초로 늘리면서(12-07) 총으로 계속 묶어 두지 못하게 5 → 8
    [Tooltip("스턴 저항 중에 맞으면: 이 비율(0~1)의 속도로")]
    [Range(0, 1)] public float resistSlowTo = 0.35f;   // 12-07: 0.6 → 0.35 (느려지는 게 잘 안 보여서)
    [Tooltip("스턴 저항 중에 맞으면: 느려지는 시간 (초)")]
    [Min(0)] public float resistSlowSeconds = 2f;   // 12-07: 0.5 → 2초
    [Tooltip("대원을 때리거나 캐비닛에서 끌어낸 뒤 공격 모션으로 멈춰 있는 시간 (초). 이 사이에서 무작위")]
    [Min(0)] public float attackPauseMin = 2;
    [Min(0)] public float attackPauseMax = 3;
    [Tooltip("추격 한 번은 대상을 이 시간(초) 동안 놓쳐야 끝난다")]
    [Min(1)] public float chaseLoseSeconds = 10;
    [Tooltip("눈 있는 대형: 대상을 놓친 뒤 마지막으로 본 곳 주변을 수색하는 시간 (초)")]
    [Min(1)] public float eyedSearchSeconds = 15;
    [Tooltip("켜면 쪼꼬미(작은 몬스터)를 층에 들어올 때 모두 뺀다")]
    public bool removeSmallMonsters = true;

    /// <summary>공격이 맞은 뒤 멈춰 있을 시간 (초)</summary>
    public static float RandomAttackPause()
    {
        var b = Current;
        return UnityEngine.Random.Range(Mathf.Min(b.attackPauseMin, b.attackPauseMax), Mathf.Max(b.attackPauseMin, b.attackPauseMax));
    }

    /// <summary>죽지 않는 몬스터 규칙을 쓰는가</summary>
    public static bool Immortal => Current.monstersImmortal;

    [Header("맞으면 움찔")]
    [Tooltip("이 시간(초) 안에 flinchHits만큼 맞으면 움찔")]
    [Min(0.1f)] public float flinchWindow = 3;
    [Tooltip("움찔한 뒤 이 시간(초) 동안은 다시 움찔하지 않는다 (계속 쏴서 묶어 두기 방지)")]
    [Min(0)] public float flinchCooldown = 3;

    [Header("안 맞으면 체력 회복")]
    public bool monsterRegen = true;
    [Tooltip("마지막으로 맞은 뒤 이 시간(초)이 지나면 회복 시작")]
    [Min(0)] public float regenDelay = 30;
    [Tooltip("0에서 가득 찰 때까지 걸리는 시간 (초)")]
    [Min(0.1f)] public float regenSeconds = 20;

    [Header("쓰러짐")]
    [Tooltip("끄면(기본) 한 번 쓰러진 몬스터는 다시 일어나지 않는다 (그 층에 다시 오면 처음부터 있음). 켜면 아래 시간 뒤 일어난다")]
    public bool monstersRevive = false;
    [Tooltip("monstersRevive일 때만: 쓰러진 뒤 다시 일어나기까지 (초). 이 사이에서 무작위")]
    [Min(1)] public float groggyMinSeconds = 120;
    [Min(1)] public float groggyMaxSeconds = 180;
    [Tooltip("일어나기 몇 초 전부터 꿈틀거리고 소리를 내는지")]
    [Min(0)] public float wakeWarningSeconds = 10;

    [Header("대원 지구력")]
    [Tooltip("가득 찬 상태에서 계속 달릴 수 있는 시간 (초)")]
    [Min(0.5f)] public float runSeconds = 7;
    [Tooltip("다 쓰면 이만큼(0~1) 찰 때까지 달릴 수 없다")]
    [Range(0, 1)] public float exhaustedResume = 0.4f;
    [Tooltip("걸을 때 초당 차는 양 (0~1)")]
    [Min(0)] public float walkRecoverPerSecond = 0.15f;
    [Tooltip("서 있거나 앉아 있을 때 초당 차는 양 (0~1)")]
    [Min(0)] public float restRecoverPerSecond = 0.25f;
    [Tooltip("점프 한 번에 쓰는 양 (0~1)")]
    [Range(0, 1)] public float jumpCost = 0.1f;

    [Header("음성 어그로 (개편 4단계: 말소리 → 몬스터)")]
    [Tooltip("작게 말할 때 몬스터에게 들리는 거리 (m)")]
    [Min(0)] public float voiceQuietRadius = 4;
    [Tooltip("보통으로 말할 때 들리는 거리 (m)")]
    [Min(0)] public float voiceNormalRadius = 8;
    [Tooltip("크게 말할 때 들리는 거리 (m)")]
    [Min(0)] public float voiceLoudRadius = 14;
    [Tooltip("마이크 크기(0~1, 감도 적용 뒤)가 이 값 이상이면 '보통'")]
    [Range(0, 1)] public float voiceNormalLevel = 0.4f;
    [Tooltip("마이크 크기(0~1, 감도 적용 뒤)가 이 값 이상이면 '크게'")]
    [Range(0, 1)] public float voiceLoudLevel = 0.7f;
    [Tooltip("캐비닛 안에서 말하면 들리는 거리에 곱함")]
    [Range(0, 1)] public float voiceHiddenScale = 0.5f;
    [Tooltip("마이크 크기를 재서 방장에게 보내는 간격 (초)")]
    [Min(0.1f)] public float voiceReportInterval = 0.5f;

    [Header("버티기 임무 소음 (2~4층. 1층 점화 소음은 그대로)")]
    // 2026-12-24부터 안 씀: 4층 발전기도 방을 비워도 돌아간다 (HoldoutGrace도 같이 안 씀)
    [Min(0)] public float holdoutEmptyGraceSeconds = 10;
    [Min(5)] public float holdoutNoiseRadius = 30;
    [Min(3)] public float holdoutNoiseInterval = 35;
    [Tooltip("남은 시간이 이 초 이하면 아래 간격으로 더 자주 울린다")]
    [Min(0)] public float holdoutFinalSeconds = 30;
    [Min(3)] public float holdoutFinalInterval = 10;

    [Header("직업 장비 (개편: 전투 스턴 총·스캔 스캐너·힐러 구급상자, 배터리로 충전)")]
    [Min(0)] public int stunStart = 6;
    [Tooltip("스턴 총 최대 탄. 0이면 최대 없이 배터리를 넣는 만큼 계속 쌓인다 (개편 12-07)")]
    [Min(0)] public int stunMax = 0;
    [Min(1)] public int stunPerBattery = 6;
    [Tooltip("한 발 쏜 뒤 다시 쏠 수 있을 때까지 충전하는 시간(초). 충전음(GameSound.StunCharge) 길이 2초와 맞춰져 있다")]
    [Min(0.05f)] public float stunShotInterval = 2f;
    [Min(1)] public float stunRange = 25;
    [Min(0)] public int scanStart = 2;
    [Min(1)] public int scanMax = 4;
    [Min(1)] public int scanPerBattery = 2;
    [Tooltip("스캐너를 다시 쓰기까지 (초)")]
    [Min(0)] public float scanCooldown = 20;
    [Min(0)] public float scanNoiseRadius = 20;
    [Tooltip("스캔 한 번에 몬스터를 보여 주는 반경 (m, 벽 너머도)")]
    [Min(1)] public float scanMonsterRadius = 30;
    [Tooltip("몬스터를 보여 주는 시간 (초)")]
    [Min(0.5f)] public float scanMonsterSeconds = 6;
    [Min(0)] public int healStart = 2;
    [Min(1)] public int healMax = 4;
    [Min(1)] public int healPerBattery = 1;
    [Tooltip("장비를 든 채 R을 이만큼 누르면 배터리 1개로 충전 (초)")]
    [Min(0.1f)] public float chargeSeconds = 2;

    [Header("인원별 보정 (1인, 2인, 3인, 4인)")]
    [Tooltip("층마다 놓이는 배터리 개수 (1인 값은 에디터 혼자 시험용)")]
    public int[] batteriesByPlayers = { 3, 3, 4, 5 };
    public float[] monsterHealthByPlayers = { 0.4f, 0.7f, 1f, 1.3f };
    public int[] ammoPacksByPlayers = { 2, 3, 4, 5 };
    public int[] syringesByPlayers = { 2, 3, 3, 4 };
    [Tooltip("버티기 임무 시간 배율 (발전기·내려받기·연료 충전·점화)")]
    public float[] holdoutByPlayers = { 0.7f, 0.9f, 1f, 1f };
    [Tooltip("두 장치를 함께 작동할 때 시간 제한 (초). 살아 있는 대원이 혼자면 제한 없음")]
    public float[] syncWindowByPlayers = { 10f, 10f, 10f, 8f };

    [Header("3층 전송·탈출")]
    [Tooltip("내려간 차단기를 올려야 하는 시간 (초). 지금 살아 있는 대원 1·2·3·4명 기준: 한 명은 보안실 화면을 보므로 나머지가 뛰어갈 시간 (차단기 사이가 최대 111m)")]
    public float[] breakerSecondsByCrew = { 60f, 45f, 32f, 25f };
    [Tooltip("첫 대원이 계단실에 들어간 뒤 문이 닫히기까지 (초). 콘솔에서 A 61m 약 16초, B 81m 약 22초 (지구력 포함)")]
    [Min(3)] public float floor3EscapeSeconds = 30f;

    [Header("시험")]
    [Tooltip("에디터에서 층 씬을 바로 실행할 때(오프라인) 몇 인 기준으로 할지")]
    [Range(1, 4)] public int offlinePlayers = 1;
    [Tooltip("판 기록 파일 남기기 (persistentDataPath/PlayLogs)")]
    public bool writePlayLogs = true;

    // ------------------------------------------------------------------ 불러오기
    static GameBalance _current;
    /// <summary>게임을 시작할 때의 인원 (1~4). 로비에서 정한다. 0이면 아직 모름 → 오프라인 값</summary>
    public static int StartPlayers;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _current = null; StartPlayers = 0; }

    public static GameBalance Current
    {
        get
        {
            if (_current == null)
            {
                _current = Resources.Load<GameBalance>("GameBalance");
                if (_current == null) _current = CreateInstance<GameBalance>();
            }
            return _current;
        }
    }

    /// <summary>보정에 쓰는 인원 (1~4)</summary>
    public static int Players => Mathf.Clamp(StartPlayers > 0 ? StartPlayers : Current.offlinePlayers, 1, 4);

    static T ByPlayers<T>(T[] table, T fallback) => table != null && table.Length > 0 ? table[Mathf.Clamp(Players - 1, 0, table.Length - 1)] : fallback;

    public static float MonsterHealthScale => ByPlayers(Current.monsterHealthByPlayers, 1f);
    public static float HoldoutScale => ByPlayers(Current.holdoutByPlayers, 1f);
    public static float SyncWindow => ByPlayers(Current.syncWindowByPlayers, 10f);
    /// <summary>3층 차단기 제한 시간 (living = 지금 살아 있는 대원 수)</summary>
    public static float BreakerSeconds(int living)
    {
        var table = Current.breakerSecondsByCrew;
        return table != null && table.Length > 0 ? table[Mathf.Clamp(living - 1, 0, table.Length - 1)] : 45f;
    }

    /// <summary>n번째(1부터) 탄알집이 놓이려면 필요한 최소 인원 (5 = 놓이지 않음)</summary>
    public static int MinPlayersForAmmo(int n) => MinPlayers(Current.ammoPacksByPlayers, n);
    public static int MinPlayersForSyringe(int n) => MinPlayers(Current.syringesByPlayers, n);
    /// <summary>n번째(1부터) 배터리가 놓이려면 필요한 최소 인원 (5 = 놓이지 않음)</summary>
    public static int MinPlayersForBattery(int n) => MinPlayers(Current.batteriesByPlayers, n);
    /// <summary>4인 기준 층마다 배터리 최대 개수 (자리 수)</summary>
    public static int MaxBatteriesPerFloor => Current.batteriesByPlayers != null && Current.batteriesByPlayers.Length > 0 ? Mathf.Max(Current.batteriesByPlayers) : 5;

    static int MinPlayers(int[] table, int n)
    {
        for (int p = 1; p <= 4; p++) if (table != null && table.Length >= p && table[p - 1] >= n) return p;
        return 5;
    }

    /// <summary>버티기 임무: 다음 소음까지 기다릴 시간 (남은 시간이 짧으면 더 자주)</summary>
    public static float NextHoldoutNoise(float remainingSeconds)
    {
        var b = Current;
        return remainingSeconds <= b.holdoutFinalSeconds ? b.holdoutFinalInterval : b.holdoutNoiseInterval;
    }

    /// <summary>쓰러진 뒤 다시 일어나기까지 (초). 0 = 다시 일어나지 않음</summary>
    public static float RandomGroggySeconds()
    {
        var b = Current;
        if (!b.monstersRevive) return 0;
        return UnityEngine.Random.Range(Mathf.Min(b.groggyMinSeconds, b.groggyMaxSeconds), Mathf.Max(b.groggyMinSeconds, b.groggyMaxSeconds));
    }

    // ------------------------------------------------------------------ 몬스터
    public static MonsterKind KindOf(GameObject monster)
    {
        if (monster == null) return MonsterKind.Unknown;
        if (monster.GetComponent<SmallMonsterAI>() != null) return MonsterKind.Small;
        if (monster.GetComponent<FrogMonsterAI>() != null) return MonsterKind.Frog;
        if (monster.GetComponent<BlindMonsterAI>() != null) return MonsterKind.Tentacle;
        if (monster.GetComponent<EyedMonsterAI>() != null) return MonsterKind.EyedLarge;
        if (monster.GetComponent<BlindLargeMonsterAI>() != null) return MonsterKind.BlindLarge;
        return MonsterKind.Unknown;
    }

    public static string KindName(MonsterKind kind)
    {
        switch (kind)
        {
            case MonsterKind.Small: return "쪼꼬미";
            case MonsterKind.Frog: return "개구리";
            case MonsterKind.Tentacle: return "촉수형";
            case MonsterKind.EyedLarge: return "눈 있는 대형";
            case MonsterKind.BlindLarge: return "눈 없는 대형";
            default: return "기타";
        }
    }

    public static bool TryGetStatsOf(MonsterKind kind, out MonsterStats stats) => Current.TryGetStats(kind, out stats);

    public bool TryGetStats(MonsterKind kind, out MonsterStats stats)
    {
        switch (kind)
        {
            case MonsterKind.Small: stats = small; return true;
            case MonsterKind.Frog: stats = frog; return true;
            case MonsterKind.Tentacle: stats = tentacle; return true;
            case MonsterKind.EyedLarge: stats = eyedLarge; return true;
            case MonsterKind.BlindLarge: stats = blindLarge; return true;
            default: stats = default; return false;
        }
    }

    /// <summary>몬스터 HP(인원 배율 포함)·속도·피해를 이 설정 값으로 바꾼다. MonsterHealth.Awake가 부른다 (모든 화면에서 같게)</summary>
    public static float ApplyToMonster(GameObject monster, float prefabHealth)
    {
        var kind = KindOf(monster);
        if (!Current.TryGetStats(kind, out var s)) return prefabHealth;
        var melee = monster.GetComponent<MonsterMelee>();
        switch (kind)
        {
            case MonsterKind.Small: monster.GetComponent<SmallMonsterAI>().ApplyBalance(s.chaseSpeed); if (melee != null) melee.ApplyBalance(s.damage); break;
            case MonsterKind.Frog: monster.GetComponent<FrogMonsterAI>().ApplyBalance(s.chaseSpeed, Current.frogLandDamage); if (melee != null) melee.ApplyBalance(s.damage); break;
            case MonsterKind.Tentacle: monster.GetComponent<BlindMonsterAI>().ApplyBalance(s.chaseSpeed, s.damage); break;
            case MonsterKind.EyedLarge: monster.GetComponent<EyedMonsterAI>().ApplyBalance(s.chaseSpeed); if (melee != null) melee.ApplyBalance(s.damage); break;
            case MonsterKind.BlindLarge: monster.GetComponent<BlindLargeMonsterAI>().ApplyBalance(s.chaseSpeed, s.damage); break;
        }
        return Mathf.Max(1f, Mathf.Round(s.health * MonsterHealthScale));
    }
}
