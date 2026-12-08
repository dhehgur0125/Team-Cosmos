/* [ 코드 설명 ] 손바닥 홀로그램 스캐너(원반) 위에 뜨는 홀로그램 연출입니다. 렌즈에서 올라오는 빛기둥, 천천히 도는 지도 원반, 빠르게 도는 탐지 부채꼴, 바깥 고리를 움직이고,
   스캔하면 고리가 퍼지며 번쩍입니다. 밝기(Power)는 FpsScannerItem이 정합니다 (바닥에 놓였을 때 흐리게, 손에 들면 밝게, TAB 지도를 열면 더 밝게, 쿨타임 중 흐리게).
   실제 지도는 화면 전체 UI(FloorMapView)가 그리고, 이 연출은 "지도를 띄우는 장치"로 보이게 하는 장식입니다. 판정·네트워크는 하지 않습니다. (12-08) */
using UnityEngine;

[DisallowMultipleComponent]
public sealed class HoloScannerFx : MonoBehaviour
{
    [SerializeField] Renderer beam, mapDisc, sweep, ring, innerRing, lens;
    [SerializeField, ColorUsage(false, true)] Color color = new Color(0.25f, 0.95f, 1f, 1f);
    [Tooltip("아무도 정하지 않을 때(바닥에 떨어진 줍기 모델)의 밝기")]
    [SerializeField, Range(0, 2)] float idlePower = 0.45f;
    [SerializeField] float discSpin = 18f, sweepSpin = 160f, innerSpin = -40f;
    [Tooltip("스캔 고리가 퍼지는 시간(초)")]
    [SerializeField, Min(0.1f)] float pulseTime = 0.9f;

    MaterialPropertyBlock block;
    Vector3 ringScale, discScale, holoPosition;
    float power, pulse, flash, seed;
    bool driven;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    /// <summary>목표 밝기 (0 = 꺼짐, 1 = 손에 든 보통 상태). 부르면 그 뒤로는 idlePower 대신 이 값을 쓴다</summary>
    public float Power { get => target; set { target = value; driven = true; } }
    float target;

    /// <summary>스캔했을 때: 고리가 퍼지고 지도가 번쩍인다</summary>
    public void Pulse() { pulse = 1f; flash = 1f; }

    void Awake()
    {
        block = new MaterialPropertyBlock();
        if (ring != null) ringScale = ring.transform.localScale;
        if (mapDisc != null) discScale = mapDisc.transform.localScale;
        holoPosition = transform.localPosition;
        seed = Random.value * 100f;
        power = idlePower; target = idlePower;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime, t = Time.time + seed;
        power = Mathf.MoveTowards(power, driven ? target : idlePower, dt * 3f);
        pulse = Mathf.MoveTowards(pulse, 0f, dt / pulseTime);
        flash = Mathf.MoveTowards(flash, 0f, dt * 3f);

        if (mapDisc != null) mapDisc.transform.localRotation = Quaternion.Euler(0, t * discSpin, 0);
        if (sweep != null) sweep.transform.localRotation = Quaternion.Euler(0, t * sweepSpin, 0);
        if (innerRing != null) innerRing.transform.localRotation = Quaternion.Euler(0, t * innerSpin, 0);
        // 홀로그램이 살짝 떠오르내린다
        transform.localPosition = holoPosition + new Vector3(0, Mathf.Sin(t * 1.7f) * 0.0015f, 0);
        if (mapDisc != null) mapDisc.transform.localScale = discScale * (1f + 0.04f * flash);

        float flicker = 0.9f + 0.1f * Mathf.PerlinNoise(t * 9f, seed);
        if (Mathf.PerlinNoise(t * 3f, seed + 5f) > 0.86f) flicker *= 0.6f;   // 가끔 지직
        float p = power * flicker;
        Set(beam, 0.55f * p + 0.6f * flash);
        Set(mapDisc, 1.5f * p + 1.2f * flash);
        Set(sweep, 0.8f * p);
        Set(innerRing, 0.7f * p);
        Set(lens, 1.4f * p + flash);
        if (ring != null)
        {
            float k = 1f - pulse;   // 0 → 1 퍼지는 진행
            bool pulsing = pulse > 0f;
            ring.transform.localScale = ringScale * (pulsing ? 1f + 2.2f * Mathf.Sqrt(k) : 1f);
            Set(ring, pulsing ? 1.6f * pulse + 0.3f * p : 0.75f * p);
        }
    }

    void Set(Renderer r, float intensity)
    {
        if (r == null) return;
        bool on = intensity > 0.002f;
        if (r.enabled != on) r.enabled = on;
        if (!on) return;
        r.GetPropertyBlock(block);
        // 텍스처는 색에 알파를 미리 곱해 두었다 → 밝기는 색(HDR)으로 주고, 알파는 1 이하로 같이 낮춘다
        var c = color * intensity;
        c.a = Mathf.Clamp01(intensity);
        block.SetColor(BaseColor, c);
        r.SetPropertyBlock(block);
    }
}
