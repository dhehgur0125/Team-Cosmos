using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 로비의 NetworkManager에 붙는다 (NetworkManager와 함께 DontDestroyOnLoad로 유지).
/// 로비에서는 플레이어 캐릭터를 만들지 않고, 방장이 게임 씬을 불러오면
/// 모든 대원의 씬 로드가 끝난 시점에 서버가 플레이어 프리팹을 스폰한다.
/// 게임 씬에 따로 놓인 NetworkManager가 있으면 비활성화해서 충돌을 막는다.
/// </summary>
[RequireComponent(typeof(NetworkManager))]
public class LobbyPlayerSpawner : MonoBehaviour
{
    [Serializable]
    public class ScenePlayerPrefab
    {
        public string sceneName;
        public GameObject prefab;
    }

    [Tooltip("게임 씬에서 대원마다 스폰할 플레이어 프리팹 (NetworkPrefabs 목록에 있어야 함)")]
    public GameObject playerPrefab;
    [Tooltip("씬마다 다른 플레이어 프리팹을 쓸 때 (예: Stage2_Ship → VOID_LAST_FPS_Network). 목록에 없는 씬은 playerPrefab 사용")]
    public ScenePlayerPrefab[] scenePlayerPrefabs;
    public string lobbySceneName = "Lobby";
    [Tooltip("이 이름이 들어간 오브젝트를 스폰 지점으로 사용 (예: PlayerStart, PlayerSpawn)")]
    public string[] spawnPointKeywords = { "PlayerSpawn", "PlayerStart" };
    [Tooltip("스폰 지점이 하나뿐일 때 대원끼리 띄우는 간격(m)")]
    public float spacing = 2f;
    [Tooltip("대원끼리 최소 간격(m). 스폰 지점이 이보다 가까우면 옆·뒤의 빈 바닥으로 옮긴다 (첫 화면에 동료 헬멧이 걸리지 않게)")]
    public float minSeparation = 1.8f;

    NetworkManager _nm;
    bool _hooked;

    /// <summary>층 이동 때: 이 이름이 들어간 지점에 먼저 스폰 (예: "Arrival_A" = 계단 A 문 앞). null이면 기본 키워드</summary>
    public static string[] KeywordOverride;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { KeywordOverride = null; }

    void Awake()
    {
        _nm = GetComponent<NetworkManager>();
        _nm.OnServerStarted += OnServerStarted;
        _nm.OnServerStopped += OnServerStopped;
        _nm.OnClientDisconnectCallback += OnClientLeft;
        SceneManager.sceneLoaded += OnUnitySceneLoaded;
    }

    /// <summary>
    /// 방장: 게임 중 대원이 나가면 다시 참가 명단에 기록한다. 층 씬의 Stage2NetworkBootstrap도 같은 일을 하지만,
    /// 층을 옮기는 사이(예전 층 씬은 내려가고 새 층은 아직)에 나가면 아무도 기록하지 않아 HP·세션 자리 정리가 빠졌다.
    /// (Rejoin.ServerClientLeft는 두 번 불려도 한 번만 처리)
    /// </summary>
    void OnClientLeft(ulong clientId)
    {
        if (_nm == null || !_nm.IsServer || clientId == NetworkManager.ServerClientId) return;
        if (SceneManager.GetActiveScene().name == lobbySceneName) return;
        Rejoin.ServerClientLeft(clientId);
    }

    void OnDestroy()
    {
        if (_nm != null)
        {
            _nm.OnServerStarted -= OnServerStarted;
            _nm.OnServerStopped -= OnServerStopped;
            _nm.OnClientDisconnectCallback -= OnClientLeft;
            if (_hooked && _nm.SceneManager != null) { _nm.SceneManager.OnLoadEventCompleted -= OnLoadEventCompleted; _nm.SceneManager.OnSynchronizeComplete -= OnSynchronizeComplete; }
        }
        SceneManager.sceneLoaded -= OnUnitySceneLoaded;
    }

    void OnServerStarted()
    {
        if (_hooked || _nm.SceneManager == null) return;
        _nm.SceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
        _nm.SceneManager.OnSynchronizeComplete += OnSynchronizeComplete;
        _hooked = true;
    }

    void OnServerStopped(bool wasHost)
    {
        if (_hooked && _nm.SceneManager != null) { _nm.SceneManager.OnLoadEventCompleted -= OnLoadEventCompleted; _nm.SceneManager.OnSynchronizeComplete -= OnSynchronizeComplete; }
        _hooked = false;
    }

    void OnLoadEventCompleted(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
    {
        var prefab = PrefabFor(sceneName);
        if (!_nm.IsServer || sceneName == lobbySceneName || prefab == null) return;

        var points = FindSpawnPoints(sceneName);
        int index = 0;
        Physics.SyncTransforms();
        var taken = TakenPositions();
        foreach (ulong clientId in _nm.ConnectedClientsIds)
        {
            if (_nm.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null) continue;

            Vector3 pos; Quaternion rot;
            if (points.Count > 0)
            {
                var p = points[index % points.Count];
                pos = p.position + p.right * (spacing * (index / points.Count));
                rot = p.rotation;
            }
            else
            {
                pos = prefab.transform.position + Vector3.right * (spacing * index);
                rot = prefab.transform.rotation;
            }

            pos = SpreadOut(pos, rot, taken);
            taken.Add(pos);
            var go = Instantiate(prefab, pos, rot);
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            Debug.Log($"[Lobby] {sceneName}: Client {clientId} 플레이어 스폰 @ {pos}");
            index++;
        }
        if (timedOut != null && timedOut.Count > 0)
            Debug.LogWarning($"[Lobby] 씬 로드 시간 초과 대원 {timedOut.Count}명");
    }

    /// <summary>
    /// 게임 도중 들어온 대원(재접속): 방장 화면의 층을 다 받은 뒤 그 층의 A 계단 도착 지점(없으면 시작 지점)에 대원을 만든다.
    /// 로비에서 방에 들어온 경우(지금 씬이 로비)는 아무것도 하지 않는다.
    /// </summary>
    void OnSynchronizeComplete(ulong clientId)
    {
        if (!_nm.IsServer) return;
        string sceneName = SceneManager.GetActiveScene().name;
        var prefab = PrefabFor(sceneName);
        if (sceneName == lobbySceneName || prefab == null) return;
        if (_nm.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null) return;
        if (FloorTransition.Instance != null && FloorTransition.Instance.IsMoving) return;   // 층을 옮기는 중이면 다음 층 불러오기 때 함께 만들어진다

        var saved = KeywordOverride;
        KeywordOverride = new[] { "Arrival_A" };
        var points = FindSpawnPoints(sceneName);
        KeywordOverride = saved;
        int index = (int)(clientId % 4);
        Vector3 pos = points.Count > 0 ? points[index % points.Count].position : prefab.transform.position;
        Quaternion rot = points.Count > 0 ? points[index % points.Count].rotation : prefab.transform.rotation;
        Physics.SyncTransforms();
        pos = SpreadOut(pos, rot, TakenPositions());
        var go = Instantiate(prefab, pos, rot);
        go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
        Debug.Log($"[Lobby] {sceneName}: 게임 도중 들어온 Client {clientId} 플레이어 스폰 @ {pos}");
    }

    // ------------------------------------------------------------------ 대기실로 옮기기 전 정리 (에디터 전용)
    /// <summary>
    /// 에디터 전용: 대기실로 옮기기 직전에 대원들을 먼저 지운다. 지운 대원이 있으면 true → 다음 프레임에 다시 불러 false일 때 씬을 옮긴다.
    /// NGO는 씬을 옮길 때 대원 삭제와 씬 불러오기를 같은 프레임에 하는데, 에디터에서는 모델(SkinnedMeshRenderer) 삭제와
    /// 불러오기 작업이 서로를 기다리다 완전히 멈춘다(유니티 AssetChangedNotifier). 빌드에는 그 기능이 없어 아무것도 하지 않는다.
    /// </summary>
    public static bool ClearPlayersBeforeLobby(NetworkManager nm)
    {
#if UNITY_EDITOR
        if (nm == null || !nm.IsServer) return false;
        bool any = false;
        foreach (var c in new List<NetworkClient>(nm.ConnectedClientsList))
        {
            if (c == null || c.PlayerObject == null || !c.PlayerObject.IsSpawned) continue;
            c.PlayerObject.Despawn(true);
            any = true;
        }
        return any;
#else
        return false;
#endif
    }

    // ------------------------------------------------------------------ 대원끼리 띄우기
    /// <summary>이미 스폰된 대원 위치 (다시 참가한 대원이 남의 자리에 겹치지 않게)</summary>
    List<Vector3> TakenPositions()
    {
        var list = new List<Vector3>();
        foreach (var c in _nm.ConnectedClientsList)
            if (c != null && c.PlayerObject != null) list.Add(c.PlayerObject.transform.position);
        return list;
    }

    /// <summary>
    /// 스폰 자리가 다른 대원과 minSeparation보다 가까우면, 같은 방향을 본 채로 옆 → 비스듬한 뒤 → 뒤 → 앞 순서로
    /// 서 있을 수 있는 빈 바닥(바닥 높이가 같고, 몸이 벽·소품에 안 겹치고, 원래 자리에서 벽 없이 이어진 곳)을 찾는다.
    /// 앞쪽은 마지막: 동료가 내 앞에 서면 첫 화면을 가린다. 못 찾으면 원래 자리.
    /// </summary>
    Vector3 SpreadOut(Vector3 pos, Quaternion rot, List<Vector3> taken)
    {
        if (FarFrom(pos, taken, minSeparation)) return pos;
        Vector3 right = rot * Vector3.right, back = rot * Vector3.back;
        right.y = 0; back.y = 0; right.Normalize(); back.Normalize();
        var dirs = new[]
        {
            right, -right, (right + back).normalized, (-right + back).normalized, back,
            (right - back).normalized, (-right - back).normalized, -back,
        };
        for (float r = minSeparation; r <= minSeparation * 2.6f; r += 0.4f)
            foreach (var d in dirs)
            {
                var c = pos + d * r;
                if (!FarFrom(c, taken, minSeparation)) continue;
                if (Standable(pos, c, out var at)) return at;
            }
        Debug.LogWarning($"[Lobby] 스폰 자리 {pos} 둘레에 띄울 빈 바닥이 없어 그대로 씀");
        return pos;
    }

    static bool FarFrom(Vector3 p, List<Vector3> taken, float min)
    {
        foreach (var t in taken)
        {
            var d = t - p; d.y = 0;
            if (Mathf.Abs(t.y - p.y) < 2f && d.sqrMagnitude < min * min * 0.95f) return false;
        }
        return true;
    }

    static bool Standable(Vector3 from, Vector3 c, out Vector3 at)
    {
        at = c;
        const int mask = Physics.DefaultRaycastLayers;
        if (!Physics.Raycast(c + Vector3.up * 1.2f, Vector3.down, out var hit, 2.6f, mask, QueryTriggerInteraction.Ignore)) return false;
        if (Mathf.Abs(hit.point.y - from.y) > 0.45f || hit.normal.y < 0.8f) return false;   // 계단·소품 위가 아닌 같은 높이 바닥
        at = hit.point + Vector3.up * 0.03f;
        if (Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.55f, 0.38f, mask, QueryTriggerInteraction.Ignore)) return false;
        if (Physics.Linecast(from + Vector3.up * 1.0f, at + Vector3.up * 1.0f, mask, QueryTriggerInteraction.Ignore)) return false;   // 벽·문 너머
        return true;
    }

    GameObject PrefabFor(string sceneName)
    {
        if (scenePlayerPrefabs != null)
            foreach (var entry in scenePlayerPrefabs)
                if (entry != null && entry.prefab != null && !string.IsNullOrEmpty(entry.sceneName) && sceneName.StartsWith(entry.sceneName)) return entry.prefab;   // Stage2_Ship → Stage2_Ship_1f~5f
        return playerPrefab;
    }

    List<Transform> FindSpawnPoints(string sceneName)
    {
        var list = new List<Transform>();
        var scene = SceneManager.GetSceneByName(sceneName);
        if (!scene.IsValid()) return list;
        // 키워드 순서가 우선순위: 앞 키워드(예: PlayerSpawn)로 찾은 지점이 있으면 뒤 키워드(PlayerStart 맵 마커)는 쓰지 않는다
        var keys = new List<string>();
        if (KeywordOverride != null) keys.AddRange(KeywordOverride);
        keys.AddRange(spawnPointKeywords);
        foreach (var k in keys)
        {
            if (string.IsNullOrEmpty(k)) continue;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.Contains(k)) list.Add(t);
            if (list.Count > 0) break;
        }
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }

    void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == lobbySceneName) return;
        // 게임 씬(예: Stage2_Ship_5f)에 따로 놓인 NetworkManager는 로비에서 넘어왔을 때 쓰지 않는다.
        // (NetworkManager는 OnEnable에서 스스로 DontDestroyOnLoad로 옮겨지므로 전체에서 찾는다)
        foreach (var other in FindObjectsByType<NetworkManager>(FindObjectsInactive.Exclude))
        {
            if (other == _nm || other == NetworkManager.Singleton) continue;
            Debug.Log($"[Lobby] 게임 씬의 중복 NetworkManager '{other.name}' 비활성화");
            other.gameObject.SetActive(false);
        }
    }
}
