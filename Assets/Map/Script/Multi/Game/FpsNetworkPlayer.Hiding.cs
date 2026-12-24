using Unity.Netcode;
using UnityEngine;
using VoidLast.Player;

/// <summary>
/// 캐비닛 숨기의 네트워크 부분 (FpsNetworkPlayer의 나머지 조각).
///  - 어느 캐비닛에 숨어 있는지(_hideCabinet, -1 = 없음)는 방장만 바꾸고 모두가 받는다. 한 칸에 한 명인지 방장이 판정한다.
///  - 내 대원이 F로 들어가기·나오기를 방장에게 부탁한다(HideEnterRpc·HideExitRpc). 판정과 몬스터 반응은 FpsHiding(방장 쪽).
///  - 몬스터가 캐비닛을 열어 끌어내면 방장이 주인에게 알린다(HidePulledRpc, 화면 흔들림·안내).
/// </summary>
public sealed partial class FpsNetworkPlayer
{
    readonly NetworkVariable<short> _hideCabinet = new NetworkVariable<short>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    /// <summary>숨어 있는 캐비닛 번호 (-1 = 숨어 있지 않음)</summary>
    public int HideCabinetId => _hideCabinet.Value;

    /// <summary>방장 전용: 숨은 캐비닛 번호를 바꾼다</summary>
    public void ServerSetHideCabinet(int id)
    {
        if (!IsServer) return;
        if (_hideCabinet.Value != id) _hideCabinet.Value = (short)id;
        Rejoin.ServerTrackHiding(this, id);
    }

    public void RequestHideEnter(int cabinetId) => HideEnterRpc((short)cabinetId);
    public void RequestHideExit() => HideExitRpc();
    public void SendPulledOut(Vector3 monsterPosition) => HidePulledRpc(monsterPosition);

    [Rpc(SendTo.Server)]
    void HideEnterRpc(short cabinetId) => GetComponent<FpsHiding>()?.ServerEnter(cabinetId);

    [Rpc(SendTo.Server)]
    void HideExitRpc() => GetComponent<FpsHiding>()?.ServerExit(false, null);

    [Rpc(SendTo.ClientsAndHost)]
    void HidePulledRpc(Vector3 monsterPosition) => GetComponent<FpsHiding>()?.OnPulledOut(monsterPosition);
}
