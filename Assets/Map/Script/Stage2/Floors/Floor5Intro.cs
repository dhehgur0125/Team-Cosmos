using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VoidLast.Player;

/// <summary>
/// 5층 = 배우는 층 (개편 10단계, 2026-12-04). FloorTransition.Awake가 5층에서만 붙인다.
/// 쫓기는 위험 없이 새 규칙을 몸으로 익히도록, 시작 방에서 계단까지 가는 길에 한 가지씩 해 보게 한다.
///  - 몬스터 없음, 경보·습격 연출 없음 (층에 들어올 때 씬에 남은 몬스터를 지운다)
///  - 시작 방: 함내 방송(글자) + 왼쪽 목표에 손전등(E) · 무전(V) · 마이크 막대 안내
///  - 보급실(생활 물자 보관실): 배터리 줍고 1번 장비를 든 채 R로 충전
///  - 복도: 캐비닛 앞을 처음 지나면 대원의 혼잣말 자막만 ("여기라면 몬스터를 피해 숨을 수 있을 것 같다.")
///  - 몬스터 정보 종이 4장(MonsterNotePaper): 바라보고 F → 크게 읽기(MonsterNoteView), 모두의 ESC 메뉴 "자료"에 추가
///  - 계단으로 가서 모두 모여 F를 눌러 내려간다
/// 해 본 것(손전등·무전·배터리·충전·혼잣말)은 대원마다 이 PC에서 한 판 동안 기억한다 (ResetProgress = 새 게임).
/// 예전의 처음 실행 도움말(VL_Tips_Shown)은 이 과정으로 바꿨다.
/// </summary>
[DisallowMultipleComponent]
public sealed class Floor5Intro : MonoBehaviour
{
    const float ToastGap = 6.5f;
    const float ReadDistance = 2.4f;
    const float CabinetSayDistance = 3.2f;
    const string CabinetLine = "여기라면 몬스터를 피해 숨을 수 있을 것 같다.";
    const string SupplyRoom = "보급실(생활 물자 보관실 · 동쪽)";

    // 해 본 것 (한 판 동안)
    static bool _light, _radio, _battery, _charged, _cabinetSaid;

    MissionHud _hud;
    TMP_Text _subtitle;
    CanvasGroup _subtitleGroup;
    float _subtitleUntil;
    MonsterNotePaper _target;
    readonly RaycastHit[] _hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => ResetProgress();

    /// <summary>새 게임 (FloorCarryOver.ResetAll)</summary>
    public static void ResetProgress() { _light = _radio = _battery = _charged = _cabinetSaid = false; }

    public void Init(TMP_FontAsset font, bool gameStart)
    {
        _hud = new MissionHud(transform, font, "5층 · 승무원 구역");
        // 5층은 왼쪽 목표 목록이 길어서, 위쪽 가운데 알림(함내 방송)이 목록과 겹친다 → 화면 아래 가운데(혼잣말 자막 위)로
        _hud.PlaceToast(new Vector2(0.5f, 0f), new Vector2(0, 310), 1400);
        BuildSubtitle();
        RemoveMonsters();
        MonsterNotes.Learned += OnLearned;
        FpsBatteryCharge.Charged += OnCharged;
        if (gameStart) StartCoroutine(Broadcast());
    }

    void OnDestroy()
    {
        MonsterNotes.Learned -= OnLearned;
        FpsBatteryCharge.Charged -= OnCharged;
        if (MonsterNoteView.IsOpen) MonsterNoteView.Close();
    }

    /// <summary>5층에는 몬스터가 나오지 않는다 (예전 씬에 남은 몬스터도 네트워크 생성 전에 지운다)</summary>
    static void RemoveMonsters()
    {
        int removed = 0;
        foreach (var m in FindObjectsByType<VoidLast.Monster.MonsterHealth>(FindObjectsInactive.Include))
        {
            if (m == null) continue;
            DestroyImmediate(m.gameObject);
            removed++;
        }
        if (removed > 0) Debug.Log("[Floor5] 배우는 층: 몬스터 " + removed + "마리를 뺌");
    }

    void Update()
    {
        if (_hud == null) return;
        var me = LocalPlayer();
        TrackPractice(me);
        Objectives();
        Papers(me);
        CabinetMonologue(me);
        _subtitleGroup.alpha = Mathf.MoveTowards(_subtitleGroup.alpha, Time.unscaledTime < _subtitleUntil ? 1f : 0f, Time.unscaledDeltaTime * 2.5f);
        _hud.Tick();
    }

    // ------------------------------------------------------------------ 목표 (왼쪽 위)
    void Objectives()
    {
        string K(GameAction a) => "[" + GameKeys.Label(a) + "]";
        _hud.BeginObjectives();
        _hud.Raw("목표 — 1층 격납고의 탈출선까지 내려가기 · <color=#9FB3C2>5층에는 몬스터가 없습니다. 천천히 익혀 두십시오</color>");
        _hud.Line(_light, K(GameAction.Flashlight) + " 손전등 켜기");
        _hud.Line(_radio, K(GameAction.Radio) + "를 누르고 무전으로 말해 보기");
        _hud.Raw("오른쪽 위 마이크 막대 = 지금 내 목소리가 몬스터에게 들리는 거리");
        _hud.Line(_battery, SupplyRoom + " 상자에서 배터리 찾기 (" + K(GameAction.Interact) + " 길게)");
        _hud.Line(_charged, "1번 장비를 들고 " + K(GameAction.Reload) + " 길게 눌러 배터리로 충전");
        int read = MonsterNotes.Count;
        _hud.Line(read >= MonsterNotes.Total, "방마다 있는 몬스터 정보 종이 읽기 " + read + "/" + MonsterNotes.Total + "  <color=#9FB3C2>(ESC → 자료)</color>");
        _hud.Line(false, "계단(A 또는 B)에 모두 모여 " + K(GameAction.Interact) + " → 4층으로");
        _hud.EndObjectives();
    }

    void TrackPractice(FpsHealth me)
    {
        if (me == null || me.IsDead) return;
        if (!_light)
        {
            var lamp = me.GetComponent<FpsWeaponFlashlight>();
            if (lamp != null && lamp.On) _light = true;
        }
        if (!_radio && !FpsInput.Blocked && !PauseMenu.IsOpen && !MonsterNoteView.IsOpen && GameKeys.Down(GameAction.Radio)) _radio = true;
        if (!_battery)
        {
            var inv = me.GetComponent<FpsInventory>();
            if (inv != null && inv.Batteries > 0) _battery = true;
        }
    }

    void OnCharged(GameObject who)
    {
        var me = LocalPlayer();
        if (me != null && who == me.gameObject) { _charged = true; _battery = true; }
    }

    // ------------------------------------------------------------------ 몬스터 정보 종이
    void Papers(FpsHealth me)
    {
        _target = null;
        bool free = me != null && !me.IsDead && !FpsInput.Blocked && !FpsInput.HideLock && !PauseMenu.IsOpen && !MonsterNoteView.IsOpen && !FloorTransition.InCutscene;
        if (free) _target = LookedPaper();
        if (_target == null) { _hud.SetPrompt("", 0f); return; }

        var note = MonsterNotes.All[Mathf.Clamp(_target.index, 0, MonsterNotes.Total - 1)];
        string key = "[" + GameKeys.Label(GameAction.Interact) + "] ";
        _hud.SetPrompt(MonsterNotes.IsKnown(_target.index)
            ? key + "연구원 메모 다시 읽기   " + note.monster + " · 자료에 있음"
            : key + "연구원 메모 읽기   몬스터 정보 종이", 0f);
        if (GameKeys.Down(GameAction.Interact))
        {
            MonsterNotes.Read(_target.index);
            MonsterNoteView.Open(_target.index);
            _hud.SetPrompt("", 0f);
        }
    }

    /// <summary>화면 가운데로 보이는 종이 (가까운 벽·물건이 가리면 못 봄)</summary>
    MonsterNotePaper LookedPaper()
    {
        var cam = Camera.main;
        if (cam == null || MonsterNotePaper.All.Count == 0) return null;
        var ray = new Ray(cam.transform.position, cam.transform.forward);
        int n = Physics.RaycastNonAlloc(ray, _hits, ReadDistance, ~0, QueryTriggerInteraction.Collide);
        MonsterNotePaper best = null;
        float bestDist = float.MaxValue, wall = float.MaxValue;
        var self = LocalPlayer();
        for (int i = 0; i < n; i++)
        {
            var h = _hits[i];
            if (self != null && h.collider.transform.IsChildOf(self.transform)) continue;
            var paper = MonsterNotePaper.From(h.collider);
            if (paper != null) { if (h.distance < bestDist) { bestDist = h.distance; best = paper; } continue; }
            if (!h.collider.isTrigger && h.distance < wall) wall = h.distance;
        }
        return best != null && bestDist <= wall + 0.05f ? best : null;
    }

    void OnLearned(int index)
    {
        if (index < 0 || index >= MonsterNotes.Total) return;
        _hud.Toast("<color=#7DD3FC>자료 추가</color>  " + MonsterNotes.All[index].monster + " 메모 · ESC 메뉴 → 자료에서 다시 볼 수 있습니다  (" + MonsterNotes.Count + "/" + MonsterNotes.Total + ")");
    }

    // ------------------------------------------------------------------ 캐비닛 혼잣말 (자막만, 한 판에 한 번)
    void CabinetMonologue(FpsHealth me)
    {
        if (_cabinetSaid || me == null || me.IsDead || FloorTransition.InCutscene) return;
        Vector3 at = me.transform.position;
        foreach (var c in HideCabinet.All)
        {
            if (c == null) continue;
            Vector3 front = c.OutsidePoint;
            if (Mathf.Abs(front.y - at.y) > 2f) continue;
            front.y = at.y;
            if (Vector3.Distance(front, at) > CabinetSayDistance) continue;
            // 캐비닛 앞쪽에 있을 때만 (뒤·옆 벽 너머 제외)
            if (Vector3.Dot(c.Forward, at - c.transform.position) < 0.2f) continue;
            _cabinetSaid = true;
            Say(CabinetLine);
            return;
        }
    }

    void BuildSubtitle()
    {
        var group = HudStyle.Group(_hud.Root, "Subtitle");
        MissionHud.Anchor(group, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 250), new Vector2(1400, 44));
        _subtitleGroup = group.gameObject.AddComponent<CanvasGroup>();
        _subtitleGroup.alpha = 0f;
        _subtitle = _hud.Txt(group, "Text", "", 24, HudStyle.Ink, TextAlignmentOptions.Center);
        _subtitle.fontStyle = FontStyles.Italic;
        MissionHud.Stretch(_subtitle.rectTransform);
    }

    /// <summary>대원의 혼잣말 자막 (소리 없음)</summary>
    void Say(string line)
    {
        _subtitle.text = "\"" + line + "\"";
        _subtitleUntil = Time.unscaledTime + 5f;
    }

    // ------------------------------------------------------------------ 함내 방송 (게임 시작 때만, 글자)
    IEnumerator Broadcast()
    {
        // 로딩 화면·도착 연출이 끝나고 조작할 수 있게 된 뒤에 시작
        while (LoadingScreen.IsShowing || FloorTransition.InCutscene) yield return null;
        yield return new WaitForSeconds(1.5f);

        string tag = "<color=#7DD3FC>[함내 방송]</color> ";
        string[] lines =
        {
            tag + "하층 화물 구역에서 외부 생명체가 감지되었습니다. 전 승무원은 1층 격납고의 탈출선으로 이동하십시오.",
            tag + "아래층 시스템이 손상되었습니다. 층마다 시스템을 복구해야 다음 계단이 열립니다.",
            tag + "생명체는 소리와 시야로 사람을 찾습니다. 각 방에 남은 연구 기록을 확인하십시오.",
        };
        foreach (var l in lines)
        {
            _hud.Toast(l);
            yield return new WaitForSeconds(ToastGap);
        }
    }

    static FpsHealth LocalPlayer()
    {
        if (Stage2NetworkBootstrap.IsOnline) return FpsNetworkPlayer.Local != null ? FpsNetworkPlayer.Local.Health : null;
        var cam = Camera.main;
        return cam != null ? cam.GetComponentInParent<FpsHealth>() : null;
    }
}
