using System;
using UnityEngine;

/// <summary>
/// 몬스터 정보 종이 (개편 10단계, 2026-12-04). 연구원이 남긴 메모라는 설정으로 5층 방에 한 장씩 4장.
///  - F로 읽으면 화면에 크게 뜨고(MonsterNoteView), 한 명이 읽으면 모든 대원의 ESC 메뉴 "자료" 탭에 들어간다.
///  - 알게 된 메모는 한 판 동안 이어진다 (층 이동·다시 참가). 새 게임(로비)에서 지운다 (FloorCarryOver.ResetAll).
///  - 온라인: 읽은 대원 → 방장(FloorTransition.RequestNote) → 모두(FloorTransition의 네트워크 변수). 오프라인은 바로.
/// 내용은 개편 기획서 "몬스터 정보 종이" 표 그대로.
/// </summary>
public static class MonsterNotes
{
    public struct Note
    {
        public string monster, memo, trait, finds, counter;
    }

    public static readonly Note[] All =
    {
        new Note
        {
            monster = "촉수형",
            memo = "표본 T-2. 눈이 없다. 우리가 내는 소리만 듣고 움직인다.",
            trait = "눈이 없고, 달리는 사람보다 빠르다",
            finds = "소리 (발소리 · 말소리 · 총소리)",
            counter = "도망치지 말고 멈춰 앉는다. 말을 아끼고, 가까우면 캐비닛에 숨는다. 스턴은 숨을 시간을 번다",
        },
        new Note
        {
            monster = "눈 없는 대형",
            memo = "표본 B-1. 느리다. 하지만 한 번 들은 소리는 끝까지 쫓아온다.",
            trait = "느리지만 잡히면 바로 쓰러진다",
            finds = "층 전체의 소리를 듣고 끝까지 따라온다",
            counter = "멈추지 말고 거리를 둔다. 한 명이 멀리서 소리를 내 끌고 가면 다른 대원이 일할 수 있다",
        },
        new Note
        {
            monster = "개구리형",
            memo = "표본 F-4. 벽과 천장에서 움직이지 않고 기다린다. 앉아 있던 동료는 무사했다.",
            trait = "벽 · 천장에 붙어 기다린다",
            finds = "7m 안에 서 있는 사람을 본다",
            counter = "수상한 곳은 앉아서 지난다. 울음(경고)이 들리면 바로 옆으로 피한다",
        },
        new Note
        {
            monster = "눈 있는 대형",
            memo = "표본 E-3. 크고 세다. 숨는 걸 보이면 안 된다 — 문을 열어 끌어낸다.",
            trait = "크고 세지만 달리는 사람보다 조금 느리다",
            finds = "눈 (시야)",
            counter = "모퉁이를 돌아 시야를 끊고 숨는다. 들어가는 모습을 보이면 캐비닛을 연다",
        },
    };

    public static int Total => All.Length;

    /// <summary>알게 된 메모 (비트 i = All[i])</summary>
    public static byte Known { get; private set; }

    /// <summary>새로 알게 된 메모 (누가 읽었든). 읽은 사람 화면에서도 불린다</summary>
    public static event Action<int> Learned;

    public static bool IsKnown(int index) => index >= 0 && index < Total && (Known & (1 << index)) != 0;

    public static int Count
    {
        get { int n = 0; for (int i = 0; i < Total; i++) if (IsKnown(i)) n++; return n; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Known = 0; Learned = null; }

    /// <summary>새 게임: 모두 지움</summary>
    public static void Reset() => Known = 0;

    /// <summary>내가 종이를 읽음: 바로 내 자료에 넣고, 온라인이면 방장에게 알린다</summary>
    public static void Read(int index)
    {
        if (index < 0 || index >= Total) return;
        Apply((byte)(Known | (1 << index)));
        if (Stage2NetworkBootstrap.IsOnline && FloorTransition.Instance != null) FloorTransition.Instance.RequestNote(index);
    }

    /// <summary>방장이 보낸 목록(또는 내가 읽은 것)을 더한다. 줄어들지는 않는다</summary>
    public static void Apply(byte mask)
    {
        byte added = (byte)(mask & ~Known);
        if (added == 0) return;
        Known |= mask;
        for (int i = 0; i < Total; i++) if ((added & (1 << i)) != 0) Learned?.Invoke(i);
    }
}
