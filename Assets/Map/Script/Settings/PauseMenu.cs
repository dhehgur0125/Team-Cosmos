using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// 게임 중 ESC 메뉴: 계속하기 / 설정 / 자료(몬스터 정보 종이, MonsterNotes) / 게임 종료(확인 창 → 대기실로, 프로그램은 끄지 않음 — ExitToRoom).
///  - 층 씬(대원이 있는 씬)에서만 열린다. Start·로비 씬, 로딩 화면 중에는 열리지 않는다.
///  - 열려 있는 동안 대원 조작(FpsInput)은 막히고 마우스 커서가 풀린다. 멀티플레이라 게임은 멈추지 않는다.
///  - 닫으면 열기 전에 커서가 잠겨 있었을 때만 다시 잠근다 (게임 오버 화면 등은 그대로).
/// 씬에 놓지 않고 게임 시작 때 자동으로 만들어진다 (씬이 바뀌어도 남음).
/// </summary>
[DefaultExecutionOrder(-400)]   // FpsInput(-300)보다 먼저: 여는 프레임의 ESC가 '커서 풀기'로 새지 않게
public sealed class PauseMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    /// <summary>이 프레임의 ESC를 메뉴가 썼다 (FpsInput이 같은 ESC로 커서를 풀지 않게)</summary>
    public static int EscUsedFrame = -1;
    static PauseMenu _instance;

    RectTransform _canvas;
    GameObject _panel, _confirm, _sub;   // _sub = 자료 목록·메모 한 장 (열려 있으면 ESC로 메뉴로 돌아감)
    bool _wasLocked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (_instance != null) return;
        var go = new GameObject("PauseMenu");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<PauseMenu>();
        SceneManager.sceneLoaded += (s, m) => { if (_instance != null && IsOpen) _instance.Close(false); };
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; _instance = null; }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
        // 설정 창이 열려 있거나 키 입력을 기다리는 중이면 ESC는 그쪽에서 쓴다
        if (GameKeys.Listening || SettingsWindow.IsOpen || SettingsWindow.EscUsedFrame == Time.frameCount) return;
        if (MonsterNoteView.IsOpen || EscUsedFrame == Time.frameCount) return;   // 정보 종이 읽기 화면이 ESC를 썼다
        if (!IsOpen && MissionHud.NoteOpen) return;   // 2층 기록·3층 함교 창: ESC는 창 닫기 (MissionHud.Tick)
        if (IsOpen)
        {
            EscUsedFrame = Time.frameCount;
            if (_sub != null) BackToMenu();
            else if (_confirm != null && _confirm.activeSelf) { _confirm.SetActive(false); _panel.SetActive(true); }
            else Close(true);
        }
        else if (CanOpen()) { EscUsedFrame = Time.frameCount; Open(); }
    }

    static bool CanOpen()
    {
        if (LoadingScreen.IsShowing || GameOverScreen.IsShowing) return false;   // 게임 오버·탈출 화면 중에는 이미 대기실로 가는 중
        // 층 이동 중: 방장이 이때 끝내면 씬 불러오기가 겹쳐 대기실 이동이 실패하고 방이 닫혀 버렸다
        if (FloorTransition.InCutscene) return false;
        string scene = SceneManager.GetActiveScene().name;
        if (scene == StartMenu.SceneName || scene == "Lobby") return false;
        return FindAnyObjectByType<VoidLast.Player.FpsInput>() != null;
    }

    void Open()
    {
        _wasLocked = Cursor.lockState == CursorLockMode.Locked;
        IsOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        UiKit.EnsureEventSystem();

        _canvas = UiKit.NewCanvas("Pause Menu", 985, transform);
        var dim = UiKit.NewImage(_canvas, "Dim", UiKit.Backdrop);
        dim.rectTransform.Fill();

        _panel = BuildPanel("Menu", 560, out var list);
        var title = UiKit.NewText(list, "메뉴", 40, LobbyStyle.Text, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        Size(title.rectTransform, 64);
        Size(UiKit.NewButton(list, "계속하기", 28, () => Close(true)).transform, 76);
        Size(UiKit.NewButton(list, "설정", 28, OpenSettings).transform, 76);
        Size(UiKit.NewButton(list, "자료  " + MonsterNotes.Count + "/" + MonsterNotes.Total, 28, OpenNotes).transform, 76);
        var exit = UiKit.NewButton(list, "게임 종료", 28, () => { _panel.SetActive(false); _confirm.SetActive(true); });
        Size(exit.transform, 76);
        var note = UiKit.NewText(list, "멀티플레이 중에는 메뉴를 열어도 게임이 멈추지 않습니다.", 19, LobbyStyle.TextDim, TextAlignmentOptions.Center);
        Size(note.rectTransform, 40);

        // 게임 종료 = 프로그램을 끄지 않고 대기실로 (참가자는 나중에 다시 참가할 수 있음)
        var nm = Unity.Netcode.NetworkManager.Singleton;
        bool online = Stage2NetworkBootstrap.IsOnline;
        bool host = online && nm.IsServer;
        _confirm = BuildPanel("Confirm Exit", 640, out var c);
        var q = UiKit.NewText(c, host || !online ? "게임을 끝내시겠습니까?" : "게임에서 나가시겠습니까?", 34, LobbyStyle.Text, TextAlignmentOptions.Center);
        q.fontStyle = FontStyles.Bold;
        Size(q.rectTransform, 60);
        string message = !online ? "대기실로 돌아갑니다."
            : host ? "방장이 게임을 끝내면 모든 대원이\n함께 대기실로 돌아갑니다."
            : "대기실로 이동합니다. 대기실에서 게임에\n다시 참가하거나 방에서 나갈 수 있습니다.\n가지고 있던 물건은 그 자리에 떨어집니다.";
        var warn = UiKit.NewText(c, message, 22, LobbyStyle.TextDim, TextAlignmentOptions.Center);
        Size(warn.rectTransform, online && !host ? 110 : 76);
        var quit = UiKit.NewButton(c, host || !online ? "끝내기" : "나가기", 28, () => ExitToRoom(online, host));
        UiKit.SetColor(quit, LobbyStyle.Accent);
        Size(quit.transform, 76);
        Size(UiKit.NewButton(c, "취소", 28, () => { _confirm.SetActive(false); _panel.SetActive(true); }).transform, 76);
        _confirm.SetActive(false);
    }

    GameObject BuildPanel(string name, float width, out RectTransform list)
    {
        var panel = UiKit.NewImage(_canvas, name, UiKit.Window);
        var r = panel.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(width, 0);
        var accent = UiKit.NewImage(panel.transform, "Accent", LobbyStyle.Accent);
        accent.rectTransform.anchorMin = new Vector2(0, 1); accent.rectTransform.anchorMax = new Vector2(1, 1);
        accent.rectTransform.pivot = new Vector2(0.5f, 1); accent.rectTransform.sizeDelta = new Vector2(0, 4);
        var v = panel.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        v.padding = new RectOffset(48, 48, 40, 40); v.spacing = 16;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        var fit = panel.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        fit.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
        accent.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
        list = r;
        return panel.gameObject;
    }

    static void Size(Transform t, float height) => t.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height;

    bool _exiting;

    /// <summary>
    /// 게임 종료 확인 뒤: 프로그램을 끄지 않고 대기실로 간다.
    ///  - 참가자: 방에서 나와 로비로 → 로비가 "진행 중인 게임" 대기실 창을 띄워 다시 참가 / 방에서 나가기를 고르게 한다.
    ///  - 방장: 게임 오버 때처럼 모든 대원을 같은 방의 대기실로 데려간다.
    ///  - 혼자(오프라인) 시험: 로비 씬으로.
    /// </summary>
    void ExitToRoom(bool online, bool host)
    {
        if (_exiting) return;
        _exiting = true;
        Close(false);
        GameSettings.Save();
        var boot = FindAnyObjectByType<Stage2NetworkBootstrap>();
        if (!online) { SceneManager.LoadScene("Lobby"); _exiting = false; return; }
        if (host)
        {
            StartCoroutine(HostEndGame(boot));
            return;
        }
        if (FpsNetworkPlayer.Local != null) Rejoin.SaveCarry(FpsNetworkPlayer.Local.gameObject);   // 탄약·손전등
        Rejoin.RefreshTicketTime();   // 로비에 가면 이 표로 "진행 중인 게임" 대기실 창이 뜬다
        if (boot != null) _ = boot.ReturnToLobbyAsync("게임에서 나와 대기실로 왔습니다.");
        else SceneManager.LoadScene("Lobby");
        _exiting = false;
    }

    /// <summary>
    /// 방장이 끝내기: 모든 대원을 같은 방 대기실로 옮긴다.
    /// 층을 옮기는 중(씬 불러오기 진행 중)이면 끝날 때까지 잠깐 기다렸다가 옮긴다 (예전엔 바로 실패해 방이 닫혔음).
    /// </summary>
    System.Collections.IEnumerator HostEndGame(Stage2NetworkBootstrap boot)
    {
        var status = Unity.Netcode.SceneEventProgressStatus.None;
        float giveUp = Time.unscaledTime + 30f;
        while (LobbyPlayerSpawner.ClearPlayersBeforeLobby(Unity.Netcode.NetworkManager.Singleton)) yield return null;
        while (true)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) break;
            status = nm.SceneManager != null ? nm.SceneManager.LoadScene("Lobby", LoadSceneMode.Single) : Unity.Netcode.SceneEventProgressStatus.SceneManagementNotEnabled;
            if (status != Unity.Netcode.SceneEventProgressStatus.SceneEventInProgress || Time.unscaledTime > giveUp) break;
            yield return new WaitForSecondsRealtime(0.5f);
        }
        Debug.Log("[PauseMenu] 방장이 게임을 끝냄 → 모든 대원을 대기실로: " + status);
        if (status != Unity.Netcode.SceneEventProgressStatus.Started)
        {
            if (boot == null) boot = FindAnyObjectByType<Stage2NetworkBootstrap>();
            if (boot != null) _ = boot.ReturnToLobbyAsync("게임을 끝냈습니다. 대원들을 대기실로 옮기지 못해 방을 닫았습니다.");
        }
        _exiting = false;
    }

    // ------------------------------------------------------------------ 자료 (몬스터 정보 종이)
    /// <summary>자료 목록: 알게 된 메모는 눌러서 보고, 아직 못 찾은 것은 ???</summary>
    void OpenNotes()
    {
        _panel.SetActive(false);
        if (_sub != null) Destroy(_sub);
        _sub = BuildPanel("Notes", 640, out var list);
        var title = UiKit.NewText(list, "자료 · 몬스터 정보", 36, LobbyStyle.Text, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        Size(title.rectTransform, 56);
        var sub = UiKit.NewText(list, "5층 연구원 메모 " + MonsterNotes.Total + "장 · 한 명이 읽으면 모두의 자료에 들어갑니다", 19, LobbyStyle.TextDim, TextAlignmentOptions.Center);
        Size(sub.rectTransform, 52);
        for (int i = 0; i < MonsterNotes.Total; i++)
        {
            int index = i;
            if (MonsterNotes.IsKnown(i))
                Size(UiKit.NewButton(list, MonsterNotes.All[i].monster, 26, () => OpenNote(index)).transform, 68);
            else
            {
                var locked = UiKit.NewButton(list, "???  ·  아직 못 찾은 메모", 22, null);
                locked.interactable = false;
                Size(locked.transform, 68);
            }
        }
        Size(UiKit.NewButton(list, "뒤로", 26, BackToMenu).transform, 68);
    }

    void OpenNote(int index)
    {
        if (_sub != null) Destroy(_sub);
        var holder = UiKit.NewRect(_canvas, "Note");
        holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f);
        holder.sizeDelta = Vector2.zero;
        var v = holder.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        v.spacing = 18; v.childAlignment = TextAnchor.MiddleCenter;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = false; v.childForceExpandHeight = false;
        var fit = holder.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        fit.verticalFit = fit.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
        var card = MonsterNoteView.BuildCard(holder, index, false);
        card.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 940;
        var back = UiKit.NewButton(holder, "목록으로", 24, OpenNotes);
        var le = back.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        le.preferredWidth = 320; le.preferredHeight = 64;
        _sub = holder.gameObject;
    }

    void BackToMenu()
    {
        if (_sub != null) Destroy(_sub);
        _sub = null;
        if (_panel != null) _panel.SetActive(true);
    }

    void OpenSettings()
    {
        _panel.SetActive(false);
        SettingsWindow.Open(_canvas, () => { if (_panel != null) _panel.SetActive(true); });
    }

    void Close(bool relock)
    {
        IsOpen = false;
        if (_canvas != null) Destroy(_canvas.gameObject);
        _canvas = null; _panel = _confirm = _sub = null;
        if (relock && _wasLocked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
