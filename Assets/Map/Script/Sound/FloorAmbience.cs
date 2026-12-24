/* [ 코드 설명 ] 층별 배경음과 멀리서 들리는 울음·쇠 울림. 층 씬(Stage2_Ship_1f~5f)을 불러오면 저절로 켜지고 나가면 꺼집니다.
   크기는 설정의 '배경음'을 따릅니다. 5층은 몬스터가 없는 배우는 층이라 먼 울음이 없습니다. */
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class FloorAmbience : MonoBehaviour
{
    const float CryMinSeconds = 60f, CryMaxSeconds = 120f;
    static FloorAmbience _current;
    int _floor;
    float _nextCry;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        _current = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static int FloorOf(string scene)
    {
        const string prefix = "Stage2_Ship_";
        return scene.StartsWith(prefix) && scene.Length == prefix.Length + 2 && scene[scene.Length - 1] == 'f' ? scene[prefix.Length] - '0' : 0;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive) return;   // 에디터에서 바로 실행한 첫 씬은 Single이 아닌 다른 값으로 온다
        if (!GameOverScreen.IsShowing) GameSounds.StopMusic(1.5f);
        int floor = FloorOf(scene.name);
        if (floor < 1 || floor > 5) return;   // 이전 층 배경음은 그 씬과 함께 사라졌다
        GameSounds.Warm();
        var go = new GameObject("Floor Ambience");
        SceneManager.MoveGameObjectToScene(go, scene);
        _current = go.AddComponent<FloorAmbience>();
        _current._floor = floor;
    }

    void Start()
    {
        var sound = _floor == 5 ? GameSound.Ambience5F : _floor == 4 ? GameSound.Ambience4F : _floor == 3 ? GameSound.Ambience3F
            : _floor == 2 ? GameSound.Ambience2F : GameSound.Ambience1F;
        var e = GameSounds.Get(sound);
        for (int i = 0; e != null && i < e.clips.Length; i++)
        {
            var loop = GameSounds.Loop(sound, transform, false, AudioCategory.Music, i);
            loop.FadeSeconds = 5f;
            loop.On = true;
        }
        _nextCry = Time.time + Random.Range(CryMinSeconds, CryMaxSeconds);
    }

    void Update()
    {
        if (_floor == 5 || Time.time < _nextCry) return;
        _nextCry = Time.time + Random.Range(CryMinSeconds, CryMaxSeconds);
        if (GameSounds.Music == null && !GameOverScreen.IsShowing) Cry();
    }

    /// <summary>듣는 사람에게서 30m쯤 떨어진 무작위 방향에서 한 번</summary>
    public static void Cry()
    {
        var cam = Camera.main;
        if (cam == null) return;
        float angle = Random.Range(0f, Mathf.PI * 2f);
        GameSounds.PlayAt(GameSound.DistantCry, cam.transform.position + new Vector3(Mathf.Cos(angle), 0.1f, Mathf.Sin(angle)) * Random.Range(26f, 36f));
    }
}
