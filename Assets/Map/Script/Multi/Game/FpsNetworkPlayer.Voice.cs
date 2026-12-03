using Unity.Netcode;
using UnityEngine;
using VoidLast.Monster;

/// <summary>
/// 음성 어그로의 네트워크 부분 (FpsNetworkPlayer의 나머지 조각, 개편 4단계).
///  - 내 PC(InGameVoiceChat)가 0.5초마다 "지금 말하는 크기 단계"를 방장에게 보낸다(VoiceRpc).
///  - 방장은 그 대원이 살아 있을 때만, 방장 화면의 그 대원 자리에서 말소리를 낸다(VoiceNoise). 캐비닛 안이면 거리가 줄어든다.
///  - 무전을 받는 쪽은 아무것도 보내지 않으므로 받는 자리에서는 소리가 나지 않는다.
/// </summary>
public sealed partial class FpsNetworkPlayer
{
    /// <summary>캐비닛 안에 숨어 있는지 (말소리 거리 계산용)</summary>
    public bool IsHiding => _hideCabinet.Value >= 0;

    /// <summary>내 대원 전용: 지금 말하는 크기 단계를 방장에게 보낸다</summary>
    public void ReportVoice(VoiceNoise.Level level)
    {
        if (!IsOwner || !IsSpawned || level == VoiceNoise.Level.None) return;
        VoiceRpc((byte)level);
    }

    [Rpc(SendTo.Server)]
    void VoiceRpc(byte level)
    {
        if (_healthComp == null || _healthComp.IsDead) return;   // 죽은 대원 말소리는 무시
        if (StairSafeZone.Contains(transform.position)) return;  // 계단실 안은 발소리처럼 말소리도 없음
        var l = (VoiceNoise.Level)Mathf.Clamp(level, 0, 3);
        VoiceNoise.Emit(transform.position, VoiceNoise.RadiusOf(l, IsHiding), l);
    }
}
