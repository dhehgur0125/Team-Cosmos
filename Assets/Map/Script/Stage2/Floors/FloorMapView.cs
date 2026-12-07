using System;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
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
///    내 위치·동료 위치·바라보는 방향은 그리지 않는다.
///  - TAB을 누른 채 스캔하면 그 결과(스캔한 자리, 몬스터, 배터리·임무 물건, 목표)가 지도에 찍히고, 모든 대원 지도에 같이 보인다.
///    방장이 받아서 모두에게 나눠 주고(FpsNetworkPlayer.ScanMap.cs), 기록을 갖고 있다가 다시 참가한 대원에게도 보낸다.
///    TAB 없이 스캔하면 지금처럼 화면 표시만 (ItemDetector).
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

    // ------------------------------------------------------------------ 스캔 기록 (네트워크로 보냄)
    public enum MarkKind : byte { Origin = 0, Monster = 1, Item = 2, Box = 3, Goal = 4 }

    public struct ScanMark : INetworkSerializable
    {
        public byte kind, item;
        public Vector3 pos;
        public FixedString64Bytes label;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref kind); s.SerializeValue(ref item); s.SerializeValue(ref pos); s.SerializeValue(ref label);
        }
    }

    public struct ScanReport : INetworkSerializable
    {
        public byte floor;
        public double time;
        public ScanMark[] marks;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref floor); s.SerializeValue(ref time);
            int n = marks != null ? marks.Length : 0;
            s.SerializeValue(ref n);
            if (s.IsReader) marks = new ScanMark[Mathf.Clamp(n, 0, 256)];
            for (int i = 0; i < marks.Length; i++) marks[i].NetworkSerialize(s);
        }
    }

    const float PanelWidth = 1120f, PanelHeight = 840f, MapWidth = 1060f, MapHeight = 670f;
    const int MaxOrigins = 6, MaxHistory = 30, GoalCount = 3;
    const float MonsterFadeSeconds = 14f;
    static readonly Color Paper = new Color(0.03f, 0.085f, 0.14f, 0.9f), Grid = new Color(0.3f, 0.55f, 0.8f, 0.08f),
        RoomFill = new Color(0.08f, 0.19f, 0.29f, 0.97f), RoomEdge = new Color(0.8f, 0.9f, 0.96f, 0.85f),
        CorridorFill = new Color(0.45f, 0.62f, 0.76f, 0.42f), StairFill = new Color(0.17f, 0.2f, 0.24f, 0.97f),
        OriginColor = new Color(0.43f, 0.91f, 0.72f), MonsterColor = new Color(1f, 0.33f, 0.28f),
        ItemColor = new Color(0.62f, 0.83f, 1f), GoalColor = new Color(0.96f, 0.77f, 0.36f), DownColor = new Color(0.43f, 0.91f, 0.72f, 0.9f);

    public static FloorMapView Instance { get; private set; }
    /// <summary>내 화면에 지도가 열려 있는지 (TAB 누르는 중)</summary>
    public static bool IsOpen => Instance != null && Instance._open;
    /// <summary>시험용: TAB 없이 지도를 연 것으로 친다 (코드로 시험할 때)</summary>
    public static bool DebugForceOpen;

    static readonly List<ScanReport> _serverHistory = new List<ScanReport>();
    static int _serverHistoryFloor = -1;
    static readonly List<ScanReport> _pending = new List<ScanReport>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; DebugForceOpen = false; _serverHistory.Clear(); _serverHistoryFloor = -1; _pending.Clear(); }

    int _floor;
    bool _open, _built, _historyRequested;
    CanvasGroup _group;
    RectTransform _mapRoot, _markRoot;
    Vector2 _center;
    float _scale = 6f;
    TMP_Text _scanHint;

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

    void Start()
    {
        Build();
        // 지도가 만들어지기 전에 받은 기록
        for (int i = 0; i < _pending.Count; i++) Apply(_pending[i]);
        _pending.Clear();
    }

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

        // 게임 도중 들어온 대원: 방장에게 이 층의 스캔 기록을 한 번 받는다
        if (!_historyRequested && Stage2NetworkBootstrap.IsOnline && NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
        {
            var me = FpsNetworkPlayer.Local;
            if (me != null && me.IsSpawned) { _historyRequested = true; me.RequestScanHistory(); }
        }
    }

    // ------------------------------------------------------------------ 그리기 (한 번)
    void Build()
    {
        var canvas = HudStyle.Canvas(transform, "Floor Map Canvas", 60);
        var root = HudStyle.Group(canvas.transform, "Floor Map");
        HudStyle.Stretch(root);
        _group = root.gameObject.AddComponent<CanvasGroup>();
        _group.interactable = false; _group.blocksRaycasts = false; _group.alpha = 0f;

        var dim = HudStyle.Img(root, "Dim", new Color(0f, 0f, 0f, 0.35f));
        HudStyle.Stretch(dim.rectTransform);
        var panel = HudStyle.Img(root, "Panel", Paper);
        HudStyle.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(PanelWidth, PanelHeight));
        var edge = panel.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(RoomEdge.r, RoomEdge.g, RoomEdge.b, 0.35f); edge.effectDistance = new Vector2(1.5f, -1.5f);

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
        var north = HudStyle.Text(panel.transform, "North", "위쪽이 북쪽", 15, HudStyle.Dim, TextAlignmentOptions.Right);
        HudStyle.Place(north.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-30, -26), new Vector2(300, 24));

        _scanHint = HudStyle.Text(panel.transform, "Hint", "", 15, HudStyle.Dim, TextAlignmentOptions.Center);
        HudStyle.Place(_scanHint.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(PanelWidth - 60, 48));
        _scanHint.textWrappingMode = TextWrappingModes.Normal;
        _scanHint.text = "내 위치는 표시되지 않습니다 · 스캐너를 든 대원이 [" + GameKeys.Label(GameAction.Map) + "]을 누른 채 왼쪽 클릭으로 스캔하면 결과가 모든 대원 지도에 표시됩니다\n"
                         + "<color=#6EE7B7>○</color> 스캔한 자리   <color=#FF544A>●</color> 몬스터(스캔 순간)   <color=#9FD4FF>■</color> 물건   <color=#F5C35B>●</color> 목표";

        var mapGo = new GameObject("Map", typeof(RectTransform));
        mapGo.transform.SetParent(panel.transform, false);
        _mapRoot = (RectTransform)mapGo.transform;
        HudStyle.Place(_mapRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(MapWidth, MapHeight));

        var layout = LoadFloor(_floor);
        var stairA = Rect.MinMaxRect(-58f, -8f, -42f, 8f);
        var stairB = Rect.MinMaxRect(42f, -8f, 58f, 8f);
        Fit(layout, stairA, stairB);
        if (layout != null && layout.corridors != null)
            foreach (var c in layout.corridors) Area(Rect.MinMaxRect(c.x0, c.z0, c.x1, c.z1), CorridorFill, null, false);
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

    /// <summary>월드 (x, z) → 지도 위 좌표. 북쪽(-z)이 위 (3층 감시 화면과 같음)</summary>
    Vector2 ToMap(float x, float z) => new Vector2((x - _center.x) * _scale, -(z - _center.y) * _scale);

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
        HudStyle.Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), ToMap(world.center.x, world.yMin) + new Vector2(0, 4), new Vector2(160, 22));
        var ft = FloorTransition.Instance;
        bool down = ft != null && ft.HasNextFloor && ft.AllowsSide(side);
        if (!down) return;
        var hint = HudStyle.Text(_mapRoot, side + " Down", "내려가는 계단", 13, DownColor, TextAlignmentOptions.Center);
        HudStyle.Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), ToMap(world.center.x, world.yMax) - new Vector2(0, 4), new Vector2(160, 20));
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
        HudStyle.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), ToMap(world.x, world.z), new Vector2(size, size));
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
        HudStyle.Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), ToMap(world.x, world.z) + new Vector2(14, 0), new Vector2(260, 20));
        label.transform.SetAsLastSibling();
    }

    // ------------------------------------------------------------------ 스캔 → 지도
    static readonly List<MissionGoal> _goalBuffer = new List<MissionGoal>();
    static readonly List<ScanMark> _markBuffer = new List<ScanMark>();

    /// <summary>스캐너가 스캔했을 때 (ItemDetector.TryUseScanner). 지도가 열려 있을 때만 지도에 올린다.</summary>
    public static void ReportScan(ItemDetector detector)
    {
        if (!IsOpen || detector == null) return;
        var view = Instance;
        Vector3 origin = detector.transform.position;
        _markBuffer.Clear();
        _markBuffer.Add(new ScanMark { kind = (byte)MarkKind.Origin, pos = origin });

        float monsterRadius = GameBalance.Current != null ? GameBalance.Current.scanMonsterRadius : 30f;
        foreach (var monster in FindObjectsByType<MonsterHealth>(FindObjectsSortMode.None))
        {
            if (monster == null || !monster.isActiveAndEnabled || monster.gameObject.scene != detector.gameObject.scene) continue;
            if (Vector3.Distance(monster.transform.position, origin) > monsterRadius) continue;
            _markBuffer.Add(new ScanMark { kind = (byte)MarkKind.Monster, pos = monster.transform.position });
        }

        float itemRadius = Mathf.Max(1f, detector.scannerRadius);
        foreach (var p in FindObjectsByType<FpsWorldPickup>(FindObjectsSortMode.None))
        {
            if (p == null || !p.isActiveAndEnabled || p.IsClaimed || p.storedInContainer || p.gameObject.scene != detector.gameObject.scene) continue;
            if (p.Item != FarmingItemKind.Battery && !FarmingItems.IsMissionItem(p.Item)) continue;
            if (p.GetComponentInParent<FpsInventory>() != null) continue;   // 누가 들고 있는 것
            Vector3 d = p.transform.position - origin;
            if (Mathf.Abs(d.y) > 4f || d.sqrMagnitude > itemRadius * itemRadius) continue;
            _markBuffer.Add(new ScanMark { kind = (byte)MarkKind.Item, item = (byte)p.Item, pos = p.transform.position });
        }
        foreach (var b in FindObjectsByType<LootContainer>(FindObjectsSortMode.None))
        {
            if (b == null || !b.isActiveAndEnabled || b.gameObject.scene != detector.gameObject.scene || !b.CanScan) continue;
            Vector3 d = b.transform.position - origin;
            if (Mathf.Abs(d.y) > 4f || d.sqrMagnitude > itemRadius * itemRadius) continue;
            var reward = b.MissionReward;
            if (reward == null) continue;
            _markBuffer.Add(new ScanMark { kind = (byte)MarkKind.Box, item = (byte)reward.Item, pos = b.transform.position });
        }

        // 목표 (스캔 화살표와 같은 것, 가까운 3곳)
        FloorMission.CollectGoals(detector.GetComponent<FpsHealth>(), _goalBuffer);
        _goalBuffer.Sort((a, b) => (a.Position - origin).sqrMagnitude.CompareTo((b.Position - origin).sqrMagnitude));
        for (int i = 0; i < _goalBuffer.Count && i < GoalCount; i++)
            _markBuffer.Add(new ScanMark { kind = (byte)MarkKind.Goal, pos = _goalBuffer[i].Position, label = Fixed(_goalBuffer[i].label) });

        var report = new ScanReport { floor = (byte)view._floor, time = Now(), marks = _markBuffer.ToArray() };
        var me = FpsNetworkPlayer.Local;
        if (Stage2NetworkBootstrap.IsOnline && me != null && me.IsSpawned) me.SendScanMap(report);
        else Receive(report);
        Debug.Log("[FloorMap] 스캔을 지도에 올림: 표시 " + report.marks.Length + "개");
    }

    static FixedString64Bytes Fixed(string s)
    {
        if (string.IsNullOrEmpty(s)) return default;
        var f = new FixedString64Bytes();
        // 64바이트를 넘으면 글자 단위로 자른다 (한글 = 3바이트)
        for (int i = 0; i < s.Length; i++)
            if (f.Append(s[i]) != FormatError.None) break;
        return f;
    }

    /// <summary>방장: 받은 스캔을 기록한다 (이 층 것만). 나중에 들어온 대원에게 다시 보낸다.</summary>
    public static bool ServerRecord(ScanReport r)
    {
        var ft = FloorTransition.Instance;
        if (ft == null || r.floor != ft.floor) return false;
        if (_serverHistoryFloor != ft.floor) { _serverHistory.Clear(); _serverHistoryFloor = ft.floor; }
        _serverHistory.Add(r);
        if (_serverHistory.Count > MaxHistory) _serverHistory.RemoveAt(0);
        return true;
    }

    public static List<ScanReport> ServerHistory()
    {
        var ft = FloorTransition.Instance;
        if (ft == null || _serverHistoryFloor != ft.floor) _serverHistory.Clear();
        return _serverHistory;
    }

    /// <summary>모든 PC: 스캔 기록을 받아 지도에 넣는다</summary>
    public static void Receive(ScanReport r)
    {
        if (Instance == null || !Instance._built) { _pending.Add(r); if (_pending.Count > MaxHistory) _pending.RemoveAt(0); return; }
        Instance.Apply(r);
    }

    void Apply(ScanReport r)
    {
        if (r.floor != _floor || r.marks == null) return;
        bool hasGoals = false;
        foreach (var m in r.marks) if (m.kind == (byte)MarkKind.Goal) { hasGoals = true; break; }
        if (hasGoals) _marks.RemoveAll(x => x.kind == MarkKind.Goal);   // 목표는 가장 최근 스캔 것만
        foreach (var m in r.marks)
        {
            var kind = (MarkKind)m.kind;
            if (kind == MarkKind.Item || kind == MarkKind.Box)
                _marks.RemoveAll(x => x.kind == kind && x.item == (FarmingItemKind)m.item && (x.pos - m.pos).sqrMagnitude < 1f);   // 같은 물건은 한 번만
            _marks.Add(new LiveMark { kind = kind, item = (FarmingItemKind)m.item, pos = m.pos, label = m.label.ToString(), time = r.time });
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
        int o = 0, mo = 0, it = 0, g = 0;
        foreach (var m in _marks)
            switch (m.kind) { case MarkKind.Origin: o++; break; case MarkKind.Monster: mo++; break; case MarkKind.Goal: g++; break; default: it++; break; }
        return "floor " + _floor + " open " + _open + " origin " + o + " monster " + mo + " item " + it + " goal " + g;
    }
}
