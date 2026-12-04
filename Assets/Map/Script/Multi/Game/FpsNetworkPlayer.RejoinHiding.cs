using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using VoidLast.Player;

public sealed partial class FpsNetworkPlayer
{
    int rejoinCabinet = -1;
    string rejoinCabinetScene;
    Vector3 rejoinOutside;
    float rejoinHideAt;

    public void QueueRejoinHiding(string scene, int cabinet, Vector3 outside)
    {
        if (!IsServer) return;
        rejoinCabinetScene = scene; rejoinCabinet = cabinet; rejoinOutside = outside;
        rejoinHideAt = Time.unscaledTime + 0.5f; // old connection gets a frame to despawn
    }
    void ServerRejoinHiding()
    {
        if (rejoinCabinet < 0 || Time.unscaledTime < rejoinHideAt) return;
        int id = rejoinCabinet; rejoinCabinet = -1;
        if (rejoinCabinetScene != gameObject.scene.name || rejoinCabinetScene != SceneManager.GetActiveScene().name) return;
        var hiding = GetComponent<FpsHiding>();
        if (hiding == null || _healthComp == null || _healthComp.IsDead) return;
        var cabinet = HideCabinet.Find(id);
        if (cabinet != null && cabinet.gameObject.scene == gameObject.scene && hiding.ServerRestoreCabinet(id))
        {
            RestoreCabinetPositionRpc(id, cabinet.InsidePoint);
            return;
        }
        Vector3 outside = cabinet != null ? cabinet.OutsidePoint : rejoinOutside;
        // Missing cabinet: only use a walkable same-floor location, otherwise keep normal spawn.
        if (cabinet == null)
        {
            NavMeshHit hit;
            if (!NavMesh.SamplePosition(outside, out hit, 2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y-outside.y)>1.5f) return;
            outside = hit.position;
        }
        Rejoin.ServerTrackHiding(this, -1);
        RestoreCabinetPositionRpc(-1, outside);
    }
    [Rpc(SendTo.Owner)]
    void RestoreCabinetPositionRpc(int cabinetId, Vector3 position)
    {
        var hiding = GetComponent<FpsHiding>();
        if (hiding != null) hiding.ReceiveRejoinPosition(cabinetId, position);
        var nt = GetComponent<Unity.Netcode.Components.NetworkTransform>();
        if (nt != null) nt.Teleport(transform.position, transform.rotation, transform.localScale);
    }
}
