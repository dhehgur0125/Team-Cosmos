using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VoidLast.Player;

/// <summary>
/// 멀티 대기실(로비).
/// Unity Multiplayer Services 세션(내부적으로 Lobby + Relay)을 사용한다.
///  - 방 만들기 / 방 목록 / 코드로 참가 / 빠른 참가
///  - 대기방: 플레이어 슬롯, 준비, 방장 강퇴, 게임 시작, 나가기
/// 방을 만들거나 들어가면 세션이 Relay로 NetworkManager(Host/Client)를 자동으로 시작하고,
/// 방장이 시작하면 NetworkSceneManager로 모든 대원이 게임 씬으로 넘어간다.
/// </summary>
public class LobbyManager : MonoBehaviour
{
    const string KeyName = "name";
    const string KeyReady = "ready";
    const string KeyHostName = "host";
    const string KeyState = "state";
    const string KeyUnique = "unique";   // 고른 고유 아이템 (UniqueItems.Code)
    const string KeyJobs = "jobs";       // 방장이 정한 직업 주인 명단 "플레이어ID=직업코드;…" (먼저 고른 순서, 정원 안만)
    const string PrefsNickname = "VL_Nickname";

    [Header("설정")]
    [Tooltip("게임 시작 시 불러올 씬 (빌드 설정에 등록되어 있어야 함)")]
    public string gameSceneName = "Stage2_Ship_5f";
    [Range(2, 4)] public int defaultMaxPlayers = 4;
    [Tooltip("방 목록 자동 새로고침 간격(초)")]
    [Min(3f)] public float listRefreshInterval = 8f;

    [Header("공통")]
    public TMP_Text statusText;
    public GameObject loadingOverlay;
    public TMP_Text loadingText;

    [Header("메인 화면")]
    public GameObject mainPanel;
    public TMP_InputField nicknameInput;
    public Button createOpenButton;
    public Button quickJoinButton;
    public TMP_InputField joinCodeInput;
    public Button joinCodeButton;
    public Button refreshButton;
    public Transform roomListContent;
    public LobbyRoomListItem roomItemPrefab;
    public GameObject emptyListLabel;
    public TMP_Text roomCountText;

    [Header("방 만들기 창")]
    public GameObject createPanel;
    public TMP_InputField roomNameInput;
    public Button[] maxPlayerButtons;   // 2, 3, 4명
    public Toggle privateToggle;
    public Button createConfirmButton;
    public Button createCancelButton;

    [Header("대기방")]
    public GameObject roomPanel;
    public TMP_Text roomNameText;
    public TMP_Text roomCodeText;
    public TMP_Text roomInfoText;
    public Button copyCodeButton;
    public LobbyPlayerSlot[] slots;
    public Button readyButton;
    public TMP_Text readyButtonText;
    public Button startButton;
    public TMP_Text startHintText;
    public Button leaveButton;

    [Header("채팅")]
    public LobbyChat chat;
    public TMP_Text chatLogText;
    public TMP_InputField chatInput;
    public Button chatSendButton;
    public ScrollRect chatScroll;

    [Header("음성 채팅")]
    public Button micButton;
    public TMP_Text micButtonText;
    public TMP_Text voiceStatusText;

    ISession _session;
    bool _busy;
    bool _leaving;
    bool _gameStarting;
    int _selectedMaxPlayers;
    float _nextListRefresh;
    float _nextHostCheck;
    readonly List<LobbyRoomListItem> _roomItems = new List<LobbyRoomListItem>();
    readonly Dictionary<string, string> _knownNames = new Dictionary<string, string>();
    readonly Queue<string> _chatLines = new Queue<string>();
    readonly string[] _slotPlayerIds = new string[4];
    float _nextVoiceRefresh;

    // 고유 아이템 고르기 (대기방 오른쪽 아래 카드에 코드로 만든다)
    Button[] _uniqueButtons;
    TMP_Text[] _uniqueLabels;
    readonly Dictionary<UniqueItemKind, List<string>> _uniqueOwners = new Dictionary<UniqueItemKind, List<string>>();   // 직업 → 고른 대원 (화면 표시용: 확정 + 아직 방장 확인 전)
    readonly Dictionary<UniqueItemKind, List<string>> _confirmedOwners = new Dictionary<UniqueItemKind, List<string>>(); // 직업 → 방장이 확정한 주인
    /// <summary>직업 자리를 차지한 대원들 (정원 안의 사람만, 화면 표시용)</summary>
    List<string> JobOwners(UniqueItemKind kind) => _uniqueOwners.TryGetValue(kind, out var l) ? l : null;
    bool JobFullFor(UniqueItemKind kind, string myId) { var l = JobOwners(kind); return l != null && !l.Contains(myId) && l.Count >= UniqueItems.Capacity(kind); }
    /// <summary>방장이 확정한 명단으로 이 직업이 다른 대원들로 꽉 찼는지 (내 선택을 지울지 판단할 때만 씀)</summary>
    bool ConfirmedFullFor(UniqueItemKind kind, string myId) { return _confirmedOwners.TryGetValue(kind, out var l) && !l.Contains(myId) && l.Count >= UniqueItems.Capacity(kind); }
    bool IsConfirmedOwner(UniqueItemKind kind, string id) => _confirmedOwners.TryGetValue(kind, out var l) && l.Contains(id);
    // 방장: 대원마다 지금 고른 직업과 그것을 처음 본 순서 → 먼저 누른 사람이 자리를 가진다
    readonly Dictionary<string, (UniqueItemKind kind, int order)> _jobClaims = new Dictionary<string, (UniqueItemKind, int)>();
    int _jobClaimCounter;
    string _publishedJobs;
    /// <summary>게임을 시작할 수 있는 최소 인원 (개편: 2~4인)</summary>
    const int MinPlayersToStart = 2;
    bool _savingUnique;
    UniqueItemKind _pendingUnique;
    int _uniqueRevision;
    bool _pendingClearReady;
    ISession _uniqueSaveSession;

    // ------------------------------------------------------------------ lifecycle
    void Awake()
    {
        PlayLog.EndFloor("나감");   // 게임 도중 로비로 나온 경우 그 층 기록을 남기고
        PlayLog.NewGame();          // 다음 게임은 새 파일
        _selectedMaxPlayers = Mathf.Clamp(defaultMaxPlayers, 2, 4);

        createOpenButton.onClick.AddListener(OpenCreatePanel);
        createCancelButton.onClick.AddListener(() => createPanel.SetActive(false));
        createConfirmButton.onClick.AddListener(() => _ = CreateRoomAsync());
        quickJoinButton.onClick.AddListener(() => _ = QuickJoinAsync());
        joinCodeButton.onClick.AddListener(() => _ = JoinByCodeAsync());
        refreshButton.onClick.AddListener(() => _ = RefreshRoomListAsync(true));
        readyButton.onClick.AddListener(() => _ = ToggleReadyAsync());
        startButton.onClick.AddListener(() => _ = StartGameAsync());
        leaveButton.onClick.AddListener(() => _ = LeaveRoomAsync());
        copyCodeButton.onClick.AddListener(CopyCode);
        chatSendButton.onClick.AddListener(SendChat);
        chatInput.onSubmit.AddListener(_ => SendChat());
        joinCodeInput.onSubmit.AddListener(code => _ = JoinByCodeAsync());
        nicknameInput.onEndEdit.AddListener(SaveNickname);

        for (int i = 0; i < maxPlayerButtons.Length; i++)
        {
            int count = i + 2;
            maxPlayerButtons[i].onClick.AddListener(() => SelectMaxPlayers(count));
        }

        if (chat != null) { chat.MessageReceived += OnChatMessage; chat.GameStartChanged += OnGameStartChanged; }
        if (micButton != null) micButton.onClick.AddListener(ToggleMic);
        BuildUniquePicker();
        BuildBackToStartButton();
        BuildRejoinButton();
    }

    async void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // 이전 게임의 층 이동 정보·연출 상태 초기화
        FloorCarryOver.ResetAll();
        LobbyPlayerSpawner.KeywordOverride = null;
        VoidLast.Player.FpsInput.Blocked = false;
        VoidLast.Player.FpsHealth.DamageBlocked = false;
        FloorTransition.ResetForLobby();   // 층 이동 연출 도중 나온 경우
        Rejoin.ResetLocalFlags();
        ScreenFader.Clear();
        LoadingScreen.Subtitle = null;

        nicknameInput.text = PlayerPrefs.GetString(PrefsNickname, "대원" + UnityEngine.Random.Range(1000, 9999));
        ShowPanel(mainPanel);
        createPanel.SetActive(false);

        SetBusy(true, "서버에 연결하는 중...");
        try
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions();
                options.SetProfile(Rejoin.LocalProfile());   // 껐다 켜도 같은 플레이어 ID (강제 종료 후 다시 참가)
                await UnityServices.InitializeAsync(options);
            }
            else
            {
                while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            Debug.Log($"[Lobby] 로그인 완료 PlayerId: {AuthenticationService.Instance.PlayerId}");
            SetStatus(string.IsNullOrEmpty(Stage2NetworkBootstrap.LobbyReturnMessage) ? "준비 완료. 방을 만들거나 목록에서 들어가십시오." : Stage2NetworkBootstrap.LobbyReturnMessage);
            Stage2NetworkBootstrap.LobbyReturnMessage = null;
            RefreshRejoinTicket();
            if (_hasTicket) SetStatus("진행 중이던 게임이 있습니다. 다시 참가하거나 방에서 나갈 수 있습니다.");
        }
        catch (Exception e)
        {
            Debug.LogError($"[Lobby] Unity Services 초기화/로그인 실패:\n{e}");
            SetStatus("서버 연결에 실패했습니다. 인터넷 연결과 Unity Cloud 프로젝트 연결을 확인해 주십시오.", true);
            SetBusy(false);
            return;
        }
        SetBusy(false);

        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientDisconnectCallback += OnNetworkDisconnected;

        if (TryResumeRoom()) return;   // 게임이 끝나 같은 방으로 돌아온 경우
        await LeaveStaleSessionsAsync(); // 게임 도중 끊겨 나온 경우 등: 제대로 나가지 못한 예전 방 정보를 정리
        if (this == null) return;
        // 게임 도중 나왔거나(ESC → 게임 종료, 연결 끊김) 게임을 껐다 켠 경우: 그 방의 "진행 중인 게임" 대기실 창
        if (_hasTicket) ShowOngoingRoom();
        await RefreshRoomListAsync(false);
    }

    /// <summary>
    /// 게임 오버 등으로 방장이 모든 대원을 로비 씬으로 데려온 경우: 연결과 방(세션)이 그대로 남아 있으므로 바로 대기방을 보여준다.
    /// 방장은 방을 다시 열고(잠금 해제, 상태 lobby), 모두 준비 상태를 해제한다.
    /// </summary>
    bool TryResumeRoom()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return false;
        ISession session = null;
        try
        {
            foreach (var kv in MultiplayerService.Instance.Sessions)
            {
                if (kv.Value == null || kv.Value.State == SessionState.Deleted) continue;
                if (session == null || kv.Value.State == SessionState.Connected) session = kv.Value;
            }
        }
        catch (Exception) { }
        if (session == null) return false;

        Rejoin.ClearTicket();   // 게임이 끝났으므로 다시 참가 표는 필요 없음
        _hasTicket = false;
        LoadingScreen.Cancel();  // 게임이 끝나는 순간 다시 참가한 경우: 내 대원을 기다리던 로딩 화면을 닫는다
        EnterRoom(session);
        AddSystemLine("게임이 끝나 대기방으로 돌아왔습니다.");
        SetStatus(session.IsHost ? "게임이 끝나 대기방으로 돌아왔습니다. 대원이 모두 준비하면 다시 시작할 수 있습니다." : "게임이 끝나 대기방으로 돌아왔습니다. 준비를 눌러 주십시오.");
        _ = ResetRoomAfterGameAsync(session);
        return true;
    }

    async Task ResetRoomAfterGameAsync(ISession session)
    {
        try
        {
            if (session.IsHost)
            {
                var host = session.AsHost();
                host.IsLocked = false;
                host.IsPrivate = s_privateBeforeGame;   // 게임 중에만 비공개였던 방은 다시 목록에 보이게
                host.SetProperty(KeyState, new SessionProperty("lobby", VisibilityPropertyOptions.Public));
                await host.SavePropertiesAsync();
            }
            session.CurrentPlayer.SetProperty(KeyReady, new PlayerProperty("0", VisibilityPropertyOptions.Member));
            await session.SaveCurrentPlayerDataAsync();
            if (_session == session) RefreshRoom();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Lobby] 대기방 복귀 정리 중 경고: {e.Message}");
        }
    }

    void OnDestroy()
    {
        if (chat != null) { chat.MessageReceived -= OnChatMessage; chat.GameStartChanged -= OnGameStartChanged; }
        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnNetworkDisconnected;
        UnbindSession();
    }

    void Update()
    {
        if (_backToStart != null && _backToStart.activeSelf != mainPanel.activeSelf) _backToStart.SetActive(mainPanel.activeSelf);
        if (_ongoingRoom != null && _session != null) HideOngoingRoom();   // 방에 들어간 뒤에는 예전 판 창을 덮어 두지 않음
        bool showRejoin = _hasTicket && _session == null && mainPanel.activeSelf;
        if (_rejoinButton != null && _rejoinButton.activeSelf != showRejoin) _rejoinButton.SetActive(showRejoin);
        if (_session == null && mainPanel.activeSelf && !_busy && Time.unscaledTime >= _nextListRefresh)
            _ = RefreshRoomListAsync(false);

        // 방장: 네트워크 연결 수가 바뀌면 시작 버튼 상태 갱신
        if (_session != null && _session.IsHost && Time.unscaledTime >= _nextHostCheck)
        {
            _nextHostCheck = Time.unscaledTime + 0.5f;
            UpdateRoomButtons();
        }

        if (_session != null && Time.unscaledTime >= _nextVoiceRefresh)
        {
            _nextVoiceRefresh = Time.unscaledTime + 0.12f;
            RefreshVoice();
        }
    }


    // ------------------------------------------------------------------ main panel
    string Nickname
    {
        get
        {
            string n = nicknameInput.text.Trim();
            if (string.IsNullOrEmpty(n)) n = "대원" + UnityEngine.Random.Range(1000, 9999);
            return n.Length > 16 ? n.Substring(0, 16) : n;
        }
    }

    void SaveNickname(string _)
    {
        PlayerPrefs.SetString(PrefsNickname, Nickname);
        PlayerPrefs.Save();
    }

    /// <summary>방을 만들거나 들어갈 때의 내 정보. 고유 아이템은 방에 들어간 뒤 고른다</summary>
    Dictionary<string, PlayerProperty> MyPlayerProperties(bool ready)
    {
        UniqueItems.LocalChoice = UniqueItemKind.None;
        return new Dictionary<string, PlayerProperty>
        {
            { KeyName, new PlayerProperty(Nickname, VisibilityPropertyOptions.Member) },
            { KeyReady, new PlayerProperty(ready ? "1" : "0", VisibilityPropertyOptions.Member) },
            { KeyUnique, new PlayerProperty("", VisibilityPropertyOptions.Member) },
        };
    }

    void OpenCreatePanel()
    {
        roomNameInput.text = Nickname + "의 방";
        privateToggle.isOn = false;
        SelectMaxPlayers(_selectedMaxPlayers);
        createPanel.SetActive(true);
    }

    void SelectMaxPlayers(int count)
    {
        _selectedMaxPlayers = count;
        for (int i = 0; i < maxPlayerButtons.Length; i++)
        {
            bool on = i + 2 == count;
            var colors = maxPlayerButtons[i].colors;
            maxPlayerButtons[i].image.color = on ? LobbyStyle.Accent : LobbyStyle.ButtonDark;
            var label = maxPlayerButtons[i].GetComponentInChildren<TMP_Text>();
            if (label != null) label.color = on ? Color.white : LobbyStyle.TextDim;
        }
    }

    async Task RefreshRoomListAsync(bool manual)
    {
        _nextListRefresh = Time.unscaledTime + listRefreshInterval;
        if (UnityServices.State != ServicesInitializationState.Initialized || !AuthenticationService.Instance.IsSignedIn) return;
        if (manual) SetStatus("방 목록을 불러오는 중...");
        try
        {
            var query = new QuerySessionsOptions
            {
                Count = 30,
                FilterOptions = new List<FilterOption>
                {
                    new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater),
                },
            };
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(query);
            if (this == null || _session != null) return;

            foreach (var item in _roomItems) if (item != null) Destroy(item.gameObject);
            _roomItems.Clear();

            int shown = 0;
            foreach (ISessionInfo info in results.Sessions)
            {
                if (info.IsLocked) continue;
                var item = Instantiate(roomItemPrefab, roomListContent);
                item.gameObject.SetActive(true);
                string host = info.Properties != null && info.Properties.TryGetValue(KeyHostName, out var hp) ? hp.Value : "-";
                item.Setup(info.Id, info.Name, host, info.MaxPlayers - info.AvailableSlots, info.MaxPlayers, id => _ = JoinByIdAsync(id));
                _roomItems.Add(item);
                shown++;
            }
            emptyListLabel.SetActive(shown == 0);
            roomCountText.text = shown > 0 ? $"{shown}개" : "";
            if (manual) SetStatus(shown > 0 ? "방 목록을 새로 불러왔습니다." : "열린 방이 없습니다. 새로 만들어 보십시오.");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Lobby] 방 목록 조회 실패: {e.Message}");
            if (manual) SetStatus(FriendlyError(e), true);
        }
    }

    async Task CreateRoomAsync()
    {
        if (_busy) return;
        SaveNickname(null);
        string roomName = roomNameInput.text.Trim();
        if (string.IsNullOrEmpty(roomName)) roomName = Nickname + "의 방";
        if (roomName.Length > 30) roomName = roomName.Substring(0, 30);

        createPanel.SetActive(false);
        await RunBusy("방을 만드는 중...", async () =>
        {
            var options = new SessionOptions
            {
                Name = roomName,
                MaxPlayers = _selectedMaxPlayers,
                IsPrivate = privateToggle.isOn,
                PlayerProperties = MyPlayerProperties(false),
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { KeyHostName, new SessionProperty(Nickname, VisibilityPropertyOptions.Public) },
                    { KeyState, new SessionProperty("lobby", VisibilityPropertyOptions.Public) },
                },
            }.WithRelayNetwork();

            PrepareNet();
            var session = await MultiplayerService.Instance.CreateSessionAsync(options);
            EnterRoom(session);
            AddSystemLine($"방을 만들었습니다. 참가 코드: <b>{session.Code}</b>");
        });
    }

    async Task JoinByIdAsync(string sessionId)
    {
        if (_busy) return;
        if (Rejoin.TryLoadTicket(out var ticket) && ticket.sessionId == sessionId) { await RejoinAsync(); return; }
        SaveNickname(null);
        await RunBusy("방에 들어가는 중...", async () =>
        {
            PrepareNet();
            ISession session;
            try
            {
                session = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId,
                    new JoinSessionOptions { PlayerProperties = MyPlayerProperties(false) });
            }
            catch (Exception) { await LeaveStaleSessionsAsync(); throw; }   // 방장이 접속을 거절한 경우 등: 반쯤 들어간 방 정보를 정리
            if (await HandleInGameSessionAsync(session)) return;
            EnterRoom(session);
        });
    }

    async Task JoinByCodeAsync()
    {
        if (_busy) return;
        string code = joinCodeInput.text.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
        {
            SetStatus("참가 코드를 입력해 주십시오.", true);
            return;
        }
        if (Rejoin.TryLoadTicket(out var ticket) && string.Equals(ticket.code, code, StringComparison.OrdinalIgnoreCase)) { await RejoinAsync(); return; }
        SaveNickname(null);
        await RunBusy("코드로 방을 찾는 중...", async () =>
        {
            PrepareNet();
            ISession session;
            try
            {
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code,
                    new JoinSessionOptions { PlayerProperties = MyPlayerProperties(false) });
            }
            catch (Exception) { await LeaveStaleSessionsAsync(); throw; }   // 방장이 접속을 거절한 경우 등: 반쯤 들어간 방 정보를 정리
            if (await HandleInGameSessionAsync(session)) return;
            EnterRoom(session);
        });
    }

    async Task QuickJoinAsync()
    {
        if (_busy) return;
        SaveNickname(null);
        await RunBusy("들어갈 수 있는 방을 찾는 중...", async () =>
        {
            var results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions
            {
                Count = 20,
                FilterOptions = new List<FilterOption> { new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater) },
            });
            foreach (var info in results.Sessions)
            {
                if (info.IsLocked || info.HasPassword) continue;
                try
                {
                    PrepareNet();
                    var session = await MultiplayerService.Instance.JoinSessionByIdAsync(info.Id,
                        new JoinSessionOptions { PlayerProperties = MyPlayerProperties(false) });
                    if (await HandleInGameSessionAsync(session)) { if (_gameStarting) return; continue; }   // 그새 게임이 시작된 방이면 다음 방
                    EnterRoom(session);
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Lobby] 빠른 참가 후보 실패 ({info.Name}): {e.Message}");
                }
            }

            // 들어갈 방이 없으면 새로 만든다
            SetLoadingText("열린 방이 없어서 새 방을 만드는 중...");
            var options = new SessionOptions
            {
                Name = Nickname + "의 방",
                MaxPlayers = defaultMaxPlayers,
                PlayerProperties = MyPlayerProperties(false),
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { KeyHostName, new SessionProperty(Nickname, VisibilityPropertyOptions.Public) },
                    { KeyState, new SessionProperty("lobby", VisibilityPropertyOptions.Public) },
                },
            }.WithRelayNetwork();
            PrepareNet();
            var created = await MultiplayerService.Instance.CreateSessionAsync(options);
            EnterRoom(created);
            AddSystemLine("열린 방이 없어서 새 방을 만들었습니다.");
        });
    }

    // ------------------------------------------------------------------ room
    void EnterRoom(ISession session)
    {
        _session = session;
        _jobClaims.Clear(); _jobClaimCounter = 0; _publishedJobs = null;
        // 새 방(대기방)에 들어왔으면 예전 판의 '진행 중인 게임' 창은 닫고, 다른 방의 다시 참가 표는 지운다 (그 게임을 떠난 것)
        HideOngoingRoom();
        if (Rejoin.TryLoadTicket(out var oldTicket) && oldTicket.sessionId != session.Id) { Rejoin.ClearTicket(); Debug.Log("[Lobby] 다른 방에 들어와 예전 판의 다시 참가 표를 지움"); }
        _hasTicket = false;
        _uniqueSaveSession = null;
        _savingUnique = false;
        _pendingClearReady = false;
        _leaving = false;
        _gameStarting = false;
        _knownNames.Clear();
        foreach (var p in session.Players) _knownNames[p.Id] = PlayerName(p);
        BindSession();

        _chatLines.Clear();
        chatLogText.text = "";
        ShowPanel(roomPanel);
        VoiceChatService.Instance.EnterLobby(session.Id);   // 대기방 음성 채팅 입장
        RefreshRoom();
        SetStatus(session.IsHost ? "방장입니다. 대원이 모두 준비하면 게임을 시작하십시오." : "방에 들어왔습니다. 준비를 눌러 주십시오.");
        Debug.Log($"[Lobby] 방 입장: {session.Name} ({session.Id}) 코드 {session.Code} 방장={session.IsHost}");
    }

    void BindSession()
    {
        if (_session == null) return;
        _session.Changed += RefreshRoom;
        _session.PlayerJoined += OnPlayerJoined;
        _session.PlayerHasLeft += OnPlayerLeft;
        _session.RemovedFromSession += OnRemovedFromSession;
        _session.Deleted += OnSessionDeleted;
    }

    void UnbindSession()
    {
        if (_session == null) return;
        _session.Changed -= RefreshRoom;
        _session.PlayerJoined -= OnPlayerJoined;
        _session.PlayerHasLeft -= OnPlayerLeft;
        _session.RemovedFromSession -= OnRemovedFromSession;
        _session.Deleted -= OnSessionDeleted;
    }

    static string PlayerName(IReadOnlyPlayer p)
    {
        if (p.Properties != null && p.Properties.TryGetValue(KeyName, out var prop) && !string.IsNullOrEmpty(prop.Value))
            return prop.Value;
        return "대원";
    }

    static bool PlayerReady(IReadOnlyPlayer p) =>
        p.Properties != null && p.Properties.TryGetValue(KeyReady, out var prop) && prop.Value == "1";

    static UniqueItemKind PlayerUnique(IReadOnlyPlayer p) =>
        p.Properties != null && p.Properties.TryGetValue(KeyUnique, out var prop) ? UniqueItems.Parse(prop.Value) : UniqueItemKind.None;

    void OnPlayerJoined(string playerId)
    {
        // 이름은 다음 Changed 이벤트에서 들어오므로 잠시 뒤 표시
        _ = AnnounceJoinAsync(playerId);
    }

    async Task AnnounceJoinAsync(string playerId)
    {
        for (int i = 0; i < 20 && _session != null; i++)
        {
            var p = _session.GetPlayer(playerId);
            if (p != null && p.Properties != null && p.Properties.ContainsKey(KeyName))
            {
                _knownNames[playerId] = PlayerName(p);
                AddSystemLine($"{_knownNames[playerId]} 님이 들어왔습니다.");
                return;
            }
            await Task.Delay(150);
        }
    }

    void OnPlayerLeft(string playerId)
    {
        string name = _knownNames.TryGetValue(playerId, out var n) ? n : "대원";
        _knownNames.Remove(playerId);
        AddSystemLine($"{name} 님이 나갔습니다.");
        RefreshRoom();
    }

    void OnRemovedFromSession()
    {
        if (_leaving || _gameStarting) return;
        ReturnToMain("방에서 내보내졌습니다.");
    }

    void OnSessionDeleted()
    {
        if (_leaving || _gameStarting) return;
        ReturnToMain("방장이 방을 닫았습니다.");
    }

    void OnNetworkDisconnected(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (_session == null || _leaving || _gameStarting || nm == null) return;
        if (!nm.IsServer && clientId == nm.LocalClientId)
        {
            _ = LeaveSilentlyAsync();
            ReturnToMain("방장과의 연결이 끊어졌습니다.");
        }
    }

    void RefreshRoom()
    {
        if (_session == null || roomPanel == null) return;

        roomNameText.text = _session.Name;
        roomCodeText.text = string.IsNullOrEmpty(_session.Code) ? "------" : _session.Code;
        roomInfoText.text = $"{_session.PlayerCount} / {_session.MaxPlayers}명" + (_session.IsPrivate ? "  ·  비공개" : "");

        // 방장 먼저, 그다음 들어온 순서
        var players = new List<IReadOnlyPlayer>(_session.Players);
        players.Sort((a, b) =>
        {
            bool ah = a.Id == _session.Host, bh = b.Id == _session.Host;
            if (ah != bh) return ah ? -1 : 1;
            return a.Joined.CompareTo(b.Joined);
        });

        BuildJobOwners(players);

        string myId = AuthenticationService.Instance.PlayerId;
        for (int i = 0; i < slots.Length; i++)
        {
            _slotPlayerIds[i] = i < players.Count ? players[i].Id : null;
            if (i < players.Count)
            {
                var p = players[i];
                bool isHost = p.Id == _session.Host;
                bool isMe = p.Id == myId;
                string pid = p.Id;
                _knownNames[p.Id] = PlayerName(p);
                slots[i].SetPlayer(PlayerName(p), isHost, isHost || PlayerReady(p), isMe,
                    _session.IsHost && !isMe, () => _ = KickAsync(pid));
                var kind = isMe && _savingUnique ? _pendingUnique : PlayerUnique(p);
                slots[i].SetUniqueItem(kind != UniqueItemKind.None ? UniqueItems.DisplayName(kind) : null);
            }
            else if (i < _session.MaxPlayers) slots[i].SetOpen();
            else slots[i].SetClosed();
        }

        // 내 선택 확인: 다른 대원이 먼저 같은 아이템을 골랐으면 내 선택을 지운다
        var me = players.Find(p => p.Id == myId);
        if (me != null && !_savingUnique)
        {
            var mine = PlayerUnique(me);
            if (mine != UniqueItemKind.None && (UniqueItems.Capacity(mine) <= 0 || ConfirmedFullFor(mine, myId)))
            {
                SetStatus($"'{UniqueItems.DisplayName(mine)}' 직업 자리가 이미 찼습니다. 다른 직업을 골라 주십시오.", true);
                _ = SaveUniqueAsync(UniqueItemKind.None, true);
            }
            else UniqueItems.LocalChoice = mine;
        }
        UpdateRoomButtons();
    }

    /// <summary>
    /// 직업 주인 정하기. 정원 1명짜리 직업을 두 명이 거의 동시에 누르면, 예전엔 각자 PC가 '들어온 순서'로 따로 판정했는데
    /// 참가자 PC는 다른 참가자의 들어온 시각을 몰라 서로 상대가 먼저라고 보고 둘 다 선택을 지울 수 있었다.
    /// 이제 방장이 먼저 누른 사람(방장 PC에 먼저 도착한 선택)에게 자리를 주고 명단(KeyJobs)을 방 정보에 올린다.
    /// 참가자는 그 명단에서 밀려났을 때만 자기 선택을 지운다.
    /// </summary>
    void BuildJobOwners(List<IReadOnlyPlayer> players)
    {
        _confirmedOwners.Clear();
        if (_session.IsHost)
        {
            var present = new HashSet<string>();
            foreach (var p in players)
            {
                present.Add(p.Id);
                var kind = PlayerUnique(p);
                if (kind == UniqueItemKind.None || UniqueItems.Capacity(kind) <= 0) { _jobClaims.Remove(p.Id); continue; }
                if (!_jobClaims.TryGetValue(p.Id, out var c) || c.kind != kind) _jobClaims[p.Id] = (kind, ++_jobClaimCounter);
            }
            foreach (var id in new List<string>(_jobClaims.Keys)) if (!present.Contains(id)) _jobClaims.Remove(id);
            var ordered = new List<KeyValuePair<string, (UniqueItemKind kind, int order)>>(_jobClaims);
            ordered.Sort((a, b) => a.Value.order.CompareTo(b.Value.order));
            var parts = new List<string>();
            foreach (var c in ordered)
            {
                if (!_confirmedOwners.TryGetValue(c.Value.kind, out var list)) _confirmedOwners[c.Value.kind] = list = new List<string>();
                if (list.Count >= UniqueItems.Capacity(c.Value.kind)) continue;
                list.Add(c.Key);
                parts.Add(c.Key + "=" + UniqueItems.Code(c.Value.kind));
            }
            PublishJobs(parts.Count > 0 ? string.Join(";", parts) : "-");
        }
        else if (_session.Properties != null && _session.Properties.TryGetValue(KeyJobs, out var jp) && !string.IsNullOrEmpty(jp.Value))
        {
            foreach (var part in jp.Value.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string id = part.Substring(0, eq);
                var kind = UniqueItems.Parse(part.Substring(eq + 1));
                var p = players.Find(x => x.Id == id);
                if (kind == UniqueItemKind.None || p == null || PlayerUnique(p) != kind) continue;   // 그새 바꾸거나 나간 대원은 빼고
                if (!_confirmedOwners.TryGetValue(kind, out var list)) _confirmedOwners[kind] = list = new List<string>();
                if (list.Count < UniqueItems.Capacity(kind)) list.Add(id);
            }
        }

        // 화면 표시: 확정된 주인 + 아직 방장이 확인하지 않은 선택 (정원 안에서)
        _uniqueOwners.Clear();
        foreach (var kv in _confirmedOwners) _uniqueOwners[kv.Key] = new List<string>(kv.Value);
        foreach (var p in players)
        {
            var kind = PlayerUnique(p);
            if (kind == UniqueItemKind.None || UniqueItems.Capacity(kind) <= 0) continue;
            if (!_uniqueOwners.TryGetValue(kind, out var list)) _uniqueOwners[kind] = list = new List<string>();
            if (!list.Contains(p.Id) && list.Count < UniqueItems.Capacity(kind)) list.Add(p.Id);
        }
    }

    /// <summary>방장: 직업 주인 명단이 바뀌었으면 방 정보에 올린다</summary>
    void PublishJobs(string value)
    {
        if (value == _publishedJobs || _session == null || !_session.IsHost) return;
        _publishedJobs = value;
        _ = SaveJobsAsync(_session, value);
    }

    async Task SaveJobsAsync(ISession session, string value)
    {
        try
        {
            var host = session.AsHost();
            host.SetProperty(KeyJobs, new SessionProperty(value, VisibilityPropertyOptions.Member));
            await host.SavePropertiesAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Lobby] 직업 명단 저장 경고: " + e.Message);
            if (_publishedJobs == value) _publishedJobs = null;   // 다음 새로 고침 때 다시 올림
        }
    }

    bool AllGuestsReady(out int notReady)
    {
        notReady = 0;
        foreach (var p in _session.Players)
            if (p.Id != _session.Host && !PlayerReady(p)) notReady++;
        return notReady == 0;
    }

    void UpdateRoomButtons()
    {
        if (_session == null) return;
        bool host = _session.IsHost;
        readyButton.gameObject.SetActive(!host);
        startButton.gameObject.SetActive(host);

        UpdateUniquePicker();
        var myPlayer = _session.GetPlayer(AuthenticationService.Instance.PlayerId);
        bool picked = myPlayer != null && PlayerUnique(myPlayer) != UniqueItemKind.None;
        if (_savingUnique)
        {
            readyButton.interactable = false;
            startButton.interactable = false;
            startHintText.text = "선택을 저장하는 중… 다른 직업으로 바꿀 수 있습니다.";
            return;
        }

        if (!host)
        {
            bool ready = myPlayer != null && PlayerReady(myPlayer);
            readyButtonText.text = ready ? "준비 취소" : "준비";
            readyButton.image.color = ready ? LobbyStyle.ButtonDark : LobbyStyle.Accent;
            readyButton.interactable = !_busy && !_savingUnique && (ready || picked);   // 직업을 골라야 준비할 수 있다
            startHintText.text = ready ? "방장이 시작하기를 기다리는 중..." : !picked ? "직업을 하나 고른 뒤 준비를 눌러 주십시오." : "준비를 누르면 방장이 게임을 시작할 수 있습니다.";
            return;
        }

        var nm = NetworkManager.Singleton;
        int connected = nm != null && nm.IsServer ? nm.ConnectedClientsIds.Count : 0;
        bool allReady = AllGuestsReady(out int notReady);
        bool allConnected = connected >= _session.PlayerCount;
        bool allPicked = AllPickedUniqueItems(out int notPicked);
        bool enough = _session.PlayerCount >= MinPlayersToStart;   // 개편: 혼자서는 시작할 수 없음 (2~4인)
        startButton.interactable = !_busy && !_savingUnique && allReady && allConnected && allPicked && enough;
        if (!enough) startHintText.text = $"대원이 {MinPlayersToStart}명 이상 있어야 시작할 수 있습니다.";
        else if (!allConnected) startHintText.text = "들어오는 대원의 연결을 기다리는 중...";
        else if (!picked) startHintText.text = "직업을 하나 골라 주십시오.";
        else if (!allReady) startHintText.text = $"준비하지 않은 대원이 {notReady}명 있습니다.";
        else if (!allPicked) startHintText.text = $"직업을 고르지 않았거나 정원이 넘친 대원이 {notPicked}명 있습니다.";
        else startHintText.text = "모두 준비되었습니다. 게임을 시작하십시오!";
    }

    /// <summary>모든 대원이 직업을 정원 안에서 골랐는지 (전투 2 · 스캔 1 · 힐러 1)</summary>
    bool AllPickedUniqueItems(out int notPicked)
    {
        notPicked = 0;
        foreach (var p in _session.Players)
        {
            var kind = PlayerUnique(p);
            if (kind == UniqueItemKind.None || !IsConfirmedOwner(kind, p.Id)) notPicked++;   // 방장이 확정한 주인만
        }
        return notPicked == 0;
    }

    // ------------------------------------------------------------------ unique item picker
    /// <summary>
    /// 대기방 오른쪽 아래 카드(준비·게임 시작 버튼이 있는 곳)에 고유 아이템 버튼 4개를 만든다.
    /// 로비 씬을 다시 만들지 않아도 되도록 실행할 때 코드로 만들고, 기존 버튼은 조금 아래로 줄여 자리를 만든다.
    /// </summary>
    void BuildUniquePicker()
    {
        if (readyButton == null || _uniqueButtons != null) return;
        var card = readyButton.transform.parent as RectTransform;
        if (card == null) return;

        if (startHintText != null)
        {
            var sh = startHintText.rectTransform;
            sh.anchoredPosition = new Vector2(sh.anchoredPosition.x, -10);
            sh.sizeDelta = new Vector2(sh.sizeDelta.x, 44);
            startHintText.fontSize = Mathf.Min(startHintText.fontSize, 19);
        }
        ResizeBottom(readyButton, 84, 74);
        ResizeBottom(startButton, 84, 74);
        ResizeBottom(leaveButton, 18, 56);

        var row = new GameObject("UniqueItemPicker", typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(card, false);
        row.anchorMin = new Vector2(0, 1); row.anchorMax = new Vector2(1, 1); row.pivot = new Vector2(0.5f, 1);
        row.offsetMin = new Vector2(24, -60 - 66); row.offsetMax = new Vector2(-24, -60);
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 10; layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = true;

        var kinds = UniqueItems.Selectable;
        _uniqueButtons = new Button[kinds.Length];
        _uniqueLabels = new TMP_Text[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
        {
            var kind = kinds[i];
            var go = new GameObject("Unique_" + UniqueItems.Code(kind), typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(row, false);
            var image = go.GetComponent<Image>();
            image.sprite = readyButton.image.sprite; image.type = readyButton.image.type;
            image.color = LobbyStyle.ButtonDark;
            var button = go.GetComponent<Button>();
            button.colors = readyButton.colors;
            button.targetGraphic = image;
            button.onClick.AddListener(() => _ = PickUniqueAsync(kind));

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer));
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            if (startHintText != null) label.font = startHintText.font;
            label.fontSize = 22; label.alignment = TextAlignmentOptions.Center; label.richText = true;
            label.raycastTarget = false; label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
            var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = new Vector2(4, 2); lr.offsetMax = new Vector2(-4, -2);
            _uniqueButtons[i] = button; _uniqueLabels[i] = label;
        }
        UpdateUniquePicker();
    }

    // ------------------------------------------------------------------ back to start
    /// <summary>
    /// 첫 화면(방 목록) 오른쪽 위에 "처음 화면" 버튼을 코드로 만든다 → Start 씬으로 돌아간다.
    /// (그래픽 품질 버튼은 Start 화면·게임 중 ESC의 설정 창으로 옮겼다)
    /// </summary>
    GameObject _backToStart;   // 첫 화면(mainPanel)이 보일 때만 보인다 (Update)

    // ------------------------------------------------------------------ 진행 중인 게임 다시 참가 (Rejoin)
    static bool s_privateBeforeGame;   // 방장: 게임 시작 전 방이 비공개였는지 (게임 중에는 비공개로 바뀜)
    GameObject _rejoinButton;          // 다시 참가 표가 있고 첫 화면일 때만 보인다 (Update)
    bool _hasTicket;

    void BuildRejoinButton()
    {
        var root = mainPanel != null ? mainPanel.transform.parent as RectTransform : null;
        if (root == null || readyButton == null) return;
        var go = new GameObject("RejoinButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(root, false);
        _rejoinButton = go;
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(1, 1);
        r.anchoredPosition = new Vector2(-316, -44); r.sizeDelta = new Vector2(340, 56);   // "처음 화면" 버튼 왼쪽
        var image = go.GetComponent<Image>();
        image.sprite = readyButton.image.sprite; image.type = readyButton.image.type; image.color = LobbyStyle.Accent;
        var button = go.GetComponent<Button>();
        button.colors = readyButton.colors; button.targetGraphic = image;
        button.onClick.AddListener(ShowOngoingRoom);
        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer));
        labelGo.transform.SetParent(go.transform, false);
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        if (startHintText != null) label.font = startHintText.font;
        label.text = "진행 중인 게임 대기실";
        label.fontSize = 22; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
        go.SetActive(false);
    }

    void RefreshRejoinTicket() { _hasTicket = Rejoin.TryLoadTicket(out _); }

    // ------------------------------------------------------------------ 진행 중인 게임 대기실 창
    GameObject _ongoingRoom;

    /// <summary>
    /// 다시 참가 표가 있을 때 그 방의 대기실 창을 띄운다 (방 코드·시작 인원·내 고유 아이템).
    /// 게임이 진행 중인 방은 들어가는 순간 그 게임에 연결되므로, 진짜 대기방 대신 이 창에서 다시 참가 / 방에서 나가기를 고른다.
    /// 게임 도중 ESC → 게임 종료로 나왔을 때, 연결이 끊겼을 때, 게임을 껐다 켰을 때(표는 3시간 보관) 뜬다.
    /// </summary>
    void ShowOngoingRoom()
    {
        if (_busy || _session != null || !mainPanel.activeSelf) return;   // 방 목록 화면에서만 (이미 방에 들어와 있으면 띄우지 않음)
        if (!Rejoin.TryLoadTicket(out var t)) { _hasTicket = false; HideOngoingRoom(); return; }
        HideOngoingRoom();

        var canvas = UiKit.NewCanvas("Ongoing Game Room", 50);
        _ongoingRoom = canvas.gameObject;
        UiKit.NewImage(canvas, "Dim", UiKit.Backdrop).rectTransform.Fill();
        var win = UiKit.NewImage(canvas, "Window", UiKit.Window);
        win.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 0));
        var accent = UiKit.NewImage(win.transform, "Accent", LobbyStyle.Accent);
        accent.rectTransform.anchorMin = new Vector2(0, 1); accent.rectTransform.anchorMax = Vector2.one;
        accent.rectTransform.pivot = new Vector2(0.5f, 1); accent.rectTransform.sizeDelta = new Vector2(0, 4);
        accent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var v = win.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(52, 52, 44, 44); v.spacing = 16;
        v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        win.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        void Line(Component c, float h) => c.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        var title = UiKit.NewText(win.transform, "대기실 · 진행 중인 게임", 38, LobbyStyle.Text, TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        Line(title, 60);
        var kind = (UniqueItemKind)t.unique;
        string item = kind != UniqueItemKind.None ? UniqueItems.DisplayName(kind) : "없음";
        var info = UiKit.NewText(win.transform, $"방 코드 <b>{t.code}</b>    ·    시작 인원 {Mathf.Max(1, t.players)}명\n내 직업 <b>{item}</b>", 26, LobbyStyle.Text, TextAlignmentOptions.Center);
        Line(info, 80);
        var desc = UiKit.NewText(win.transform, "이 방의 게임이 아직 진행 중입니다.\n다시 참가하면 대원들이 있는 층의 A 계단에서 이어서 합니다.\nHP는 나올 때 그대로, 가지고 있던 물건은 나온 자리에 떨어져 있습니다.", 21, LobbyStyle.TextDim, TextAlignmentOptions.Center);
        Line(desc, 96);
        var rejoin = UiKit.NewButton(win.transform, "게임에 다시 참가", 28, () =>
        {
            if (_busy) return;
            HideOngoingRoom();
            _ = RejoinAsync();
        });
        UiKit.SetColor(rejoin, LobbyStyle.Accent);
        Line(rejoin, 76);
        var leave = UiKit.NewButton(win.transform, "방에서 나가기", 26, () =>
        {
            if (_busy) return;
            Rejoin.ClearTicket();
            _hasTicket = false;
            HideOngoingRoom();
            SetStatus("방에서 나왔습니다. 다른 방을 만들거나 목록에서 들어갈 수 있습니다.");
        });
        Line(leave, 64);
        var close = UiKit.NewButton(win.transform, "닫기 (방 목록·코드로 다른 방 들어가기)", 22, () =>
        {
            HideOngoingRoom();
            SetStatus("나중에 오른쪽 위 '진행 중인 게임 대기실'에서 다시 열 수 있습니다. 다른 방에 들어가면 이 게임에는 다시 참가할 수 없습니다.");
        });
        UiKit.SetColor(close, LobbyStyle.ButtonDark);
        Line(close, 54);
        var note = UiKit.NewText(win.transform, "방에서 나가면 이 게임에는 다시 들어갈 수 없습니다.\n게임을 껐다 켜도 나온 뒤 3시간 안에는 이 창에서 다시 참가할 수 있습니다.", 18, LobbyStyle.TextDim, TextAlignmentOptions.Center);
        Line(note, 56);
    }

    void HideOngoingRoom()
    {
        if (_ongoingRoom != null) Destroy(_ongoingRoom);
        _ongoingRoom = null;
    }

    /// <summary>
    /// 다시 참가 표의 방 코드로 들어간다. 게임이 진행 중이면 그 층으로, 이미 끝나 대기방이면 대기방으로.
    ///  - 강제 종료로 방에 내 예전 자리가 남아 있으면 먼저 비운다 (같은 플레이어 ID라 그대로 두면 들어가지 못함)
    ///  - 방이 가득 찼다는 등 일시적인 실패는 45초 동안 다시 시도하고, 그래도 안 되면 표는 남겨 두어 나중에 다시 누를 수 있다
    ///  - 방이 없어졌을 때만 표를 지운다
    /// </summary>
    async Task RejoinAsync()
    {
        if (_busy) return;
        if (!Rejoin.TryLoadTicket(out var ticket)) { _hasTicket = false; SetStatus("다시 들어갈 게임이 없습니다.", true); return; }
        SaveNickname(null);
        await RunBusy("진행 중인 게임에 다시 들어가는 중...", async () =>
        {
            await LeaveStaleSessionsAsync();
            await ClearStaleMembershipAsync(ticket.sessionId);
            if (this == null) return;

            // MyPlayerProperties가 고유 아이템 선택을 비우므로, 먼저 만들고 나서 표의 값(고유 아이템 등)을 넣는다
            var properties = MyPlayerProperties(false);
            Rejoin.ApplyTicket(ticket);
            properties[KeyUnique] = new PlayerProperty(UniqueItems.Code(UniqueItems.LocalChoice), VisibilityPropertyOptions.Member);

            ISession session = null;
            Exception last = null;
            float giveUpAt = Time.realtimeSinceStartup + 45f;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    _gameStarting = true;   // 들어가자마자 게임 씬으로 넘어가므로 대기방 연결 끊김 처리는 하지 않음
                    Rejoin.PrepareNetwork(ticket.token);   // 방장이 이번 게임 명단과 맞춰 보고 들여보낸다
                    session = await MultiplayerService.Instance.JoinSessionByCodeAsync(ticket.code,
                        new JoinSessionOptions { PlayerProperties = properties });
                    break;
                }
                catch (Exception e)
                {
                    last = e;
                    _gameStarting = false;
                    Debug.LogWarning($"[Lobby] 다시 참가 실패 ({attempt}번째): {e.Message}");
                    await LeaveStaleSessionsAsync();   // 실패한 참가가 남긴 방 정보 정리
                    if (this == null) return;
                    if (RefusedByHost())
                    {
                        // 방장이 들이지 않음 = 내가 나가 있는 동안 게임이 끝나고 새 게임이 시작됨 → 이 표로는 들어갈 수 없다
                        Rejoin.ClearTicket(); _hasTicket = false; Rejoin.ResetLocalFlags();
                        SetStatus(Rejoin.GameInProgressReason, true);
                        return;
                    }
                    if (RoomGone(e))
                    {
                        Rejoin.ClearTicket(); _hasTicket = false; Rejoin.ResetLocalFlags();
                        if (this != null) SetStatus("다시 들어가지 못했습니다. 게임이 이미 끝났거나 방이 닫혔습니다.", true);
                        return;
                    }
                    if (this == null) return;
                    if (Time.realtimeSinceStartup > giveUpAt) break;
                    SetLoadingText($"진행 중인 게임에 다시 들어가는 중... ({attempt + 1}번째 시도)\n방장 컴퓨터가 예전 연결을 정리하는 중일 수 있습니다.");
                    await Task.Delay(4000);
                    if (this == null) return;
                    await ClearStaleMembershipAsync(ticket.sessionId);
                }
            }
            if (session == null)
            {
                // 표는 지우지 않는다 → "진행 중인 게임 대기실"에서 다시 누를 수 있다
                Rejoin.ResetLocalFlags();
                SetStatus("지금은 다시 들어가지 못했습니다. 잠시 후 오른쪽 위 '진행 중인 게임 대기실'에서 다시 눌러 주십시오. (" + FriendlyError(last) + ")", true);
                return;
            }

            string state = session.Properties.TryGetValue(KeyState, out var sp) ? sp.Value : "";
            if (state != "ingame")
            {
                // 그새 게임이 끝나 대기방이 됐다 → 그냥 방에 들어간다
                _gameStarting = false;
                Rejoin.ClearTicket(); _hasTicket = false; Rejoin.ResetLocalFlags();
                EnterRoom(session);
                AddSystemLine("게임이 이미 끝나 대기방으로 들어왔습니다.");
                return;
            }
            LoadingScreen.Subtitle = "진행 중인 게임에 다시 참가";
            LoadingScreen.BeginRejoin();
            Debug.Log("[Lobby] 진행 중인 게임에 다시 참가: 방장 화면의 층을 받는 중");
            _ = WatchRejoinAsync(session);
        });
    }

    /// <summary>방을 만들거나 들어가기 직전: 접속 허가 설정 + 내 다시 참가 표식 (Rejoin.PrepareNetwork)</summary>
    static void PrepareNet() => Rejoin.PrepareNetwork(Rejoin.TryLoadTicket(out var t) ? t.token : "");

    /// <summary>방금 방장이 진행 중인 게임이라며 접속을 거절했는지</summary>
    static bool RefusedByHost()
    {
        var nm = NetworkManager.Singleton;
        return nm != null && !nm.IsListening && nm.DisconnectReason == Rejoin.GameInProgressReason;
    }

    static bool RoomGone(Exception e)
    {
        if (e is SessionException se && (se.Error == SessionError.SessionNotFound || se.Error == SessionError.SessionDeleted)) return true;
        string m = e.Message ?? "";
        return m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 && m.IndexOf("allocation", StringComparison.OrdinalIgnoreCase) < 0;
    }

    /// <summary>
    /// 다시 참가한 뒤 게임 씬으로 넘어갈 때까지 지켜본다 (넘어가면 이 로비가 사라지므로 끝).
    ///  - 그새 게임이 끝나 방이 대기방이 됐으면 로딩 화면을 닫고 대기방을 보여준다
    ///  - 방장 컴퓨터에 연결하지 못했으면 방에서 나오고 표는 남겨 둔다
    /// </summary>
    async Task WatchRejoinAsync(ISession session)
    {
        float until = Time.realtimeSinceStartup + 150f;
        while (Time.realtimeSinceStartup < until)
        {
            await Task.Delay(500);
            if (this == null || FpsNetworkPlayer.Local != null) return;   // 게임 씬으로 넘어감 = 정상
            var nm = NetworkManager.Singleton;
            string state = "";
            try { state = session.Properties.TryGetValue(KeyState, out var sp) ? sp.Value : ""; } catch (Exception) { }
            if (state == "lobby" && nm != null && nm.IsListening)
            {
                LoadingScreen.Cancel();
                _gameStarting = false;
                Rejoin.ClearTicket(); _hasTicket = false; Rejoin.ResetLocalFlags();
                EnterRoom(session);
                AddSystemLine("게임이 끝나 대기방으로 들어왔습니다.");
                return;
            }
            if (nm == null || !nm.IsListening)
            {
                string reason = nm != null ? nm.DisconnectReason : "";
                Debug.LogWarning("[Lobby] 다시 참가: 방장 컴퓨터에 연결하지 못함 " + reason);
                LoadingScreen.Cancel();
                _gameStarting = false;
                Rejoin.ResetLocalFlags();
                // 방이 닫혔거나 새 게임이 이미 시작됨 → 이 표로는 다시 들어갈 수 없다
                bool gone = reason == Rejoin.RoomClosedReason || reason == Rejoin.GameInProgressReason;
                if (gone) { Rejoin.ClearTicket(); _hasTicket = false; }
                try { await session.LeaveAsync(); } catch (Exception) { }
                if (this == null) return;
                ReturnToMain(gone ? reason : "방장 컴퓨터에 연결하지 못했습니다. 잠시 후 다시 참가해 주십시오.");
                RefreshRejoinTicket();
                return;
            }
        }
    }

    /// <summary>제대로 나가지 못하고 남아 있는 예전 방 정보(이 PC 안)를 정리한다. 지금 대기방은 건드리지 않는다</summary>
    async Task LeaveStaleSessionsAsync()
    {
        List<ISession> stale;
        try { stale = new List<ISession>(MultiplayerService.Instance.Sessions.Values); }
        catch (Exception) { return; }
        foreach (var s in stale)
        {
            if (s == null || s == _session) continue;
            try
            {
                if (s.IsHost) await s.AsHost().DeleteAsync();
                else await s.LeaveAsync();
                Debug.Log("[Lobby] 남아 있던 예전 방 정보를 정리함: " + s.Id);
            }
            catch (Exception e) { Debug.LogWarning("[Lobby] 예전 방 정보 정리 경고: " + e.Message); }
        }
    }

    /// <summary>
    /// 강제 종료 등으로 서버에 내 예전 자리가 남아 있으면 비운다 (같은 플레이어 ID라 그대로는 다시 들어가지 못하거나 방이 가득 참).
    /// 방에 다시 연결만 하고(네트워크 없이) 바로 나온다.
    /// </summary>
    static async Task ClearStaleMembershipAsync(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;
        try
        {
            var joined = await MultiplayerService.Instance.GetJoinedSessionIdsAsync();
            if (joined == null || !joined.Contains(sessionId)) return;
            Debug.Log("[Lobby] 서버에 내 예전 자리가 남아 있음 → 비우고 다시 들어감");
            ISession old = null;
            foreach (var s in MultiplayerService.Instance.Sessions.Values) if (s != null && s.Id == sessionId) old = s;
            if (old == null)
            {
                Rejoin.PrepareNetwork(Rejoin.TryLoadTicket(out var t) ? t.token : "");
                old = await MultiplayerService.Instance.ReconnectToSessionAsync(sessionId);
            }
            await old.LeaveAsync();
        }
        catch (Exception e) { Debug.LogWarning("[Lobby] 예전 자리 비우기 경고: " + e.Message); }
    }

    /// <summary>코드·목록으로 들어간 방이 이미 게임 중이면: 다시 참가 표가 그 방 것이면 다시 참가, 아니면 나온다. true면 처리 끝</summary>
    async Task<bool> HandleInGameSessionAsync(ISession session)
    {
        string state = session.Properties.TryGetValue(KeyState, out var sp) ? sp.Value : "";
        if (state != "ingame") return false;
        if (Rejoin.TryLoadTicket(out var ticket) && ticket.sessionId == session.Id)
        {
            Rejoin.ApplyTicket(ticket);
            _gameStarting = true;
            try
            {
                // 방 정보의 고유 아이템도 표의 값으로 (게임이 끝나고 대기방에서 다시 고르지 않게)
                session.CurrentPlayer.SetProperty(KeyUnique, new PlayerProperty(UniqueItems.Code(UniqueItems.LocalChoice), VisibilityPropertyOptions.Member));
                await session.SaveCurrentPlayerDataAsync();
            }
            catch (Exception e) { Debug.LogWarning("[Lobby] 다시 참가: 고유 아이템 저장 경고 " + e.Message); }
            LoadingScreen.Subtitle = "진행 중인 게임에 다시 참가";
            LoadingScreen.BeginRejoin();
            return true;
        }
        try { await session.LeaveAsync(); } catch (Exception) { }
        SetStatus("이미 게임이 진행 중인 방입니다. 게임이 끝나면 들어갈 수 있습니다.", true);
        return true;
    }

    void BuildBackToStartButton()
    {
        var root = mainPanel != null ? mainPanel.transform.parent as RectTransform : null;
        if (root == null || readyButton == null) return;
        var go = new GameObject("BackToStartButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(root, false);
        _backToStart = go;
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(1, 1);
        r.anchoredPosition = new Vector2(-80, -44); r.sizeDelta = new Vector2(220, 56);
        var image = go.GetComponent<Image>();
        image.sprite = readyButton.image.sprite; image.type = readyButton.image.type; image.color = LobbyStyle.ButtonDark;
        var button = go.GetComponent<Button>();
        button.colors = readyButton.colors; button.targetGraphic = image;
        button.onClick.AddListener(() =>
        {
            if (_busy) return;
            SceneManager.LoadScene(StartMenu.SceneName);
        });
        var labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer));
        labelGo.transform.SetParent(go.transform, false);
        var label = labelGo.AddComponent<TextMeshProUGUI>();
        if (startHintText != null) label.font = startHintText.font;
        label.text = "← 처음 화면";
        label.fontSize = 22; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        var lr = label.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
    }

    static void ResizeBottom(Button button, float y, float height)
    {
        if (button == null) return;
        var r = (RectTransform)button.transform;
        r.offsetMin = new Vector2(r.offsetMin.x, y); r.offsetMax = new Vector2(r.offsetMax.x, y + height);
    }

    void UpdateUniquePicker()
    {
        if (_uniqueButtons == null) return;
        string myId = _session != null && AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : null;
        var me = _session != null && myId != null ? _session.GetPlayer(myId) : null;
        bool locked = _session == null || _busy || (!_session.IsHost && me != null && PlayerReady(me));   // 준비한 대원은 준비를 취소해야 바꿀 수 있다
        var kinds = UniqueItems.Selectable;
        for (int i = 0; i < kinds.Length; i++)
        {
            var owners = JobOwners(kinds[i]);
            int cap = UniqueItems.Capacity(kinds[i]);
            int count = owners != null ? owners.Count : 0;
            bool mine = _savingUnique ? kinds[i] == _pendingUnique : owners != null && myId != null && owners.Contains(myId);
            bool taken = !mine && count >= cap;
            string names = "";
            if (owners != null) foreach (var id in owners) if (id != myId) names += (names.Length > 0 ? "·" : "") + (_knownNames.TryGetValue(id, out var n) ? n : "대원");
            string sub = mine ? (_savingUnique ? "저장 중…" : "내 선택") + $" {count}/{cap}" : taken ? names : $"선택 가능 {count}/{cap}";
            _uniqueLabels[i].text = $"<b>{UniqueItems.DisplayName(kinds[i])}</b>\n<size=15><color=#{(mine ? "FFFFFF" : taken ? "8A949E" : "7FD6F0")}>{sub}</color></size>";
            _uniqueButtons[i].image.color = mine ? LobbyStyle.Accent : taken ? new Color(0.11f, 0.12f, 0.14f) : LobbyStyle.ButtonDark;
            _uniqueButtons[i].interactable = !locked && !taken;
        }
    }

    async Task PickUniqueAsync(UniqueItemKind kind)
    {
        if (_session == null || _busy) return;
        string myId = AuthenticationService.Instance.PlayerId;
        var me = _session.GetPlayer(myId);
        if (!_session.IsHost && me != null && PlayerReady(me))
        {
            SetStatus("준비를 취소해야 직업을 바꿀 수 있습니다.", true);
            return;
        }
        var current = _savingUnique ? _pendingUnique : me != null ? PlayerUnique(me) : UniqueItemKind.None;
        var next = current == kind ? UniqueItemKind.None : kind;   // 같은 버튼을 다시 누르면 선택 취소
        if (next != UniqueItemKind.None && JobFullFor(next, myId))
        {
            SetStatus($"'{UniqueItems.DisplayName(next)}' 직업 자리가 이미 찼습니다 (정원 {UniqueItems.Capacity(next)}명).", true);
            return;
        }
        if (next != UniqueItemKind.None) SetStatus($"직업 '{UniqueItems.DisplayName(next)}' · {UniqueItems.Description(next)} (게임에서 1번 키)");
        else SetStatus("직업 선택을 취소했습니다.");
        await SaveUniqueAsync(next, false);
    }

    /// <summary>내 고유 아이템을 방 정보에 저장한다. clearReady면 준비도 함께 푼다 (선택이 지워졌을 때)</summary>
    async Task SaveUniqueAsync(UniqueItemKind kind, bool clearReady)
    {
        var session = _session;
        if (session == null) return;
        _pendingUnique = kind;
        _pendingClearReady |= clearReady;
        _uniqueRevision++;
        if (_savingUnique && _uniqueSaveSession == session)
        {
            UpdateRoomButtons();
            return; // The in-flight writer will send the most recent choice next.
        }
        var confirmed = UniqueItems.LocalChoice;
        _uniqueSaveSession = session;
        _savingUnique = true;
        UpdateRoomButtons();
        try
        {
            while (_session == session && _uniqueSaveSession == session)
            {
                int revision = _uniqueRevision;
                var choice = _pendingUnique;
                bool resetReady = _pendingClearReady;
                _pendingClearReady = false;
                try
                {
                    session.CurrentPlayer.SetProperty(KeyUnique, new PlayerProperty(UniqueItems.Code(choice), VisibilityPropertyOptions.Member));
                    if (resetReady && !session.IsHost)
                        session.CurrentPlayer.SetProperty(KeyReady, new PlayerProperty("0", VisibilityPropertyOptions.Member));
                    await session.SaveCurrentPlayerDataAsync();
                    if (this == null || _session != session || _uniqueSaveSession != session) return;
                    confirmed = choice;
                    UniqueItems.LocalChoice = choice;
                }
                catch (Exception e)
                {
                    if (this == null || _session != session || _uniqueSaveSession != session) return;
                    if (revision == _uniqueRevision)
                    {
                        // SetProperty changes the local SDK object before the request succeeds.
                        session.CurrentPlayer.SetProperty(KeyUnique, new PlayerProperty(UniqueItems.Code(confirmed), VisibilityPropertyOptions.Member));
                        SetStatus(FriendlyError(e), true);
                        break;
                    }
                    _pendingClearReady |= resetReady;
                }
                if (revision == _uniqueRevision) break;
            }
        }
        finally
        {
            if (this != null && _session == session && _uniqueSaveSession == session)
            {
                _savingUnique = false;
                _uniqueSaveSession = null;
                RefreshRoom();
            }
        }
    }

    async Task ToggleReadyAsync()
    {
        if (_session == null || _session.IsHost || _busy || _savingUnique) return;
        var me = _session.GetPlayer(AuthenticationService.Instance.PlayerId);
        bool next = !(me != null && PlayerReady(me));
        if (next && (me == null || PlayerUnique(me) == UniqueItemKind.None))
        {
            SetStatus("먼저 직업을 하나 골라 주십시오.", true);
            return;
        }
        readyButton.interactable = false;
        try
        {
            _session.CurrentPlayer.SetProperty(KeyReady, new PlayerProperty(next ? "1" : "0", VisibilityPropertyOptions.Member));
            await _session.SaveCurrentPlayerDataAsync();
            RefreshRoom();
        }
        catch (Exception e)
        {
            SetStatus(FriendlyError(e), true);
        }
        finally
        {
            readyButton.interactable = true;
        }
    }

    async Task KickAsync(string playerId)
    {
        if (_session == null || !_session.IsHost) return;
        string name = _knownNames.TryGetValue(playerId, out var n) ? n : "대원";
        try
        {
            await _session.AsHost().RemovePlayerAsync(playerId);
            AddSystemLine($"{name} 님을 내보냈습니다.");
        }
        catch (Exception e)
        {
            SetStatus(FriendlyError(e), true);
        }
    }

    async Task StartGameAsync()
    {
        string selectedScene = FloorTransition.SceneFor(GameSettings.DemoStartFloor2 ? 2 : 5);
        if (_session == null || !_session.IsHost || _busy) return;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || nm.SceneManager == null)
        {
            SetStatus("네트워크가 아직 준비되지 않았습니다. 잠시 후 다시 시도해 주십시오.", true);
            return;
        }
        if (!Application.CanStreamedLevelBeLoaded(selectedScene))
        {
            SetStatus($"'{selectedScene}' 씬이 빌드 설정에 없습니다.", true);
            return;
        }
        if (_session.PlayerCount < MinPlayersToStart)
        {
            SetStatus($"대원이 {MinPlayersToStart}명 이상 있어야 시작할 수 있습니다.", true);
            return;
        }
        if (_savingUnique || !AllPickedUniqueItems(out _))
        {
            SetStatus("모든 대원이 정원 안에서 직업을 골라야 시작할 수 있습니다 (전투 2 · 스캔 1 · 힐러 1).", true);
            return;
        }
        var hostPlayer = _session.GetPlayer(AuthenticationService.Instance.PlayerId);
        if (hostPlayer != null) UniqueItems.LocalChoice = PlayerUnique(hostPlayer);
        Rejoin.ResetLocalFlags();

        await RunBusy("게임을 시작하는 중...", async () =>
        {
            _gameStarting = true;
            // 인원별 밸런스는 게임을 시작할 때의 인원으로 정하고, 도중에 누가 나가도 바꾸지 않는다 (다시 들어올 수 있으므로)
            GameBalance.StartPlayers = Mathf.Clamp(nm.ConnectedClientsIds.Count, 1, 4);
            LoadingScreen.Show();   // 방장은 누르자마자 로딩 화면
            if (chat != null) chat.AnnounceGameStart(true, GameBalance.StartPlayers);   // 참가자도 바로 로딩 화면 (씬 불러오기 신호는 방장 로딩이 끝나야 옴)
            try
            {
                var host = _session.AsHost();
                // 시작 후에는 방 목록에서 숨기고(비공개) 잠그지는 않는다 → 나갔던 대원이 참가 코드로 다시 들어올 수 있다 (Rejoin)
                // 처음 보는 사람이 코드로 들어오면 방장이 내보낸다 (Rejoin.ServerRegister)
                s_privateBeforeGame = _session.IsPrivate;
                host.IsPrivate = true;
                host.IsLocked = false;
                host.SetProperty(KeyState, new SessionProperty("ingame", VisibilityPropertyOptions.Public));
                await host.SavePropertiesAsync();
                VoidLast.Monster.AdaptiveChaseDirector.NewGame();
                Rejoin.ServerBeginGame();
                Rejoin.NewToken();

                if (chat != null) chat.SendSystem("게임을 시작합니다!");
                var status = nm.SceneManager.LoadScene(selectedScene, LoadSceneMode.Single);
                if (status != SceneEventProgressStatus.Started)
                {
                    _gameStarting = false;
                    host.IsLocked = false;
                    host.IsPrivate = s_privateBeforeGame;
                    host.SetProperty(KeyState, new SessionProperty("lobby", VisibilityPropertyOptions.Public));
                    await host.SavePropertiesAsync();
                    throw new Exception($"씬 전환 실패: {status}");
                }
            }
            catch
            {
                _gameStarting = false;
                LoadingScreen.Cancel();
                if (chat != null) chat.AnnounceGameStart(false);
                throw;
            }
        });
    }

    async Task LeaveRoomAsync()
    {
        if (_session == null) return;
        await RunBusy("방에서 나가는 중...", async () =>
        {
            await LeaveSilentlyAsync();
            ReturnToMain("방에서 나왔습니다.");
        });
    }

    async Task LeaveSilentlyAsync()
    {
        var s = _session;
        if (s == null) return;
        _leaving = true;
        UnbindSession();
        _session = null;
        try
        {
            if (s.IsHost) await s.AsHost().DeleteAsync();   // 방장이 나가면 방을 닫는다
            else await s.LeaveAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Lobby] 나가기 처리 중 오류(무시): {e.Message}");
        }
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();
    }

    void ReturnToMain(string message)
    {
        if (VoiceChatService.Exists) VoiceChatService.Instance.LeaveLobby();
        UnbindSession();
        _session = null;
        _gameStarting = false;
        ShowPanel(mainPanel);
        SetStatus(message);
        _nextListRefresh = 0f;
    }

    void CopyCode()
    {
        if (_session == null || string.IsNullOrEmpty(_session.Code)) return;
        GUIUtility.systemCopyBuffer = _session.Code;
        SetStatus($"참가 코드 {_session.Code}를 복사했습니다.");
    }

    // ------------------------------------------------------------------ voice
    void ToggleMic()
    {
        var voice = VoiceChatService.Instance;
        voice.SetMicMuted(!voice.MicMuted);
        RefreshVoice();
    }

    /// <summary>대기방 카드마다 말하는 중 표시 + 마이크 버튼/연결 상태 갱신</summary>
    void RefreshVoice()
    {
        if (!VoiceChatService.Exists) return;
        var voice = VoiceChatService.Instance;
        string channel = voice.LobbyChannel;
        bool inChannel = voice.IsInChannel(channel);
        string myId = voice.MyPlayerId;
        for (int i = 0; i < slots.Length && i < _slotPlayerIds.Length; i++)
        {
            string id = _slotPlayerIds[i];
            if (string.IsNullOrEmpty(id)) { slots[i].SetVoice(false, false, false); continue; }
            bool me = id == myId;
            bool connected = inChannel && voice.IsConnected(channel, id);
            bool speaking = connected && voice.IsSpeaking(channel, id) && !(me && voice.MicMuted);
            slots[i].SetVoice(connected, speaking, me && voice.MicMuted);
        }
        if (micButtonText != null) micButtonText.text = voice.MicMuted ? "마이크 켜기" : "마이크 끄기";
        if (micButton != null) micButton.image.color = voice.MicMuted ? LobbyStyle.Accent : LobbyStyle.ButtonDark;
        if (voiceStatusText != null)
        {
            if (inChannel) { voiceStatusText.text = voice.MicMuted ? "음성 연결됨 · 마이크 꺼짐" : "음성 연결됨 · 말하면 대원에게 들립니다"; voiceStatusText.color = voice.MicMuted ? LobbyStyle.TextDim : LobbyStyle.Ready; }
            else if (voice.State == VoiceChatService.Status.Error) { voiceStatusText.text = "음성 연결 실패"; voiceStatusText.color = LobbyStyle.Error; }
            else { voiceStatusText.text = "음성 연결 중..."; voiceStatusText.color = LobbyStyle.TextDim; }
        }
    }

    // ------------------------------------------------------------------ chat
    void SendChat()
    {
        string text = chatInput.text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (text.Length > 60) text = text.Substring(0, 60);
        chatInput.text = "";
        chatInput.ActivateInputField();
        if (chat == null || !chat.IsSpawned)
        {
            AddSystemLine("아직 채팅에 연결되지 않았습니다.");
            return;
        }
        chat.Send(Nickname, text);
    }

    void OnChatMessage(string sender, string text, bool system)
    {
        if (system) AddSystemLine(text);
        else AddLine($"<color=#E0443A><b>{Escape(sender)}</b></color>  {Escape(text)}");
    }

    /// <summary>참가자: 방장이 게임 시작을 누르면 바로 로딩 화면을 띄운다 (실패하면 닫는다)</summary>
    void OnGameStartChanged(bool starting)
    {
        if (_session == null || _session.IsHost) return;   // 방장은 StartGameAsync에서 직접 처리
        if (starting)
        {
            _gameStarting = true;
            Rejoin.ResetLocalFlags();
            Rejoin.NewToken();
            Rejoin.SaveTicket(_session, GameBalance.StartPlayers);   // 연결이 끊겨도 다시 들어올 수 있게
            LoadingScreen.Show();
        }
        else
        {
            _gameStarting = false;
            LoadingScreen.Cancel();
            SetStatus("방장이 게임을 시작하지 못했습니다. 잠시 후 다시 시도하십시오.", true);
        }
    }

    void AddSystemLine(string text) => AddLine($"<color=#7FA7B8>{text}</color>");

    void AddLine(string line)
    {
        _chatLines.Enqueue(line);
        while (_chatLines.Count > 50) _chatLines.Dequeue();
        chatLogText.text = string.Join("\n", _chatLines);
        Canvas.ForceUpdateCanvases();
        if (chatScroll != null) chatScroll.verticalNormalizedPosition = 0f;
    }

    static string Escape(string s) => s.Replace("<", "‹").Replace(">", "›");

    // ------------------------------------------------------------------ helpers
    void ShowPanel(GameObject panel)
    {
        mainPanel.SetActive(panel == mainPanel);
        roomPanel.SetActive(panel == roomPanel);
        if (panel != mainPanel) createPanel.SetActive(false);
    }

    async Task RunBusy(string message, Func<Task> action)
    {
        if (_busy) return;
        SetBusy(true, message);
        try
        {
            await action();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Lobby] {message} 실패:\n{e}");
            SetStatus(FriendlyError(e), true);
            if (_session == null) ShowPanel(mainPanel);
        }
        finally
        {
            SetBusy(false);
            if (_session != null) UpdateRoomButtons();
        }
    }

    void SetBusy(bool busy, string message = null)
    {
        _busy = busy;
        if (loadingOverlay != null) loadingOverlay.SetActive(busy);
        if (busy && message != null) SetLoadingText(message);
    }

    void SetLoadingText(string message)
    {
        if (loadingText != null) loadingText.text = message;
    }

    void SetStatus(string message, bool error = false)
    {
        if (statusText == null) return;
        statusText.text = message;
        statusText.color = error ? LobbyStyle.Error : LobbyStyle.TextDim;
    }

    static string FriendlyError(Exception e)
    {
        if (RefusedByHost()) return "이미 게임이 진행 중인 방입니다. 게임이 끝나면 들어갈 수 있습니다.";
        if (e is SessionException se)
        {
            switch (se.Error)
            {
                case SessionError.SessionNotFound: return "방을 찾을 수 없습니다. 코드가 맞는지 확인해 주십시오.";
                case SessionError.SessionDeleted: return "이미 닫힌 방입니다.";
                case SessionError.Forbidden: return "들어갈 수 없는 방입니다. (가득 찼거나 이미 시작했습니다)";
                case SessionError.RateLimitExceeded: return "요청이 너무 많습니다. 잠시 후 다시 시도해 주십시오.";
                case SessionError.NotAuthorized: return "로그인이 만료되었습니다. 게임을 다시 실행해 주십시오.";
                case SessionError.NetworkManagerNotInitialized:
                case SessionError.NetworkManagerStartFailed:
                case SessionError.NetworkSetupFailed: return "네트워크를 시작하지 못했습니다. 다시 시도해 주십시오.";
            }
            return $"오류: {se.Error}";
        }
        string m = e.Message ?? "";
        if (m.Contains("full", StringComparison.OrdinalIgnoreCase)) return "방이 가득 찼습니다.";
        if (m.Contains("not found", StringComparison.OrdinalIgnoreCase)) return "방을 찾을 수 없습니다.";
        return "문제가 생겼습니다: " + (m.Length > 80 ? m.Substring(0, 80) + "..." : m);
    }
}

/// <summary>로비 UI 공통 색상.</summary>
public static class LobbyStyle
{
    public static readonly Color Accent = new Color(0.878f, 0.267f, 0.227f);      // #E0443A
    public static readonly Color AccentDark = new Color(0.45f, 0.12f, 0.1f);
    public static readonly Color Panel = new Color(0.07f, 0.085f, 0.105f, 0.92f);
    public static readonly Color PanelLight = new Color(0.12f, 0.14f, 0.17f, 0.95f);
    public static readonly Color ButtonDark = new Color(0.17f, 0.19f, 0.23f);
    public static readonly Color Text = new Color(0.93f, 0.95f, 0.97f);
    public static readonly Color TextDim = new Color(0.6f, 0.66f, 0.72f);
    public static readonly Color Ready = new Color(0.31f, 0.82f, 0.52f);
    public static readonly Color Error = new Color(1f, 0.45f, 0.4f);
}
