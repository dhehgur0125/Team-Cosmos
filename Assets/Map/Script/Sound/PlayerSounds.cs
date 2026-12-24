/* [ 코드 설명 ] 대원 소리: 발소리 · 점프 · 착지 · 스턴 총 · 배터리 충전 · 죽음. FpsHealth.Awake가 모든 대원(복제본 포함)에 붙입니다.
   발소리가 나는 조건은 몬스터가 듣는 규칙(MoveNoise)과 같습니다: 앉아서 움직이거나 아주 느리면 나지 않습니다.
   이동·사격·HP는 이미 다른 대원 화면에 동기화되므로 각자 화면에서 냅니다. 충전 소리는 자기 것만 들립니다.
   스캔 소리는 ItemDetector, 상자는 LootContainer 쪽(FpsNetworkPlayer.Sounds, NetworkPickupRegistry.Loot)에서 부릅니다. */
using UnityEngine;
using VoidLast.Player;

[DisallowMultipleComponent]
public sealed class PlayerSounds : MonoBehaviour
{
    const float WalkStride = 1.25f, RunStride = 1.65f;

    FpsMotor _motor; FpsHealth _health; FpsPistol _pistol; FpsBatteryCharge _charge; FpsHiding _hiding;
    AudioSource _charging;
    float _walked, _airSince = -1f, _aliveSeconds;
    bool _grounded = true, _wasCharging;

    void Awake()
    {
        _motor = GetComponent<FpsMotor>(); _health = GetComponent<FpsHealth>(); _pistol = GetComponent<FpsPistol>(); _hiding = GetComponent<FpsHiding>();
    }

    void OnEnable() { if (_health != null) _health.Died += OnDied; if (_pistol != null) _pistol.Shot += OnShot; }
    void OnDisable() { if (_health != null) _health.Died -= OnDied; if (_pistol != null) _pistol.Shot -= OnShot; }

    void OnShot()
    {
        GameSounds.PlayAt(GameSound.StunGun, transform.position + Vector3.up * 1.4f, 1f, null);
        // 다음 발을 충전하는 소리 (GameBalance.stunShotInterval 동안 못 쏜다). 내 마지막 탄이면 충전할 것이 없어 나지 않는다
        if (_motor.IsNetworkProxy || _pistol.Magazine > 0) GameSounds.PlayAt(GameSound.StunCharge, transform.position + Vector3.up * 1.4f, 1f, transform);
    }

    void OnDied()
    {
        // 죽은 채로 층에 도착하거나 다시 들어온 대원은 지금 죽은 것이 아니다
        if (_aliveSeconds > 1f) GameSounds.Play2D(GameSound.TeammateDown);
        _aliveSeconds = 0f;
    }

    void LateUpdate()
    {
        if (_health != null && !_health.IsDead) _aliveSeconds += Time.deltaTime;
        TickCharge();
        if (_motor == null || _motor.IsDead || FloorTransition.InCutscene || _hiding != null && (_hiding.InCabinet || _hiding.Busy))
        {
            _walked = 0f; _grounded = true; _airSince = -1f;
            return;
        }

        // 내 발소리는 귀 바로 밑이라 작게, 동료는 원래 크기
        float mine = _motor.IsNetworkProxy ? 1f : 0.55f;
        bool grounded = _motor.IsGrounded;
        if (!grounded && _grounded)
        {
            _airSince = Time.time;
            if (_motor.VerticalSpeed > 3f) GameSounds.PlayAt(GameSound.Jump, transform.position, mine);
        }
        else if (grounded && !_grounded)
        {
            if (_airSince >= 0f && Time.time - _airSince > 0.35f && _aliveSeconds > 3f) {   // 층에 처음 나타나 바닥에 닿는 것은 뺀다
                GameSounds.PlayAt(GameSound.Landing, transform.position, mine); _walked = 0f; }
            _airSince = -1f;
        }
        _grounded = grounded;

        float speed = _motor.LocalVelocity.magnitude;
        if (!grounded || _motor.IsCrouching || speed < _motor.WalkSpeed * 0.6f) { if (speed < 0.1f) _walked = WalkStride * 0.6f; return; }
        bool running = speed > (_motor.WalkSpeed + _motor.RunSpeed) * 0.5f;
        _walked += speed * Time.deltaTime;
        if (_walked < (running ? RunStride : WalkStride)) return;
        _walked = 0f;
        GameSounds.PlayAt(GameSound.Footstep, transform.position, mine * (running ? 1f : 0.55f));
    }

    void TickCharge()
    {
        if (_motor == null || _motor.IsNetworkProxy) return;
        if (_charge == null) { _charge = GetComponent<FpsBatteryCharge>(); if (_charge == null) return; }
        bool now = _charge.IsCharging;
        if (now == _wasCharging) return;
        _wasCharging = now;
        if (now) _charging = GameSounds.Play2D(GameSound.BatteryCharge);
        // 도중에 손을 떼면 바로 멈춘다 (다 채웠으면 이미 끝났거나 끝나 간다)
        else if (_charging != null && _charging.isPlaying && _charging.time < _charging.clip.length * 0.8f) _charging.Stop();
    }

    /// <summary>스캐너를 쓴 소리 (쓴 대원과 다른 대원 화면 모두)</summary>
    public static void Scan(GameObject player)
    {
        if (player == null) return;
        GameSounds.PlayAt(GameSound.Scanner, player.transform.position + Vector3.up * 1.2f, 1f, player.transform);
        var net = player.GetComponent<FpsNetworkPlayer>();
        if (net != null && net.IsSpawned && net.IsOwner) net.SendScanSound();
    }
}
