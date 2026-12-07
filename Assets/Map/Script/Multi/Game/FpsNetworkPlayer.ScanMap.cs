using Unity.Netcode;

/// <summary>
/// TAB 층 지도의 스캔 표시 나누기 (FpsNetworkPlayer의 나머지 조각, 2026-12-07).
///  - 스캐너 대원이 TAB을 누른 채 스캔하면 결과를 방장에게 보낸다(ScanMapServerRpc).
///  - 방장은 이 층 기록에 남기고(FloorMapView.ServerRecord) 모든 대원에게 돌린다(ScanMapAllRpc).
///  - 게임 도중 들어온 대원(다시 참가)은 층 지도가 생길 때 방장에게 지금 층 기록을 한 번 받는다(ScanHistoryRequestRpc → ScanHistoryRpc).
/// </summary>
public sealed partial class FpsNetworkPlayer
{
    public void SendScanMap(FloorMapView.ScanReport report) => ScanMapServerRpc(report);
    public void RequestScanHistory() => ScanHistoryRequestRpc();

    [Rpc(SendTo.Server)]
    void ScanMapServerRpc(FloorMapView.ScanReport report)
    {
        if (!FloorMapView.ServerRecord(report)) return;   // 다른 층 기록(층 이동 중 도착한 것)은 버린다
        ScanMapAllRpc(report);
    }

    [Rpc(SendTo.ClientsAndHost)]
    void ScanMapAllRpc(FloorMapView.ScanReport report) => FloorMapView.Receive(report);

    [Rpc(SendTo.Server)]
    void ScanHistoryRequestRpc()
    {
        foreach (var report in FloorMapView.ServerHistory()) ScanHistoryRpc(report);
    }

    [Rpc(SendTo.Owner)]
    void ScanHistoryRpc(FloorMapView.ScanReport report) => FloorMapView.Receive(report);
}
