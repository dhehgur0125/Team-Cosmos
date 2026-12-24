/* [ 코드 설명 ] 게임 소리 목록 (Resources/Audio/GameSounds.asset). 상황마다 어떤 파일을 얼마나 크게, 어디까지 들리게 낼지 정합니다.
   - 소리를 바꾸려면 clips에 다른 파일을 끌어다 놓고, 빼려면 on을 끕니다. 여러 개를 넣으면 번갈아 납니다.
   - 짧은 소리는 GameSounds가 실행 중에 크기를 비슷하게 맞춘 뒤 volume을 곱하므로, volume만 보고 크기를 정하면 됩니다.
   - 처음 만들기·빠진 항목 채우기: 메뉴 Tools/VOID LAST/Sound/1 Build Sound List (이미 있는 항목은 건드리지 않음). */
using System;
using UnityEngine;

/// <summary>소리가 나는 상황. 번호는 저장되므로 바꾸지 말고 새 것은 뒤에 붙인다</summary>
public enum GameSound
{
    TentacleMove = 0, TentacleAlert = 1, TentacleAttack = 2,
    BlindLargeStep = 10, BlindLargeAlert = 11, BlindLargeAttack = 12,
    EyedLargeStep = 20, EyedLargeAlert = 21, EyedLargeAttack = 22,
    FrogBreath = 30, FrogWarn = 31, FrogAttack = 32,
    MonsterStunned = 40,
    Footstep = 50, Jump = 51, Landing = 52, StunGun = 53, Scanner = 54, BatteryCharge = 55, CrateOpen = 56, StunCharge = 57,
    Ambience5F = 70, Ambience4F = 71, Ambience3F = 72, Ambience2F = 73, Ambience1F = 74, DistantCry = 75, Generator = 76,
    TeammateDown = 90, PulledFromCabinet = 91, PowerOn = 92, PowerDown = 93, HangarDoor = 94, ShipEngine = 95,
    MusicEscape = 100, MusicVictory = 101, MusicDefeat = 102,
}

[CreateAssetMenu(menuName = "VOID LAST/Game Sound Library")]
public sealed class GameSoundLibrary : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        [HideInInspector] public string name;
        public GameSound sound;
        [Tooltip("끄면 이 소리는 나지 않는다")] public bool on = true;
        [Tooltip("여러 개면 번갈아 난다")] public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 0.7f;
        [Tooltip("날 때마다 높낮이를 이만큼 무작위로 바꾼다 (0.1 = ±10%)"), Range(0f, 0.4f)] public float pitchRandom = 0.05f;
        [Tooltip("이 거리까지는 가장 크게 들린다 (m)"), Min(0.1f)] public float near = 2f;
        [Tooltip("이 거리부터는 들리지 않는다 (m)"), Min(1f)] public float far = 25f;
        [Tooltip("앞에서부터 이 길이만 쓴다 (초). 0 = 끝까지"), Min(0f)] public float seconds;
        [Tooltip("긴 배경음·음악. 크기를 맞추지 않고 파일 그대로 튼다")] public bool stream;
    }

    public Entry[] entries = new Entry[0];

    public Entry Find(GameSound sound)
    {
        foreach (var e in entries) if (e != null && e.sound == sound) return e;
        return null;
    }
}
