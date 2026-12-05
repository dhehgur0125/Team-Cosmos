using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 설정 창 (Start 화면의 Setting, 게임 중 ESC 메뉴의 설정).
/// 위쪽 탭 Sound | Key | Graphic 중 누른 탭의 설정만 보인다. 바꾸면 바로 적용·저장된다.
///  - Sound: 전체·배경음·효과음·음성 채팅·마이크 (GameSettings → GameAudio)
///  - Key: 마우스 감도 + 기능별 키 (GameKeys). 키 버튼을 누르고 새 키를 누르면 바뀐다(ESC 취소). 겹치면 서로 바뀐다.
///  - Graphic: 화면 모드·화면 비율 (DisplaySettings) + 그래픽 품질 자동 / 낮음 / 높음 (GraphicsQuality)
/// ESC: 키 입력 대기 중이면 취소, 아니면 창 닫기.
/// </summary>
public sealed class SettingsWindow : MonoBehaviour
{
    public enum Tab { Sound, Key, Graphic, Game }

    public static bool IsOpen => _open != null;
    /// <summary>이 프레임에 설정 창이 ESC를 썼다 (다른 메뉴가 같은 ESC로 또 반응하지 않게)</summary>
    public static int EscUsedFrame = -1;
    static SettingsWindow _open;

    Action _onClosed;
    Tab _tab;
    RectTransform _content;
    readonly Button[] _tabButtons = new Button[4];
    TextMeshProUGUI _message;
    float _messageUntil;

    // Sound 탭: 마이크 시험 (음성 어그로)
    TextMeshProUGUI _micTest;
    float _micMeter, _nextMicTest;

    // 키 탭
    GameAction? _listening;
    readonly Dictionary<GameAction, TextMeshProUGUI> _keyLabels = new Dictionary<GameAction, TextMeshProUGUI>();
    readonly Dictionary<GameAction, Button> _keyButtons = new Dictionary<GameAction, Button>();

    /// <summary>parent(캔버스) 위에 설정 창을 연다. 닫히면 onClosed.</summary>
    public static SettingsWindow Open(RectTransform parent, Action onClosed, Tab tab = Tab.Sound)
    {
        if (_open != null) return _open;
        UiKit.EnsureEventSystem();
        var backdrop = UiKit.NewImage(parent, "Settings Window", UiKit.Backdrop);
        backdrop.rectTransform.Fill();
        var w = backdrop.gameObject.AddComponent<SettingsWindow>();
        w._onClosed = onClosed;
        w.Build(tab);
        _open = w;
        return w;
    }

    public void Close()
    {
        if (_listening != null) StopListening();
        GameSettings.Save();
        if (_open == this) _open = null;
        Destroy(gameObject);
        _onClosed?.Invoke();
    }

    void OnDestroy()
    {
        if (_open == this) _open = null;
        if (_listening != null) GameKeys.Listening = false;
    }

    // ------------------------------------------------------------------ 틀
    void Build(Tab tab)
    {
        var window = UiKit.NewImage(transform, "Window", UiKit.Window);
        window.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 780));
        window.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var accent = UiKit.NewImage(window.transform, "Accent", LobbyStyle.Accent);
        accent.rectTransform.anchorMin = new Vector2(0, 1); accent.rectTransform.anchorMax = new Vector2(1, 1);
        accent.rectTransform.pivot = new Vector2(0.5f, 1); accent.rectTransform.sizeDelta = new Vector2(0, 4);

        var title = UiKit.NewText(window.transform, "설정", 40, LobbyStyle.Text);
        title.fontStyle = FontStyles.Bold;
        title.rectTransform.Place(new Vector2(0, 1), new Vector2(48, -30), new Vector2(300, 56));

        var close = UiKit.NewButton(window.transform, "X", 28, Close);
        ((RectTransform)close.transform).Place(new Vector2(1, 1), new Vector2(-28, -28), new Vector2(60, 60));

        // 탭 버튼
        var tabs = UiKit.NewRect(window.transform, "Tabs");
        tabs.anchorMin = new Vector2(0, 1); tabs.anchorMax = new Vector2(1, 1); tabs.pivot = new Vector2(0.5f, 1);
        tabs.offsetMin = new Vector2(48, -166); tabs.offsetMax = new Vector2(-48, -104);
        var layout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 12; layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        string[] names = { "Sound", "Key", "Graphic", "Game" };
        for (int i = 0; i < 4; i++)
        {
            var t = (Tab)i;
            _tabButtons[i] = UiKit.NewButton(tabs, names[i], 26, () => ShowTab(t));
        }
        var line = UiKit.NewImage(window.transform, "Line", UiKit.Line);
        line.rectTransform.anchorMin = new Vector2(0, 1); line.rectTransform.anchorMax = new Vector2(1, 1);
        line.rectTransform.pivot = new Vector2(0.5f, 1);
        line.rectTransform.offsetMin = new Vector2(48, -184); line.rectTransform.offsetMax = new Vector2(-48, -182);

        _content = UiKit.NewRect(window.transform, "Content").Fill(48, 112, 48, 204);

        // 아래: 안내 문구 · 기본값으로 · 닫기
        _message = UiKit.NewText(window.transform, "", 20, LobbyStyle.TextDim);
        _message.rectTransform.anchorMin = new Vector2(0, 0); _message.rectTransform.anchorMax = new Vector2(1, 0);
        _message.rectTransform.pivot = new Vector2(0.5f, 0);
        _message.rectTransform.offsetMin = new Vector2(48, 36); _message.rectTransform.offsetMax = new Vector2(-480, 92);
        _message.alignment = TextAlignmentOptions.MidlineLeft;

        var reset = UiKit.NewButton(window.transform, "기본값으로", 24, ResetTab);
        ((RectTransform)reset.transform).Place(new Vector2(1, 0), new Vector2(-260, 36), new Vector2(200, 60));
        var done = UiKit.NewButton(window.transform, "닫기", 24, Close);
        UiKit.SetColor(done, LobbyStyle.Accent);
        ((RectTransform)done.transform).Place(new Vector2(1, 0), new Vector2(-48, 36), new Vector2(200, 60));

        ShowTab(tab);
    }

    void ShowTab(Tab tab)
    {
        if (_listening != null) StopListening();
        _tab = tab;
        for (int i = 0; i < 4; i++) UiKit.SetColor(_tabButtons[i], i == (int)tab ? LobbyStyle.Accent : LobbyStyle.ButtonDark);
        for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);
        _keyLabels.Clear(); _keyButtons.Clear();
        _micTest = null;
        SetMessage("");
        if (tab == Tab.Sound) BuildSound();
        else if (tab == Tab.Key) BuildKeys();
        else if (tab == Tab.Game) BuildGame();
        else BuildGraphic();
    }

    void ResetTab()
    {
        if (_tab == Tab.Sound) GameSettings.ResetSound();
        else if (_tab == Tab.Key) { GameKeys.ResetAll(); GameSettings.ResetSensitivity(); }
        else if (_tab == Tab.Game) { if (VoidLast.Monster.AdaptiveChaseDirector.Authority) { GameSettings.LearningAI = true; GameSettings.AdaptiveDifficulty = true; GameSettings.DemoStartFloor2 = false; } }
        else { GraphicsQuality.SetMode(GraphicsQuality.Mode.Auto); DisplaySettings.ResetAll(); }
        ShowTab(_tab);
        SetMessage("이 탭의 설정을 처음 값으로 되돌렸습니다.", 3f);
    }

    void SetMessage(string text, float seconds = 0f)
    {
        if (_message == null) return;
        _message.text = text;
        _messageUntil = seconds > 0 ? Time.unscaledTime + seconds : float.MaxValue;
    }

    // ------------------------------------------------------------------ Sound
    void BuildSound()
    {
        var list = VerticalList(_content, 4);   // 마이크 시험 두 줄까지 7줄이 창(464px)에 들어가도록
        foreach (GameSettings.Volume v in Enum.GetValues(typeof(GameSettings.Volume)))
        {
            var vol = v;
            SliderRow(list, GameSettings.VolumeName(v), GameSettings.VolumeHint(v), 0, 100,
                Mathf.Round(GameSettings.GetVolume(v) * 100f), true,
                value => GameSettings.SetVolume(vol, value / 100f), value => Mathf.RoundToInt(value).ToString());
        }

        // 마이크 시험: 내 목소리가 작게·보통·크게 중 어디로 잡히는지 보고 감도를 맞춘다 (몬스터가 듣는 거리와 같은 기준)
        SliderRow(list, "마이크 감도 (몬스터)", "목소리가 몬스터에게 얼마나 크게 잡힐지. 보통 목소리가 '보통'이 되게 맞추십시오",
            GameSettings.MinMicSensitivity, GameSettings.MaxMicSensitivity, GameSettings.MicSensitivity, false,
            value => GameSettings.MicSensitivity = value, value => value.ToString("0.0") + "x");
        var row = UiKit.NewRect(list, "Mic Test");
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 56;
        _micTest = UiKit.NewText(row, "", 22, LobbyStyle.Text);
        _micTest.alignment = TextAlignmentOptions.MidlineLeft;
        _micTest.rectTransform.Fill();
        _micMeter = 0f;
        UpdateMicTest();
    }

    /// <summary>Sound 탭이 열려 있는 동안 내 마이크 크기와 단계를 보여 준다 (음성 채팅에 연결돼 있어야 잴 수 있음)</summary>
    void UpdateMicTest()
    {
        if (_micTest == null || Time.unscaledTime < _nextMicTest) return;
        _nextMicTest = Time.unscaledTime + 0.1f;
        var voice = VoiceChatService.Exists ? VoiceChatService.Instance : null;
        string channel = null;
        if (voice != null)
        {
            if (voice.IsInChannel(voice.NearChannel)) channel = voice.NearChannel;
            else if (voice.IsInChannel(voice.LobbyChannel)) channel = voice.LobbyChannel;
        }
        if (channel == null)
        {
            _micTest.text = "마이크 시험\n<size=17><color=#8A949E>대기실이나 게임 안에서 음성 채팅에 연결되면 여기서 내 목소리 크기를 볼 수 있습니다</color></size>";
            return;
        }
        if (voice.MicMuted)
        {
            _micTest.text = "마이크 시험\n<size=17><color=#FCA5A5>마이크가 꺼져 있습니다 (" + GameKeys.Label(GameAction.MicMute) + ")</color></size>";
            return;
        }
        float energy = voice.SelfEnergy(channel) * GameSettings.MicSensitivity;
        bool speaking = voice.IsSpeaking(channel, voice.MyPlayerId);
        _micMeter = Mathf.Max(energy, _micMeter - 0.08f);
        var level = speaking ? VoidLast.Monster.VoiceNoise.Classify(energy) : VoidLast.Monster.VoiceNoise.Level.None;
        if (speaking && level == VoidLast.Monster.VoiceNoise.Level.None) level = VoidLast.Monster.VoiceNoise.Level.Quiet;
        var b = GameBalance.Current;
        int segs = 20, lit = Mathf.RoundToInt(Mathf.Clamp01(_micMeter) * segs);
        int normalAt = Mathf.RoundToInt(b.voiceNormalLevel * segs), loudAt = Mathf.RoundToInt(b.voiceLoudLevel * segs);
        var bar = new System.Text.StringBuilder();
        for (int i = 0; i < segs; i++)
        {
            string color = i >= loudAt ? "#F87171" : i >= normalAt ? "#FCD34D" : "#6EE7B7";
            bar.Append(i < lit ? "<color=" + color + ">|</color>" : "<color=#3A424C>|</color>");
        }
        string now = level == VoidLast.Monster.VoiceNoise.Level.None ? "<color=#8A949E>말하지 않음</color>"
            : "<color=#FCD34D>" + VoidLast.Monster.VoiceNoise.NameOf(level) + "</color> · 몬스터에게 " + VoidLast.Monster.VoiceNoise.RadiusOf(level, false).ToString("0") + "m까지 들림";
        _micTest.text = "마이크 시험  " + now + "\n<size=17><mspace=0.5em>" + bar + "</mspace>  <color=#8A949E>초록 작게 · 노랑 보통 · 빨강 크게</color></size>";
    }

    // ------------------------------------------------------------------ Key
    void BuildKeys()
    {
        var top = UiKit.NewRect(_content, "Sensitivity");
        top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1); top.pivot = new Vector2(0.5f, 1);
        top.offsetMin = new Vector2(0, -64); top.offsetMax = Vector2.zero;
        var sens = SliderRow(top, "마우스 감도", "시점 돌리는 빠르기 (기본 1.00)", GameSettings.MinSensitivity, GameSettings.MaxSensitivity,
            GameSettings.MouseSensitivity, false,
            value => GameSettings.MouseSensitivity = Mathf.Round(value * 20f) / 20f, value => (Mathf.Round(value * 20f) / 20f).ToString("0.00"));
        ((RectTransform)sens.transform.parent).Fill();

        var grid = UiKit.NewRect(_content, "Keys").Fill(0, 0, 0, 84);
        var columns = grid.gameObject.AddComponent<HorizontalLayoutGroup>();
        columns.spacing = 40; columns.childControlWidth = columns.childControlHeight = true;
        columns.childForceExpandWidth = columns.childForceExpandHeight = true;
        var left = VerticalList(UiKit.NewRect(grid, "Left"), 6, false);
        var right = VerticalList(UiKit.NewRect(grid, "Right"), 6, false);
        int half = (GameKeys.All.Length + 1) / 2;
        for (int i = 0; i < GameKeys.All.Length; i++) KeyRow(i < half ? left : right, GameKeys.All[i]);
        SetMessage("키 버튼을 누른 뒤 바꿀 키를 누르십시오. 마우스 버튼·1~4·ESC는 바꿀 수 없습니다.");
    }

    void KeyRow(RectTransform parent, GameAction action)
    {
        var row = UiKit.NewRect(parent, action.ToString());
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
        var name = UiKit.NewText(row, GameKeys.ActionName(action), 22, LobbyStyle.Text);
        name.alignment = TextAlignmentOptions.MidlineLeft;
        name.rectTransform.Fill(0, 0, 200, 0);
        var button = UiKit.NewButton(row, GameKeys.Label(action), 22, () => StartListening(action), out var label);
        var br = (RectTransform)button.transform;
        br.anchorMin = new Vector2(1, 0); br.anchorMax = new Vector2(1, 1); br.pivot = new Vector2(1, 0.5f);
        br.sizeDelta = new Vector2(190, 0); br.anchoredPosition = Vector2.zero;
        _keyLabels[action] = label; _keyButtons[action] = button;
    }

    void StartListening(GameAction action)
    {
        if (_listening != null) StopListening();
        _listening = action;
        GameKeys.Listening = true;
        _keyLabels[action].text = "<color=#E0443A>키를 누르십시오</color>";
        UiKit.SetColor(_keyButtons[action], LobbyStyle.AccentDark);
        SetMessage($"'{GameKeys.ActionName(action)}'에 쓸 키를 누르십시오. ESC = 취소");
    }

    void StopListening()
    {
        if (_listening is GameAction a && _keyButtons.TryGetValue(a, out var b)) UiKit.SetColor(b, LobbyStyle.ButtonDark);
        _listening = null;
        GameKeys.Listening = false;
        RefreshKeyLabels();
    }

    void RefreshKeyLabels()
    {
        foreach (var pair in _keyLabels) pair.Value.text = GameKeys.Label(pair.Key);
    }

    void Update()
    {
        if (_message != null && Time.unscaledTime > _messageUntil) SetMessage("");
        if (_tab == Tab.Sound) UpdateMicTest();
        var kb = Keyboard.current;
        if (kb == null) return;

        if (_listening is GameAction action)
        {
            Key pressed = GameKeys.PressedThisFrame();
            if (pressed == Key.None) return;
            if (pressed == Key.Escape) { EscUsedFrame = Time.frameCount; StopListening(); SetMessage("취소했습니다.", 2f); return; }
            if (!GameKeys.IsAllowed(pressed)) { SetMessage($"'{GameKeys.KeyName(pressed)}' 키는 쓸 수 없습니다. 다른 키를 누르십시오.", 3f); return; }
            var swapped = GameKeys.Set(action, pressed);
            StopListening();
            SetMessage(swapped is GameAction other
                ? $"'{GameKeys.ActionName(other)}'이(가) 쓰던 키라서 두 기능의 키를 서로 바꿨습니다."
                : $"'{GameKeys.ActionName(action)}' = {GameKeys.KeyName(pressed)}", 4f);
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame && EscUsedFrame != Time.frameCount)
        {
            EscUsedFrame = Time.frameCount;
            Close();
        }
    }

    void BuildGame()
    {
        var list = VerticalList(_content, 18);
        bool authority = VoidLast.Monster.AdaptiveChaseDirector.Authority;
        var snap = authority ? null : VoidLast.Monster.AdaptiveChaseDirector.CurrentSnapshot();
        bool learning = snap != null ? snap.enabled : GameSettings.LearningAI, adaptive = snap != null ? snap.adaptive : GameSettings.AdaptiveDifficulty;
        ChoiceRow(list, "몬스터 AI", "온라인에서는 방장 설정이 적용됩니다", new[] { "학습 AI", "학습만", "고정 AI" }, !learning ? 2 : adaptive ? 0 : 1, i =>
        {
            if (!VoidLast.Monster.AdaptiveChaseDirector.Authority) { SetMessage("방장만 AI 방식을 바꿀 수 있습니다.", 3f); return; }
            GameSettings.LearningAI = i != 2; GameSettings.AdaptiveDifficulty = i == 0; ShowTab(Tab.Game);
            SetMessage(i == 0 ? "학습 AI: 전술 학습과 난이도 조절을 켰습니다." : i == 1 ? "학습만: 전술은 배우고, 난이도는 층 시작값 그대로입니다." : "고정 AI: 전술 학습과 난이도 적응을 껐습니다.", 3f);
        });
        ChoiceRow(list, "게임 시작 층", "다음 게임부터 적용 · 방장이 선택", new[] { "5층부터", "2층 시연" }, GameSettings.DemoStartFloor2 ? 1 : 0, i =>
        {
            if (!VoidLast.Monster.AdaptiveChaseDirector.Authority) { SetMessage("방장이 시작 층을 정합니다.", 3f); return; }
            GameSettings.DemoStartFloor2 = i == 1; ShowTab(Tab.Game);
        });
        var info = UiKit.NewText(list, "<b>F8</b>  전술 점수·선택 횟수·최근 전술 화면 열기/닫기\n\n학습은 한 판 안에서만 이어집니다. 새 게임은 처음부터 시작합니다.\n고정 AI에서는 전술을 바꾸지 않습니다. 몬스터 종류별 시각·청각 특성은 유지됩니다.", 22, LobbyStyle.TextDim);
        info.gameObject.AddComponent<LayoutElement>().preferredHeight = 220;
    }

    // ------------------------------------------------------------------ Graphic
    void BuildGraphic()
    {
        var list = VerticalList(_content, 16);

        ChoiceRow(list, "화면 모드", "전체 화면 / 창", DisplaySettings.ModeLabels, (int)DisplaySettings.CurrentMode, i =>
        {
            DisplaySettings.SetMode((DisplaySettings.Mode)i);
            ShowTab(Tab.Graphic);
            SetMessage(DisplayChangedMessage(), 4f);
        });
        ChoiceRow(list, "화면 비율", "자동 = 모니터 비율", DisplaySettings.AspectLabels, (int)DisplaySettings.CurrentAspect, i =>
        {
            DisplaySettings.SetAspect((DisplaySettings.Aspect)i);
            ShowTab(Tab.Graphic);
            SetMessage(DisplayChangedMessage(), 4f);
        });

        var modes = new[] { GraphicsQuality.Mode.Auto, GraphicsQuality.Mode.Low, GraphicsQuality.Mode.High };
        string[] labels = { "자동", "낮음", "높음" };
        ChoiceRow(list, "그래픽 품질", "자동 = 컴퓨터 사양에 맞춰", labels, System.Array.IndexOf(modes, GraphicsQuality.Current), i =>
        {
            GraphicsQuality.SetMode(modes[i]);
            ShowTab(Tab.Graphic);
            SetMessage("그래픽: " + GraphicsQuality.DisplayName + (modes[i] == GraphicsQuality.Mode.Auto ? " (자동)" : "") + " 로 바꿨습니다.", 3f);
        });

        string now = "지금: <b>" + DisplaySettings.Describe() + "</b>  ·  그래픽 <b>" + GraphicsQuality.DisplayName + "</b>"
            + (GraphicsQuality.IsAuto ? "  <color=#8A949E>(자동으로 골라짐)</color>" : "");
        var info = UiKit.NewText(list, now, 22, LobbyStyle.Text);
        info.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;

        var desc = UiKit.NewText(list,
            "<b>화면</b>  모니터와 다른 비율을 고르면 전체 화면에서 양옆(또는 위아래)에 검은 띠가 생깁니다. 창 모드는 창 크기를 끌어서 바꿀 수 있습니다.\n" +
            "<b>낮음</b>  텍스처 절반, 80% 해상도로 그린 뒤 키움, 그림자·화면 효과를 줄여 가볍게 돌아갑니다 (노트북·내장 그래픽).  <b>높음</b>  원래 화질.\n" +
            "<color=#8A949E>자동 품질은 이 컴퓨터에서 " + (GraphicsQuality.AutoPrefersLow() ? "낮음" : "높음") + " · 그래픽 카드: " + SystemInfo.graphicsDeviceName + " · " + SystemInfo.graphicsMemorySize + "MB</color>",
            19, LobbyStyle.TextDim);
        desc.lineSpacing = 12;
        desc.gameObject.AddComponent<LayoutElement>().preferredHeight = 150;
    }

    static string DisplayChangedMessage()
        => "화면: " + DisplaySettings.Describe() + (DisplaySettings.CanApply ? " 로 바꿨습니다." : " — 에디터에서는 저장만 되고 빌드에서 적용됩니다.");

    /// <summary>[이름 + 설명] [선택 버튼 여러 개] 한 줄. 고른 버튼만 강조색</summary>
    static void ChoiceRow(RectTransform parent, string name, string hint, string[] labels, int selected, Action<int> onPick)
    {
        var row = UiKit.NewRect(parent, name);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 64;
        var label = UiKit.NewText(row, name + "\n<size=17><color=#8A949E>" + hint + "</color></size>", 24, LobbyStyle.Text);
        label.alignment = TextAlignmentOptions.MidlineLeft; label.lineSpacing = -10;
        label.rectTransform.anchorMin = new Vector2(0, 0); label.rectTransform.anchorMax = new Vector2(0, 1);
        label.rectTransform.pivot = new Vector2(0, 0.5f); label.rectTransform.sizeDelta = new Vector2(300, 0);
        label.rectTransform.anchoredPosition = Vector2.zero;

        var buttons = UiKit.NewRect(row, "Choices").Fill(330, 4, 0, 4);
        var layout = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 10; layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var b = UiKit.NewButton(buttons, labels[i], 22, () => onPick(index));
            UiKit.SetColor(b, i == selected ? LobbyStyle.Accent : LobbyStyle.ButtonDark);
        }
    }

    // ------------------------------------------------------------------ 공통 줄
    static RectTransform VerticalList(RectTransform parent, float spacing, bool fill = true)
    {
        if (fill) parent = UiKit.NewRect(parent, "List").Fill();
        var v = parent.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = spacing; v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        v.childAlignment = TextAnchor.UpperLeft;
        return parent;
    }

    /// <summary>[이름 + 설명] [막대] [숫자] 한 줄</summary>
    static Slider SliderRow(RectTransform parent, string name, string hint, float min, float max, float value, bool whole,
        Action<float> onChanged, Func<float, string> format)
    {
        var row = UiKit.NewRect(parent, name);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 64;
        var label = UiKit.NewText(row, name + "\n<size=17><color=#8A949E>" + hint + "</color></size>", 24, LobbyStyle.Text);
        label.alignment = TextAlignmentOptions.MidlineLeft; label.lineSpacing = -10;
        label.rectTransform.anchorMin = new Vector2(0, 0); label.rectTransform.anchorMax = new Vector2(0, 1);
        label.rectTransform.pivot = new Vector2(0, 0.5f); label.rectTransform.sizeDelta = new Vector2(300, 0);
        label.rectTransform.anchoredPosition = Vector2.zero;

        var number = UiKit.NewText(row, format(value), 24, LobbyStyle.Text, TextAlignmentOptions.MidlineRight);
        number.rectTransform.anchorMin = new Vector2(1, 0); number.rectTransform.anchorMax = new Vector2(1, 1);
        number.rectTransform.pivot = new Vector2(1, 0.5f); number.rectTransform.sizeDelta = new Vector2(90, 0);
        number.rectTransform.anchoredPosition = Vector2.zero;

        var slider = UiKit.NewSlider(row, min, max, value, whole, v => { onChanged(v); number.text = format(v); });
        ((RectTransform)slider.transform).Fill(330, 0, 120, 0);
        return slider;
    }
}
