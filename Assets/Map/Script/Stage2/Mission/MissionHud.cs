using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using VoidLast.Player;

/// <summary>
/// 층 임무 화면 표시 (실행 중 코드로 만든다) — "시안 C · 최소 표시" 스타일(HudStyle).
/// 왼쪽 위: 층 이름 · 지금 할 일(크게) · 보조 안내 · 끝낸 일(한 줄로 흐리게). 상자 없이 글자만.
/// 가운데 아래 상호작용 안내(키 동그라미가 차오름), 위쪽 알림, 가운데 배너, 읽을거리 창. 1~5층 공통.
/// </summary>
public sealed class MissionHud
{
    public static readonly Color Green = new Color(0.25f, 1f, 0.45f), Amber = new Color(1f, 0.62f, 0.12f), Red = new Color(1f, 0.18f, 0.12f), Cyan = new Color(0.3f, 0.85f, 1f);

    /// <summary>다른 화면 요소(지도 등)를 붙일 캔버스</summary>
    public Transform Root { get; }

    readonly TMP_FontAsset _font;
    readonly TMP_Text _title, _objectives, _toast, _bannerTitle, _bannerSub, _note;
    readonly Image _notePanel;
    readonly CanvasGroup _bannerGroup, _toastGroup;
    readonly HudPrompt _prompt;
    readonly StringBuilder _lines = new StringBuilder();
    readonly List<string> _done = new List<string>();
    int _lineCount, _undone;
    string _lastObjectives;
    float _toastUntil, _bannerUntil, _noteUntil;
    // 동료 무전 대사 (2층 F2MissionGuidance와 같은 모양). 4·3·1층이 Radio로 띄운다
    const float RadioSeconds = 10f;
    Image _radioCard, _backing;
    TMP_Text _radioText;
    int _radioStep = -1;
    float _radioLeft;

    public MissionHud(Transform parent, TMP_FontAsset font, string title)
    {
        _font = font;
        var canvas = HudStyle.Canvas(parent, "Mission HUD", 35);
        Root = canvas.transform;

        // 목표 (왼쪽 위)
        BuildBacking();
        _title = Txt(Root, "Floor", title, 15, HudStyle.Dim, TextAlignmentOptions.TopLeft);
        _title.characterSpacing = 6;
        Anchor(_title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(HudStyle.Margin, -48), new Vector2(700, 24));
        _objectives = Txt(Root, "Objectives", "", 19, HudStyle.Soft, TextAlignmentOptions.TopLeft);
        _objectives.textWrappingMode = TextWrappingModes.Normal;
        _objectives.lineSpacing = 14f;
        Anchor(_objectives.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(HudStyle.Margin, -78), new Vector2(640, 400));

        // 상호작용 안내 (화면 가운데 아래)
        _prompt = new HudPrompt(Root, -100f, font);

        // 알림 (위쪽 가운데, 글자만)
        var toast = HudStyle.Group(Root, "Toast");
        Anchor(toast, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -190), new Vector2(1500, 40));
        _toastGroup = toast.gameObject.AddComponent<CanvasGroup>(); _toastGroup.alpha = 0;
        _toast = Txt(toast, "Text", "", 22, HudStyle.Ink, TextAlignmentOptions.Center);
        Stretch(_toast.rectTransform);

        // 클리어/실패 배너 (가운데)
        var banner = HudStyle.Group(Root, "Banner");
        Anchor(banner, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(1920, 160));
        _bannerGroup = banner.gameObject.AddComponent<CanvasGroup>(); _bannerGroup.alpha = 0;
        _bannerTitle = Txt(banner, "Title", "", 56, HudStyle.Ink, TextAlignmentOptions.Center);
        _bannerTitle.characterSpacing = 14;
        Anchor(_bannerTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(1600, 80));
        _bannerSub = Txt(banner, "Sub", "", 22, HudStyle.Soft, TextAlignmentOptions.Center);
        Anchor(_bannerSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -36), new Vector2(1600, 36));

        // 읽을거리 (기록, 상태 보고 등): 긴 글이라 옅은 어두운 판 위에
        _notePanel = Img(Root, "Note", new Color(0f, 0f, 0f, 0.62f));
        Anchor(_notePanel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 150), new Vector2(860, 320));
        var line = Img(_notePanel.transform, "Line", new Color(HudStyle.Ink.r, HudStyle.Ink.g, HudStyle.Ink.b, 0.35f));
        Anchor(line.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(860, 1));
        _note = Txt(_notePanel.transform, "Text", "", 20, HudStyle.Soft, TextAlignmentOptions.TopLeft);
        _note.textWrappingMode = TextWrappingModes.Normal;
        _note.lineSpacing = 8f;
        Stretch(_note.rectTransform); _note.rectTransform.offsetMin = new Vector2(36, 26); _note.rectTransform.offsetMax = new Vector2(-36, -28);
        var close = Txt(_notePanel.transform, "Close Hint", "[ESC] 닫기", 14, HudStyle.Dim, TextAlignmentOptions.BottomRight);
        Anchor(close.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-20, 10), new Vector2(200, 22));
        _notePanel.gameObject.SetActive(false);
    }

    /// <summary>읽을거리 창(2층 기록·3층 함교 상태)이 떠 있는지. 떠 있으면 ESC는 이 창을 닫는 데 쓴다 (PauseMenu가 봄)</summary>
    public static bool NoteOpen => _openNote != null && _openNote.gameObject.activeInHierarchy;   // 씬이 바뀌어 창이 사라지면 저절로 false
    static Image _openNote;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { _openNote = null; }

    // ------------------------------------------------------------------ 동료 무전 대사
    /// <summary>지금 단계의 무전 대사. 단계 번호가 바뀔 때만 새로 띄우고, 놓치면 J로 다시 본다. step이 음수면 치운다</summary>
    public void Radio(int step, string line)
    {
        if (step == _radioStep) return;
        _radioStep = step;
        if (step < 0 || string.IsNullOrEmpty(line)) { _radioLeft = 0f; return; }
        if (_radioCard == null) BuildRadio();
        _radioText.text = "<color=#F3F1EC><b>대원 · 무전</b></color>  <size=14><color=#E9E6DF80>J · 다시 보기</color></size>\n" + line;
        _radioCard.rectTransform.sizeDelta = new Vector2(470, Mathf.Min(220f, _radioText.GetPreferredValues(_radioText.text, 430, 0).y + 30f));   // 글 길이에 맞춘 높이
        _radioLeft = RadioSeconds;
    }

    void BuildRadio()
    {
        _radioCard = Img(Root, "Radio Card", new Color(0f, 0f, 0f, 0.5f));
        // 온라인 음성 표시와 위쪽 알림 글자(높이 190~230)보다 아래
        Anchor(_radioCard.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-HudStyle.Margin, -244), new Vector2(470, 176));
        var edge = Img(_radioCard.transform, "Edge", new Color(HudStyle.Ink.r, HudStyle.Ink.g, HudStyle.Ink.b, 0.45f));
        edge.rectTransform.anchorMin = Vector2.zero; edge.rectTransform.anchorMax = new Vector2(0, 1); edge.rectTransform.pivot = new Vector2(0, 0.5f);
        edge.rectTransform.anchoredPosition = Vector2.zero; edge.rectTransform.sizeDelta = new Vector2(2, 0);
        _radioText = Txt(_radioCard.transform, "Dialogue", "", 19, HudStyle.Soft, TextAlignmentOptions.TopLeft);
        Stretch(_radioText.rectTransform);
        _radioText.rectTransform.offsetMin = new Vector2(20, 14); _radioText.rectTransform.offsetMax = new Vector2(-20, -14);
        _radioText.textWrappingMode = TextWrappingModes.Normal;
        _radioText.overflowMode = TextOverflowModes.Ellipsis;
    }

    void TickRadio()
    {
        if (_radioCard == null) return;
        bool visible = !LoadingScreen.IsShowing && !FpsInput.Blocked;   // 못 보는 동안에는 시간이 줄지 않는다
        if (visible)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.jKey.wasPressedThisFrame && _radioStep >= 0) _radioLeft = RadioSeconds;
        }
        bool show = visible && _radioLeft > 0f;
        if (_radioCard.gameObject.activeSelf != show) _radioCard.gameObject.SetActive(show);
        if (show) _radioLeft -= Time.unscaledDeltaTime;
    }

    /// <summary>목표 글자 뒤에 오른쪽으로 옅어지는 어두운 바탕을 깐다. 밝은 천장 등이 글자와 겹쳐 안 읽히던 것 (2026-12-24)</summary>
    void BuildBacking()
    {
        var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        for (int x = 0; x < 64; x++) tex.SetPixel(x, 0, new Color(1, 1, 1, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(38f, 63f, x))));
        tex.Apply();
        _backing = HudStyle.Img(Root, "Objectives Backing", new Color(0f, 0f, 0f, 0.87f), Sprite.Create(tex, new Rect(0, 0, 64, 1), new Vector2(0.5f, 0.5f)));
        _backing.transform.SetAsFirstSibling();
        Anchor(_backing.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -34), new Vector2(860, 120));
    }

    // ------------------------------------------------------------------ 목표 목록 (매 프레임: Begin → Line… → End)
    public void BeginObjectives() { _lines.Clear(); _done.Clear(); _lineCount = 0; _undone = 0; }

    /// <summary>체크 표시가 있는 목표 한 줄. 끝낸 일은 맨 아래 "완료 — …" 한 줄로 모이고, 처음 나오는 남은 일이 가장 크게 보인다.</summary>
    public void Line(bool done, string label)
    {
        if (done) { _done.Add(label); return; }
        Append(_undone == 0 ? "<size=24><color=#F3F1EC>" + label + "</color></size>" : "<size=19>" + label + "</size>");
        _undone++;
    }

    /// <summary>꾸밈 없이 그대로 넣는 한 줄 (안내, 다음 행동 등) — 작게</summary>
    public void Raw(string richText)
    {
        Append("<size=15><color=#E9E6DFB0>" + richText + "</color></size>");
    }

    void Append(string s)
    {
        if (_lineCount > 0) _lines.Append('\n');
        _lines.Append(s);
        _lineCount++;
    }

    public void EndObjectives()
    {
        if (_done.Count > 0)
        {
            if (_lineCount > 0) _lines.Append('\n');
            _lines.Append("<size=14><color=" + HudStyle.DimHex + ">완료 — ").Append(string.Join(" · ", _done)).Append("</color></size>");
        }
        string text = _lines.ToString();
        if (text != _lastObjectives)
        {
            _lastObjectives = text; _objectives.text = text;
            if (_backing != null) _backing.rectTransform.sizeDelta = new Vector2(860, 44 + _objectives.GetPreferredValues(text, 640, 0).y + 22);
        }
    }

    // ------------------------------------------------------------------ 안내 / 알림
    /// <summary>화면 가운데 아래 안내. progress가 0보다 크면 키 동그라미 둘레가 차오른다</summary>
    public void SetPrompt(string text, float progress) => _prompt.Set(text, progress);

    public void Toast(string message) { _toast.text = message; _toastUntil = Time.unscaledTime + 6f; }

    /// <summary>알림 글자 자리를 옮긴다 (예: 5층처럼 왼쪽 목표가 길어 위쪽 가운데와 겹치는 층)</summary>
    public void PlaceToast(Vector2 anchor, Vector2 position, float width)
    {
        var r = (RectTransform)_toastGroup.transform;
        Anchor(r, anchor, new Vector2(0.5f, anchor.y), position, new Vector2(width, r.sizeDelta.y));
    }

    /// <summary>가운데 큰 글자. 빨강(실패·위험)이 아니면 기본 흰색으로 보여 준다.</summary>
    public void Banner(string title, string sub, Color color)
    {
        bool danger = color.r > 0.8f && color.g < 0.4f;
        _bannerTitle.text = title; _bannerTitle.color = danger ? HudStyle.Danger : HudStyle.Ink; _bannerSub.text = sub;
        _bannerUntil = Time.unscaledTime + 7f;
    }

    public void ShowNote(string text, float seconds = 12f)
    {
        _note.text = text;
        _notePanel.gameObject.SetActive(true);
        _noteUntil = Time.unscaledTime + seconds;
        _openNote = _notePanel;
    }

    public void CloseNote()
    {
        if (_notePanel.gameObject.activeSelf) _notePanel.gameObject.SetActive(false);
        if (_openNote == _notePanel) _openNote = null;
    }

    /// <summary>매 프레임: 알림·배너가 서서히 나타났다 사라지게</summary>
    public void Tick()
    {
        TickRadio();
        float t = Time.unscaledTime;
        _toastGroup.alpha = Mathf.MoveTowards(_toastGroup.alpha, t < _toastUntil ? 1 : 0, Time.unscaledDeltaTime * 3f);
        _bannerGroup.alpha = Mathf.MoveTowards(_bannerGroup.alpha, t < _bannerUntil ? 1 : 0, Time.unscaledDeltaTime * 1.5f);
        if (_notePanel.gameObject.activeSelf)
        {
            // ESC로 바로 닫기 (2026-12-07). 같은 ESC로 일시정지 메뉴가 열리지 않게 PauseMenu에 알린다.
            var kb = Keyboard.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame && PauseMenu.EscUsedFrame != Time.frameCount
                       && !PauseMenu.IsOpen && !SettingsWindow.IsOpen && !GameKeys.Listening;
            if (esc) PauseMenu.EscUsedFrame = Time.frameCount;
            if (esc || t > _noteUntil) CloseNote();
        }
    }

    // ------------------------------------------------------------------ 만들기 도우미
    public Image Img(Transform parent, string name, Color c) => HudStyle.Img(parent, name, c);

    public TMP_Text Txt(Transform parent, string name, string text, float size, Color c, TextAlignmentOptions align)
        => HudStyle.Text(parent, name, text, size, c, align, _font);

    public static void Anchor(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size) => HudStyle.Place(r, anchor, pivot, pos, size);

    public static void Stretch(RectTransform r) => HudStyle.Stretch(r);
}
