/* [ 코드 설명 ] 소리 목록(Resources/Audio/GameSounds.asset)을 만듭니다. 표는 "VOID LAST 소리 기획서 (2026-12-24)" 그대로입니다.
   메뉴 1: 없는 항목만 채움 (Inspector에서 고친 값은 그대로) / 메뉴 2: 표의 값으로 전부 되돌림 */
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class GameSoundSetup
{
    const string AssetPath = "Assets/Resources/Audio/GameSounds.asset";
    static readonly string[] Folders = { "Assets/Ultimate Sci-Fi SFX and Music Pack", "Assets/Creepy_Cat/3D Scifi Kit Vol 4/Sound", "Assets/BefourStudios", "Assets/Map/Sound" };

    static GameSoundLibrary.Entry E(GameSound s, float volume, float near, float far, float pitch, float seconds, params string[] clips)
        => new GameSoundLibrary.Entry { sound = s, name = s.ToString(), volume = volume, near = near, far = far, pitchRandom = pitch, seconds = seconds, clips = Load(clips) };
    static GameSoundLibrary.Entry Long(GameSound s, float volume, params string[] clips)
        => new GameSoundLibrary.Entry { sound = s, name = s.ToString(), volume = volume, pitchRandom = 0f, stream = true, clips = Load(clips) };

    static List<GameSoundLibrary.Entry> Table() => new List<GameSoundLibrary.Entry>
    {
        // 몬스터                       크기  near far  높낮이 길이
        E(GameSound.TentacleMove,      0.35f, 2, 16, 0.12f, 0, "SlimyCreature20", "SlimyCreature28", "SlimyCreature38"),
        E(GameSound.TentacleAlert,     0.75f, 4, 38, 0.06f, 0, "SlimyMonsterRoar19"),
        E(GameSound.TentacleAttack,    0.85f, 3, 28, 0.06f, 0, "AlienRoar05"),
        E(GameSound.BlindLargeStep,    0.70f, 4, 30, 0.06f, 1.1f, "Steelonsteel05", "Steelonsteel07"),
        E(GameSound.BlindLargeAlert,   0.80f, 6, 50, 0.04f, 0, "AlienRoar01"),
        E(GameSound.BlindLargeAttack,  0.95f, 4, 35, 0.04f, 0, "AlienRoar15"),
        E(GameSound.EyedLargeStep,     0.55f, 3, 24, 0.08f, 0.7f, "Steelonsteel04", "Steelonsteel06"),
        E(GameSound.EyedLargeAlert,    0.80f, 5, 45, 0.05f, 0, "ScreamingMonsters58", "ScreamingMonsters76"),
        E(GameSound.EyedLargeAttack,   0.90f, 3, 30, 0.05f, 0, "AlienRoar22"),
        E(GameSound.FrogBreath,        0.12f, 1.5f, 9, 0, 0, "SlimyCreature09"),
        E(GameSound.FrogWarn,          0.95f, 5, 30, 0.02f, 0.8f, "SlimyMonsterRoar12"),
        E(GameSound.FrogAttack,        0.80f, 3, 25, 0.06f, 0, "SlimyMonsterRoar35"),
        E(GameSound.MonsterStunned,    0.35f, 2, 18, 0, 0, "FlickeringElectricalSystemsLoop07"),
        // 대원과 장비
        E(GameSound.Footstep,          0.35f, 1.5f, 18, 0.12f, 0, "Footstep"),
        E(GameSound.Jump,              0.25f, 1.5f, 10, 0.06f, 0, "Jump"),
        E(GameSound.Landing,           0.45f, 1.5f, 16, 0.08f, 0, "Landing"),
        E(GameSound.StunGun,           0.70f, 3, 45, 0.04f, 0, "HightFrequencyBlast117", "HightFrequencyBlast120"),
        E(GameSound.StunCharge,        0.30f, 1.5f, 10, 0, 0, "StunCharge"),   // 직접 만든 소리 (2초 동안 음이 올라감, 2026-12-25)
        E(GameSound.Scanner,           0.45f, 2, 20, 0, 0, "HighTech07"),
        E(GameSound.BatteryCharge,     0.40f, 2, 10, 0, 0, "HighTech30"),
        E(GameSound.CrateOpen,         0.50f, 2, 14, 0.06f, 0, "Crate_Open"),
        // 층별 배경음 (설정의 '배경음' 크기를 따름)
        Long(GameSound.Ambience5F, 0.40f, "fan02_loop", "DeepAtmo01_loop"),
        Long(GameSound.Ambience4F, 0.18f, "fan09_loop"),
        Long(GameSound.Ambience3F, 0.42f, "ElectronicSoundsLoop40"),
        Long(GameSound.Ambience2F, 0.35f, "DeepAtmo03_loop"),
        Long(GameSound.Ambience1F, 0.30f, "BigShipEngineLoop69", "Ambiant_Industrial"),
        E(GameSound.DistantCry,        0.55f, 12, 60, 0.05f, 0, "AlienFarAway09", "AlienFarAway43", "MetalSFX09"),
        E(GameSound.Generator,         0.45f, 3, 22, 0, 0, "S_generator1"),
        // 특별한 순간
        E(GameSound.TeammateDown,      0.75f, 5, 60, 0, 0, "CinematicImpacts15"),
        E(GameSound.PulledFromCabinet, 0.95f, 3, 25, 0, 0, "CinematicImpacts80"),
        E(GameSound.PowerOn,           0.60f, 3, 30, 0, 0, "Bootup20"),
        E(GameSound.PowerDown,         0.70f, 4, 35, 0, 0, "Shutdown03"),
        E(GameSound.HangarDoor,        0.70f, 10, 90, 0, 0, "HugeDoorOpens08"),
        E(GameSound.ShipEngine,        0.80f, 10, 90, 0, 0, "Engine_A"),
        Long(GameSound.MusicEscape,  0.45f, "SciFIHorrorAmbience08"),
        Long(GameSound.MusicVictory, 0.55f, "Hope"),
        Long(GameSound.MusicDefeat,  0.55f, "DarkVoices"),
    };

    static AudioClip[] Load(string[] names)
    {
        var list = new List<AudioClip>();
        foreach (var n in names)
        {
            AudioClip found = null;
            foreach (var guid in AssetDatabase.FindAssets(n + " t:AudioClip", Folders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == n) { found = AssetDatabase.LoadAssetAtPath<AudioClip>(path); break; }
            }
            if (found == null) Debug.LogError("[소리] 파일을 찾지 못함: " + n); else list.Add(found);
        }
        return list.ToArray();
    }

    [MenuItem("Tools/VOID LAST/Sound/1 Build Sound List (Keep Edits)")]
    public static void Build() => Run(false);

    [MenuItem("Tools/VOID LAST/Sound/2 Reset Sound List To Plan")]
    public static void ResetAll() => Run(true);

    static void Run(bool reset)
    {
        var lib = AssetDatabase.LoadAssetAtPath<GameSoundLibrary>(AssetPath);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<GameSoundLibrary>();
            AssetDatabase.CreateAsset(lib, AssetPath);
        }
        var result = new List<GameSoundLibrary.Entry>();
        int added = 0;
        foreach (var e in Table())
        {
            var old = reset ? null : lib.Find(e.sound);
            if (old == null) added++;
            result.Add(old ?? e);
        }
        lib.entries = result.ToArray();
        // 긴 배경음·음악은 통째로 메모리에 올리지 않고 조금씩 읽는다
        foreach (var e in lib.entries)
            if (e.stream) foreach (var c in e.clips) Stream(c);
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Debug.Log("[소리] 소리 목록 " + lib.entries.Length + "개 (새로 채운 것 " + added + "개): " + AssetPath);
    }

    static void Stream(AudioClip clip)
    {
        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
        if (importer == null) return;
        var s = importer.defaultSampleSettings;
        if (s.loadType == AudioClipLoadType.Streaming) return;
        s.loadType = AudioClipLoadType.Streaming; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.7f;
        importer.defaultSampleSettings = s;
        importer.SaveAndReimport();
    }
}
