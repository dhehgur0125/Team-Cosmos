using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 몬스터 정보 종이 읽기 화면 (화면 가운데 큰 종이). Open(번호)로 연다.
///  - 열려 있는 동안 대원 조작은 막힌다(FpsInput이 IsOpen을 봄). F(상호작용 키) 또는 ESC로 닫는다.
///  - BuildCard는 ESC 메뉴 "자료" 탭(PauseMenu)에서도 같은 모양으로 쓴다.
/// </summary>
[DefaultExecutionOrder(-450)]   // PauseMenu(-400)보다 먼저: 닫는 ESC가 ESC 메뉴를 열지 않게
public sealed class MonsterNoteView : MonoBehaviour
{
    public static bool IsOpen => _instance != null;
    static MonsterNoteView _instance;

    static readonly Color Paper = new Color(0.86f, 0.84f, 0.78f, 1f);
    static readonly Color Ink = new Color(0.12f, 0.12f, 0.14f);
    static readonly Color InkDim = new Color(0.32f, 0.31f, 0.3f);
    static readonly Color Stamp = new Color(0.62f, 0.14f, 0.1f);

    int _openFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => _instance = null;

    public static void Open(int index)
    {
        Close();
        var canvas = UiKit.NewCanvas("Monster Note", 980);
        var view = canvas.gameObject.AddComponent<MonsterNoteView>();
        view._openFrame = Time.frameCount;
        _instance = view;

        var dim = UiKit.NewImage(canvas, "Dim", new Color(0, 0, 0, 0.6f));
        dim.rectTransform.Fill();
        var card = BuildCard(canvas, index, true);
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
        card.anchoredPosition = new Vector2(0, 10);
    }

    public static void Close()
    {
        if (_instance == null) return;
        Destroy(_instance.gameObject);
        _instance = null;
    }

    void Update()
    {
        if (Time.frameCount == _openFrame) return;   // 연 F가 바로 닫지 않게
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { PauseMenu.EscUsedFrame = Time.frameCount; Close(); return; }
        if (GameKeys.Down(GameAction.Interact)) Close();
    }

    void OnDestroy() { if (_instance == this) _instance = null; }

    /// <summary>
    /// 종이 한 장 모양 (가로 940). inGame이면 아래에 닫는 키 안내, 아니면 자료 탭용 안내.
    /// 높이는 내용에 맞춰 늘어난다 (ContentSizeFitter).
    /// </summary>
    public static RectTransform BuildCard(Transform parent, int index, bool inGame)
    {
        var n = MonsterNotes.All[Mathf.Clamp(index, 0, MonsterNotes.Total - 1)];
        var paper = UiKit.NewImage(parent, "Note Card", Paper);
        var r = paper.rectTransform;
        r.sizeDelta = new Vector2(940, 0);
        var v = paper.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(64, 64, 52, 44); v.spacing = 10;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        paper.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 위쪽 테이프 (꾸밈)
        var tape = UiKit.NewImage(paper.transform, "Tape", new Color(0.78f, 0.74f, 0.55f, 0.85f));
        tape.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        tape.rectTransform.anchorMin = tape.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        tape.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tape.rectTransform.sizeDelta = new Vector2(170, 34);
        tape.rectTransform.anchoredPosition = Vector2.zero;
        tape.rectTransform.localRotation = Quaternion.Euler(0, 0, -3f);

        Line(paper.transform, "연구원 메모 · 생명체 관찰 기록 " + (index + 1) + "/" + MonsterNotes.Total, 17, InkDim, 26, FontStyles.Normal);
        var title = Line(paper.transform, n.monster, 46, Ink, 60, FontStyles.Bold);
        title.characterSpacing = 4;
        Line(paper.transform, "<i>\"" + n.memo + "\"</i>", 20, InkDim, 0, FontStyles.Normal);
        Rule(paper.transform);
        Section(paper.transform, "특징", n.trait);
        Section(paper.transform, "우리를 찾는 방법", n.finds);
        Section(paper.transform, "대응법", n.counter);
        Rule(paper.transform);
        string foot = inGame
            ? "[" + GameKeys.Label(GameAction.Interact) + "] 또는 [ESC] 닫기  ·  모든 대원의 ESC 메뉴 '자료'에 들어갔습니다"
            : "5층에서 찾은 연구원 메모";
        Line(paper.transform, foot, 16, InkDim, 24, FontStyles.Normal).alignment = TextAlignmentOptions.Center;
        return r;
    }

    static TextMeshProUGUI Line(Transform parent, string text, float size, Color color, float height, FontStyles style)
    {
        var t = UiKit.NewText(parent, text, size, color, TextAlignmentOptions.Left);
        t.fontStyle = style;
        var le = t.gameObject.AddComponent<LayoutElement>();
        if (height > 0) le.preferredHeight = height;
        return t;
    }

    static void Section(Transform parent, string label, string body)
    {
        var l = Line(parent, label, 18, Stamp, 26, FontStyles.Bold);
        l.characterSpacing = 2;
        Line(parent, body, 25, Ink, 0, FontStyles.Normal).lineSpacing = 6;
    }

    static void Rule(Transform parent)
    {
        var line = UiKit.NewImage(parent, "Rule", new Color(0f, 0f, 0f, 0.18f));
        var le = line.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 2; le.minHeight = 2;
    }
}
