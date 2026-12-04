using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 5층 방에 놓인 몬스터 정보 종이 한 장 (MonsterNotes.All[index]). 메뉴 6g Build F5 Tutorial이 놓는다.
/// 바라보고 F를 누르면 Floor5Intro가 읽기 화면을 연다. 레이캐스트용 콜라이더는 Trigger(이동을 막지 않음).
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterNotePaper : MonoBehaviour
{
    [Tooltip("MonsterNotes.All 번호 (0 촉수형 · 1 눈 없는 대형 · 2 개구리형 · 3 눈 있는 대형)")]
    public int index;
    [Tooltip("종이 위 은은한 빛 (어두운 방에서 찾을 수 있게). 읽고 나면 약해진다")]
    public Light glow;

    public static readonly List<MonsterNotePaper> All = new List<MonsterNotePaper>();
    float _baseIntensity = -1f;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    void Update()
    {
        if (glow == null) return;
        if (_baseIntensity < 0f) _baseIntensity = glow.intensity;
        // 아직 아무도 안 읽은 종이는 천천히 숨 쉬듯, 읽은 종이는 약하게
        float target = MonsterNotes.IsKnown(index) ? _baseIntensity * 0.35f : _baseIntensity * (0.75f + 0.25f * Mathf.Sin(Time.time * 2.2f + index));
        glow.intensity = target;
    }

    public static MonsterNotePaper From(Collider c) => c != null ? c.GetComponentInParent<MonsterNotePaper>() : null;
}
