using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using VoidLast.Monster;
using VoidLast.Player;

/// <summary>
/// TAB 층 지도 (2026-12-07, 기획서 "VOID LAST 플레이테스트 수정 기획" 10번). 지도 아이템을 없애고 모든 대원이 TAB으로 연다.
///  - TAB(키 설정 "지도")을 누르고 있는 동안만 보인다. 보는 동안 걸을 수 있고, 사격·상호작용·칸 바꾸기는 막는다(FpsInput.MapOpen).
///    단, 스캐너를 든 대원은 TAB을 누른 채 왼쪽 클릭으로 스캔할 수 있다.
///  - 지도에는 방·통로·계단·방 이름만 그린다(Resources/Map/FloorMapLayout.json, 메뉴 Tools/VOID LAST/Map/Export Floor Map Layout).
///    평소에는 내 위치·동료 위치·바라보는 방향을 그리지 않는다.
///  - 스캔하면(TAB을 누르지 않아도) 그 결과(스캔한 자리, 그 순간 동료 위치, 몬스터, 배터리·임무 물건, 목표)가 **스캔한 대원의 지도에만** 찍힌다
///    (2026-12-07 사용자 결정: 다른 대원과 나누지 않음, 네트워크로 보내지 않음). 동료·몬스터 점은 스캔 순간 위치라 잠시 뒤 흐려진다.
///    화면에는 파동만 나간다 (2026-12-08, ItemDetector.TryUseScanner).
///  - 죽어서 관전할 때도 열 수 있다. 층을 옮기면 빈 지도로 시작한다.
///  - 3층 보안실 감시 화면(F3MonitorMap)이 떠 있으면 그쪽이 앞이라 이 지도는 숨긴다.
/// FloorTransition.Awake가 층 씬마다 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class FloorMapView : MonoBehaviour
{
    // ------------------------------------------------------------------ 배치 자료 (Resources/Map/FloorMapLayout.json)
    [Serializable] public class LayoutFile { public List<LayoutFloor> floors; }
    [Serializable] public class LayoutFloor { public int n; public List<LayoutRoom> rooms; public List<LayoutRect> corridors; }
    [Serializable] public class LayoutRoom { public string name; public float x0, z0, x1, z1; }
    [Serializable] public class LayoutRect { public float x0, z0, x1, z1; }

    // ------------------------------------------------------------------ 스캔 표시 (내 지도에만)
    public enum MarkKind : byte { Origin = 0, Monster = 1, Item = 2, Box = 3, Goal = 4, Crew = 5 }

    const float PanelWidth = 1120f, PanelHeight = 840f, MapWidth = 1060f, MapHeight = 670f;
    const int MaxOrigins = 6, GoalCount = 3;
    const float MonsterFadeSeconds = 14f;
    // 우주복 색 (PlayerSuitColor와 같은 순서: 1P 주황, 2P 파랑, 3P 초록, 4P 보라)
    static readonly Color[] CrewColors =
    {
        new Color(1f, 0.6f, 0.25f), new Color(0.35f, 0.62f, 1f), new Color(0.4f, 0.9f, 0.5f), new Color(0.78f, 0.5f, 1f),
    };
    static readonly Color Paper = new Color(0.03f, 0.085f, 0.14f, 0.75f), Grid = new Color(0.3f, 0.55f, 0.8f, 0.08f),
        RoomFill = new Color(0.08f, 0.19f, 0.29f, 0.97f), RoomEdge = new Color(0.8f, 0.9f, 0.96f, 0.85f),
        CorridorFill = new Color(0.45f, 0.62f, 0.76f, 0.42f), StairFill = new Color(0.17f, 0.2f, 0.24f, 0.97f),
        OriginColor = new Color(0.43f, 0.91f, 0.72f), MonsterColor = new Color(1f, 0.33f, 0.28f),
        ItemColor = new Color(0.62f, 0.83f, 1f), GoalColor = new Color(0.96f, 0.77f, 0.36f);

    public static FloorMapView Instance { get; private set; }
    /// <summary>내 화면에 지도가 열려 있는지 (TAB 누르는 중)</summary>
    public static bool IsOpen => Instance != null && Instance._open;
    /// <summary>시험용: TAB 없이 지도를 연 것으로 친다 (코드로 시험할 때)</summary>
    public static bool DebugForceOpen;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; DebugForceOpen = false; }

    int _floor;
    bool _open, _built;
    CanvasGroup _group;
    RectTransform _mapRoot, _markRoot;
    Vector2 _center;
    float _scale = 6f;
    // 5층: 조종실로 가는 128m짜리 긴 통로까지 넣으면 방들이 작아져서, 앞부분만 그리고 "← 조종실"로 표시한다 (2026-12-24)
    const float CockpitCutX = -78f;
    float _minX = float.NegativeInfinity;   // 이보다 서쪽에 있는 표시(동료·스캔 자리 등)는 지도 왼쪽 끝에 찍는다

    class LiveMark
    {
        public MarkKind kind;
        public FarmingItemKind item;
        public Vector3 pos;
        public string label;
        public double time;
        public FpsWorldPickup pickup;
        public LootContainer box;
        public bool resolved;
        public Color color;
    }
    readonly List<LiveMark> _marks = new List<LiveMark>();
    readonly List<Image> _dots = new List<Image>();
    readonly List<TMP_Text> _labels = new List<TMP_Text>();

    /// <summary>층 씬마다 한 번 (FloorTransition.Awake)</summary>
    public static FloorMapView Ensure(int floor, Transform parent)
    {
        if (Instance != null && Instance._floor == floor && Instance.gameObject.scene == parent.gameObject.scene) return Instance;
        var view = new GameObject("Floor Map (TAB)").AddComponent<FloorMapView>();
        view.transform.SetParent(parent, false);
        view._floor = floor;
        return view;
    }

    void Awake() { Instance = this; }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        FpsInput.MapOpen = false;
    }

    void OnDisable() { FpsInput.MapOpen = false; _open = false; }

    void Start() { Build(); }

    // ------------------------------------------------------------------ 열고 닫기
    void Update()
    {
        bool want = _built && (DebugForceOpen || GameKeys.Held(GameAction.Map) && Application.isFocused)
                    && !PauseMenu.IsOpen && !SettingsWindow.IsOpen && !MonsterNoteView.IsOpen && !MissionHud.NoteOpen
                    && !FloorTransition.InCutscene && !LoadingScreen.IsShowing && !F3MonitorMap.AnyVisible
                    && !GameKeys.Listening;
        if (want != _open)
        {
            _open = want;
            if (_open) Redraw();
        }
        FpsInput.MapOpen = _open;
        if (_group != null)
        {
            _group.alpha = Mathf.MoveTowards(_group.alpha, _open ? 1f : 0f, Time.unscaledDeltaTime / 0.12f);
            bool show = _group.alpha > 0.001f;
            if (_group.gameObject.activeSelf != show) _group.gameObject.SetActive(show);
        }
        if (_open) Redraw();
    }

    // ------------------------------------------------------------------ 그리기 (한 번)
    void Build()
    {
        var canvas = HudStyle.Canvas(transform, "Floor Map Canvas", 60);
        var root = HudStyle.Group(canvas.transform, "Floor Map");
        HudStyle.Stretch(root);
        _group = root.gameObject.AddComponent<CanvasGroup>();
        _group.interactable = false; _group.blocksRaycasts = false; _group.alpha = 0f;

        var dim = HudStyle.Img(root, "Dim", new Color(0f, 0f, 0f, 0.15f));
        HudStyle.Stretch(dim.rectTransform);
        var panel = HudStyle.Img(root, "Panel", Paper);
        HudStyle.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(PanelWidth, PanelHeight));
        // 테두리: Outline 효과는 판 전체를 밝은 색으로 겹쳐 그려 바탕이 회색으로 떠서, 얇은 선 4개로 그린다
        var edgeColor = new Color(RoomEdge.r, RoomEdge.g, RoomEdge.b, 0.35f);
        var edges = new[] {
            (new Vector2(0.5f, 1f), new Vector2(PanelWidth, 1.5f)), (new Vector2(0.5f, 0f), new Vector2(PanelWidth, 1.5f)),
            (new Vector2(0f, 0.5f), new Vector2(1.5f, PanelHeight)), (new Vector2(1f, 0.5f), new Vector2(1.5f, PanelHeight)) };
        foreach (var (anchor, size) in edges)
        {
            var line = HudStyle.Img(panel.transform, "Edge", edgeColor);
            HudStyle.Place(line.rectTransform, anchor, anchor, Vector2.zero, size);
        }

        // 모눈
        for (float x = -PanelWidth * 0.5f + 40; x < PanelWidth * 0.5f; x += 40)
        {
            var line = HudStyle.Img(panel.transform, "Grid", Grid);
            HudStyle.Place(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0), new Vector2(1, PanelHeight));
        }
        for (float y = -PanelHeight * 0.5f + 40; y < PanelHeight * 0.5f; y += 40)
        {
            var line = HudStyle.Img(panel.transform, "Grid", Grid);
            HudStyle.Place(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(PanelWidth, 1));
        }

        var title = HudStyle.Text(panel.transform, "Title", FloorTransition.FloorName(_floor) + " · 지도", 28, HudStyle.Ink, TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        HudStyle.Place(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -18), new Vector2(700, 40));

        var mapGo = new GameObject("Map", typeof(RectTransform));
        mapGo.transform.SetParent(panel.transform, false);
        _mapRoot = (RectTransform)mapGo.transform;
        HudStyle.Place(_mapRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(MapWidth, MapHeight));

        var layout = LoadFloor(_floor);
        var stairA = Rect.MinMaxRect(-58f, -8f, -42f, 8f);
        var stairB = Rect.MinMaxRect(42f, -8f, 58f, 8f);
        if (_floor == 5) layout = CutCockpitCorridor(layout);
        Fit(layout, stairA, stairB);
        if (layout != null && layout.corridors != null)
            foreach (var c in layout.corridors) Area(Rect.MinMaxRect(c.x0, c.z0, c.x1, c.z1), CorridorFill, null, false);
        if (!float.IsNegativeInfinity(_minX))
        {
            var cockpit = HudStyle.Text(_mapRoot, "Cockpit", "← 조종실", 15, HudStyle.Ink, TextAlignmentOptions.Left);
            HudStyle.Place(cockpit.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), ToMap(CockpitCutX, -1.5f) + new Vector2(0, 4), new Vector2(110, 22));
        }
        Stair(stairA, 'A');
        Stair(stairB, 'B');
        if (layout != null && layout.rooms != null)
            foreach (var r in layout.rooms) Area(Rect.MinMaxRect(r.x0, r.z0, r.x1, r.z1), RoomFill, r.name, true);
        if (layout == null)
        {
            var none = HudStyle.Text(_mapRoot, "None", "지도 자료를 불러올 수 없습니다.", 22, HudStyle.Soft, TextAlignmentOptions.Center);
            HudStyle.Stretch(none.rectTransform);
        }

        var marks = new GameObject("Marks", typeof(RectTransform));
        marks.transform.SetParent(_mapRoot, false);
        _markRoot = (RectTransform)marks.transform;
        HudStyle.Stretch(_markRoot);

        root.gameObject.SetActive(false);
        _built = true;
    }

    static LayoutFile _layoutCache;
    static LayoutFloor LoadFloor(int floor)
    {
        if (_layoutCache == null)
        {
            var text = Resources.Load<TextAsset>("Map/FloorMapLayout");
            if (text == null) { Debug.LogWarning("[FloorMap] Resources/Map/FloorMapLayout.json 없음 (메뉴 Tools/VOID LAST/Map/Export Floor Map Layout)"); return null; }
            _layoutCache = JsonUtility.FromJson<LayoutFile>(text.text);
        }
        if (_layoutCache?.floors == null) return null;
        foreach (var f in _layoutCache.floors) if (f.n == floor) return f;
        return null;
    }

    /// <summary>조종실로 가는 긴 통로를 CockpitCutX에서 자른 복사본 (불러온 원래 자료는 그대로 둔다)</summary>
    LayoutFloor CutCockpitCorridor(LayoutFloor source)
    {
        if (source == null || source.corridors == null) return source;
        var cut = new LayoutFloor { n = source.n, rooms = source.rooms, corridors = new List<LayoutRect>() };
        foreach (var c in source.corridors)
        {
            if (c.x0 >= CockpitCutX) { cut.corridors.Add(c); continue; }
            _minX = CockpitCutX;
            if (c.x1 > CockpitCutX) cut.corridors.Add(new LayoutRect { x0 = CockpitCutX, z0 = c.z0, x1 = c.x1, z1 = c.z1 });
        }
        return cut;
    }

    /// <summary>표시(점·이름)용: 잘라 낸 곳에 있으면 지도 왼쪽 끝으로</summary>
    Vector2 MarkToMap(Vector3 world) => ToMap(Mathf.Max(world.x, _minX), world.z);

    void Fit(LayoutFloor layout, Rect stairA, Rect stairB)
    {
        float x0 = stairA.xMin, x1 = stairB.xMax, z0 = stairA.yMin, z1 = stairA.yMax;
        void Grow(float a0, float b0, float a1, float b1) { x0 = Mathf.Min(x0, a0); x1 = Mathf.Max(x1, a1); z0 = Mathf.Min(z0, b0); z1 = Mathf.Max(z1, b1); }
        if (layout != null)
        {
            if (layout.rooms != null) foreach (var r in layout.rooms) Grow(Mathf.Min(r.x0, r.x1), Mathf.Min(r.z0, r.z1), Mathf.Max(r.x0, r.x1), Mathf.Max(r.z0, r.z1));
            if (layout.corridors != null) foreach (var r in layout.corridors) Grow(Mathf.Min(r.x0, r.x1), Mathf.Min(r.z0, r.z1), Mathf.Max(r.x0, r.x1), Mathf.Max(r.z0, r.z1));
        }
        _center = new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
        _scale = Mathf.Min(MapWidth / Mathf.Max(1f, x1 - x0), MapHeight / Mathf.Max(1f, z1 - z0));
    }

    /// <summary>월드 (x, z) → 지도 위 좌표. 위 = +z(북쪽), 오른쪽 = +x(동쪽) (3층 감시 화면과 같음).
    /// 예전엔 -z를 위로 그려 실제 맵과 좌우가 거울처럼 뒤집혀 보였다 (2026-12-24). 한 축의 부호만 바꾸면 다시 뒤집히니 주의.</summary>
    Vector2 ToMap(float x, float z) => new Vector2((x - _center.x) * _scale, (z - _center.y) * _scale);

    Image Area(Rect world, Color color, string label, bool edge)
    {
        var img = HudStyle.Img(_mapRoot, label ?? "Corridor", color);
        HudStyle.Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), ToMap(world.center.x, world.center.y), new Vector2(Mathf.Abs(world.width), Mathf.Abs(world.height)) * _scale);
        if (edge)
        {
            var o = img.gameObject.AddComponent<Outline>();
            o.effectColor = RoomEdge; o.effectDistance = new Vector2(1.5f, -1.5f);
        }
        if (!string.IsNullOrEmpty(label))
        {
            var text = HudStyle.Text(img.transform, "Name", label, 15, HudStyle.Ink, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.Normal;
            HudStyle.Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(4, 2); text.rectTransform.offsetMax = new Vector2(-4, -2);
        }
        return img;
    }

    void Stair(Rect world, char side)
    {
        var img = Area(world, StairFill, null, true);
        for (int i = 1; i <= 5; i++)
        {
            var step = HudStyle.Img(img.transform, "Step", new Color(0.6f, 0.68f, 0.74f, 0.5f));
            float h = img.rectTransform.sizeDelta.y;
            HudStyle.Place(step.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -h * 0.5f + h * i / 6f), new Vector2(img.rectTransform.sizeDelta.x - 10, 1));
        }
        var name = HudStyle.Text(_mapRoot, side + " Stair", side + " 계단", 15, HudStyle.Ink, TextAlignmentOptions.Center);
        HudStyle.Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), ToMap(world.center.x, world.yMax) + new Vector2(0, 4), new Vector2(160, 22));
        // 12-09: "내려가는 계단" 안내 글씨는 뺐다 (요청). 계단 이름(A·B 계단)만 남긴다
    }

    // ------------------------------------------------------------------ 표시 (열려 있는 동안 매 프레임)
    static double Now()
    {
        var nm = NetworkManager.Singleton;
        if (Stage2NetworkBootstrap.IsOnline && nm != null && nm.IsListening) return nm.ServerTime.Time;
        return Time.timeAsDouble;
    }

    readonly HashSet<string> _labelSeen = new HashSet<string>();
    FpsWorldPickup[] _pickupsCache;
    LootContainer[] _boxesCache;
    float _cacheAt = -10f;

    void Redraw()
    {
        if (_markRoot == null) return;
        double now = Now();
        float fadeStart = GameBalance.Current != null ? GameBalance.Current.scanMonsterSeconds : 6f;
        int used = 0, labels = 0, origins = 0;
        _labelSeen.Clear();
        for (int i = _marks.Count - 1; i >= 0; i--)
        {
            var m = _marks[i];
            float age = (float)(now - m.time);
            float alpha = 1f;
            switch (m.kind)
            {
                case MarkKind.Monster:
                    if (age > fadeStart + MonsterFadeSeconds) { _marks.RemoveAt(i); continue; }
                    alpha = age <= fadeStart ? 1f : Mathf.Clamp01(1f - (age - fadeStart) / MonsterFadeSeconds);
                    Dot(used++, m.pos, 16f, WithAlpha(MonsterColor, alpha), HudStyle.Disc);
                    break;
                case MarkKind.Crew:
                    // 동료: 스캔 순간 위치. 몬스터와 같이 잠시 뒤 흐려진다 (가장 최근 스캔 것만 남김 — Apply)
                    if (age > fadeStart + MonsterFadeSeconds) { _marks.RemoveAt(i); continue; }
                    alpha = age <= fadeStart ? 1f : Mathf.Clamp01(1f - (age - fadeStart) / MonsterFadeSeconds);
                    Dot(used++, m.pos, 20f, WithAlpha(Color.white, alpha * 0.9f), HudStyle.Disc);
                    Dot(used++, m.pos, 14f, WithAlpha(m.color, alpha), HudStyle.Disc);
                    if (!string.IsNullOrEmpty(m.label)) Label(labels++, m.pos, m.label, WithAlpha(m.color, Mathf.Max(0.35f, alpha)));
                    break;
                case MarkKind.Origin:
                    origins++;
                    alpha = origins == 1 ? 1f : 0.45f;   // 가장 최근 스캔만 진하게
                    Dot(used++, m.pos, 30f, WithAlpha(OriginColor, alpha), HudStyle.Ring);
                    Dot(used++, m.pos, 7f, WithAlpha(OriginColor, alpha), HudStyle.Disc);
                    break;
                case MarkKind.Item:
                case MarkKind.Box:
                    if (!StillThere(m)) { _marks.RemoveAt(i); continue; }
                    var icon = FarmingItems.Icon(m.item);
                    if (m.kind == MarkKind.Box) Dot(used++, m.pos, 30f, WithAlpha(ItemColor, 0.5f), null);
                    Dot(used++, m.pos, 26f, icon != null ? Color.white : ItemColor, icon != null ? icon : HudStyle.Disc);
                    break;
                case MarkKind.Goal:
                    Dot(used++, m.pos, 22f, WithAlpha(GoalColor, 0.35f), HudStyle.Disc);
                    Dot(used++, m.pos, 11f, GoalColor, HudStyle.Disc);
                    if (!string.IsNullOrEmpty(m.label) && _labelSeen.Add(m.label)) Label(labels++, m.pos, "목표 · " + m.label, GoalColor);   // 같은 이름은 한 번만
                    break;
            }
        }
        for (int i = used; i < _dots.Count; i++) if (_dots[i].gameObject.activeSelf) _dots[i].gameObject.SetActive(false);
        for (int i = labels; i < _labels.Count; i++) if (_labels[i].gameObject.activeSelf) _labels[i].gameObject.SetActive(false);
    }

    static Color WithAlpha(Color c, float a) { c.a *= a; return c; }

    /// <summary>물건 표시: 누가 주웠거나(상자는 수색했으면) 지운다</summary>
    bool StillThere(LiveMark m)
    {
        if (!m.resolved)
        {
            m.resolved = true;
            if (Time.unscaledTime - _cacheAt > 1f)
            {
                _cacheAt = Time.unscaledTime;
                _pickupsCache = FindObjectsByType<FpsWorldPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                _boxesCache = FindObjectsByType<LootContainer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            float best = 1.5f * 1.5f;
            if (m.kind == MarkKind.Item && _pickupsCache != null)
                foreach (var p in _pickupsCache)
                {
                    if (p == null || p.Item != m.item) continue;
                    float d = (p.transform.position - m.pos).sqrMagnitude;
                    if (d < best) { best = d; m.pickup = p; }
                }
            if (m.kind == MarkKind.Box && _boxesCache != null)
                foreach (var b in _boxesCache)
                {
                    if (b == null) continue;
                    float d = (b.transform.position - m.pos).sqrMagnitude;
                    if (d < best) { best = d; m.box = b; }
                }
        }
        if (m.kind == MarkKind.Item && m.pickup != null) return m.pickup.isActiveAndEnabled && !m.pickup.IsClaimed;
        if (m.kind == MarkKind.Box && m.box != null) return !m.box.searched && m.box.MissionReward != null;
        return true;   // 짝을 못 찾으면 그대로 둔다
    }

    void Dot(int index, Vector3 world, float size, Color color, Sprite sprite)
    {
        while (_dots.Count <= index)
        {
            var img = HudStyle.Img(_markRoot, "Mark", Color.white);
            img.raycastTarget = false;
            _dots.Add(img);
        }
        var dot = _dots[index];
        if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
        dot.sprite = sprite;
        dot.color = color;
        dot.preserveAspect = true;
        HudStyle.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), MarkToMap(world), new Vector2(size, size));
        dot.transform.SetSiblingIndex(index);
    }

    void Label(int index, Vector3 world, string text, Color color)
    {
        while (_labels.Count <= index)
        {
            var t = HudStyle.Text(_markRoot, "Label", "", 14, color, TextAlignmentOptions.Left);
            t.raycastTarget = false;
            _labels.Add(t);
        }
        var label = _labels[index];
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        if (label.text != text) label.text = text;
        label.color = color;
        HudStyle.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), MarkToMap(world) + new Vector2(14, 0), new Vector2(260, 20));
        label.transform.SetAsLastSibling();
    }

    // ------------------------------------------------------------------ 스캔 → 내 지도
    static readonly List<MissionGoal> _goalBuffer = new List<MissionGoal>();

    /// <summary>스캐너가 스캔했을 때 (ItemDetector.TryUseScanner). 지도를 열지 않아도, 스캔한 대원 자신의 지도에 올린다.</summary>
    public static void ReportScan(ItemDetector detector)
    {
        var view = Instance;
        if (view == null || detector == null) return;
        double now = Now();
        Vector3 origin = detector.transform.position;
        var marks = new List<LiveMark> { new LiveMark { kind = MarkKind.Origin, pos = origin, time = now } };

        // 동료: 같은 층에 있는 살아 있는 다른 대원 모두 (거리 제한 없음, 스캔 순간 위치)
        var me = FpsNetworkPlayer.Local;
        float floorY = (view._floor - 1) * 8f;
        foreach (var p in FpsNetworkPlayer.All)
        {
            if (p == null || p == me || p.Health == null || p.Health.IsDead) continue;
            if (Mathf.Abs(p.transform.position.y - floorY) > 5f) continue;
            string name = string.IsNullOrEmpty(p.Nickname) ? "동료" : p.Nickname;
            marks.Add(new LiveMark { kind = MarkKind.Crew, pos = p.transform.position, label = name, time = now,
                                     color = CrewColors[Mathf.Clamp(p.SuitSlot, 0, CrewColors.Length - 1)] });
        }

        float monsterRadius = GameBalance.Current != null ? GameBalance.Current.scanMonsterRadius : 30f;
        foreach (var monster in FindObjectsByType<MonsterHealth>(FindObjectsSortMode.None))
        {
            if (monster == null || !monster.isActiveAndEnabled || monster.gameObject.scene != detector.gameObject.scene) continue;
            if (Vector3.Distance(monster.transform.position, origin) > monsterRadius) continue;
            marks.Add(new LiveMark { kind = MarkKind.Monster, pos = monster.transform.position, time = now });
        }

        float itemRadius = Mathf.Max(1f, detector.scannerRadius);
        foreach (var p in FindObjectsByType<FpsWorldPickup>(FindObjectsSortMode.None))
        {
            if (p == null || !p.isActiveAndEnabled || p.IsClaimed || p.storedInContainer || p.gameObject.scene != detector.gameObject.scene) continue;
            if (p.Item != FarmingItemKind.Battery && !FarmingItems.IsMissionItem(p.Item)) continue;
            if (p.GetComponentInParent<FpsInventory>() != null) continue;   // 누가 들고 있는 것
            Vector3 d = p.transform.position - origin;
            if (Mathf.Abs(d.y) > 4f || d.sqrMagnitude > itemRadius * itemRadius) continue;
            marks.Add(new LiveMark { kind = MarkKind.Item, item = p.Item, pos = p.transform.position, time = now });
        }
        foreach (var b in FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
        {
            if (b == null || !b.isActiveAndEnabled || b.gameObject.scene != detector.gameObject.scene || !b.CanScan) continue;
            Vector3 d = b.transform.position - origin;
            if (Mathf.Abs(d.y) > 4f || d.sqrMagnitude > itemRadius * itemRadius) continue;
            var reward = b.MissionReward;
            if (reward == null) continue;
            marks.Add(new LiveMark { kind = MarkKind.Box, item = reward.Item, pos = b.transform.position, time = now });
        }

        // 목표 (스캔 화살표와 같은 것, 가까운 3곳)
        FloorMission.CollectGoals(detector.GetComponent<FpsHealth>(), _goalBuffer);
        _goalBuffer.Sort((a, b) => (a.Position - origin).sqrMagnitude.CompareTo((b.Position - origin).sqrMagnitude));
        for (int i = 0; i < _goalBuffer.Count && i < GoalCount; i++)
            marks.Add(new LiveMark { kind = MarkKind.Goal, pos = _goalBuffer[i].Position, label = _goalBuffer[i].label, time = now });

        view.Apply(marks);
        Debug.Log("[FloorMap] 스캔을 내 지도에 올림: 표시 " + marks.Count + "개");
    }

    void Apply(List<LiveMark> incoming)
    {
        if (!_built) return;
        // 목표·동료는 가장 최근 스캔 것만
        _marks.RemoveAll(x => x.kind == MarkKind.Goal || x.kind == MarkKind.Crew);
        foreach (var m in incoming)
        {
            if (m.kind == MarkKind.Item || m.kind == MarkKind.Box)
                _marks.RemoveAll(x => x.kind == m.kind && x.item == m.item && (x.pos - m.pos).sqrMagnitude < 1f);   // 같은 물건은 한 번만
            _marks.Add(m);
        }
        // 스캔한 자리는 최근 몇 개만
        int origins = 0;
        for (int i = _marks.Count - 1; i >= 0; i--)
            if (_marks[i].kind == MarkKind.Origin && ++origins > MaxOrigins) _marks.RemoveAt(i);
        if (_open) Redraw();
    }

    /// <summary>시험용: 지도에 있는 표시 수 (종류별)</summary>
    public string DebugSummary()
    {
        int o = 0, mo = 0, it = 0, g = 0, c = 0;
        foreach (var m in _marks)
            switch (m.kind) { case MarkKind.Origin: o++; break; case MarkKind.Monster: mo++; break; case MarkKind.Goal: g++; break; case MarkKind.Crew: c++; break; default: it++; break; }
        return "floor " + _floor + " open " + _open + " origin " + o + " monster " + mo + " item " + it + " goal " + g + " crew " + c;
    }
}
