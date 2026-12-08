/* [ 코드 설명 ] 파밍 슬롯(4·5·6)의 스캐너 아이템을 손에 든 모습과 사용을 담당합니다. 스캐너를 들고 좌클릭하면 같은 대원의 ItemDetector가 스캔하고 15초 쿨타임이 돌며, 1인칭 반동과 쿨타임 표시를 보여 줍니다. 12-08: 모델은 손바닥에 얹는 홀로그램 원반이며, 홀로그램 밝기(HoloScannerFx.Power)와 스캔 펄스를 여기서 정합니다. 획득·드랍·핫바는 기존 FpsWorldPickup/FpsInventory가 그대로 맡고, 모델은 Resources/FarmingItems/Scanner 프리팹의 ScannerModel을 복제합니다. ItemDetector가 Awake에서 자동으로 붙이므로 플레이어 프리팹은 수정하지 않습니다. */
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using VoidLast.Player;

[DisallowMultipleComponent]
public sealed class FpsScannerItem : MonoBehaviour
{
    // 바닥 프리팹의 모델 자식 이름. FpsCarriedItemView는 "Model"만 복제하므로 이름을 다르게 두어 같은 모델이 두 번 보이지 않게 한다
    public const string ModelChildName = "ScannerModel";

    [Header("1인칭 자세 (FPS Camera 기준)")]
    // 12-08: 손바닥 홀로그램 원반. 오른손바닥(카메라 쪽으로 약 25° 기울임) 위 원반 바닥 가운데 자리. 팩 장갑 오프셋(FpsPackPistolSetup.ScannerArms*)과 짝
    public Vector3 heldPosition = new Vector3(0.13f, -0.18f, 0.40f);
    public Vector3 heldEuler = new Vector3(330.99f, 358.01f, 4.10f);
    [Min(0.1f)] public float firstPersonScale = 1f;
    [Range(0.2f, 0.6f)] public float equipDuration = 0.35f;
    public Vector3 equipOffset = new Vector3(0, -0.3f, -0.05f);
    [Tooltip("스캔할 때 손바닥이 살짝 들리는 정도")]
    public Vector3 recoilOffset = new Vector3(0f, 0.015f, 0.01f);
    public float recoilPitch = -6f;

    [Header("1인칭 장갑 (스캐너 모델 기준)")]
    // (옛 레이저건 모양 스캐너용 고정 장갑. 팩 장갑이 있으면 쓰이지 않는다)
    [Tooltip("옛 고정 장갑(뼈 없음). 플레이어에 스캐너용 팩 장갑(FpsItemHands followScanner)이 있으면 자동으로 끈다. 12-07")]
    public bool showGlove = true;
    public Vector3 glovePosition = new Vector3(0f, 0.065f, -0.12f);
    public Vector3 gloveEuler = new Vector3(90f, 180f, 0f);

    [Header("3인칭 (손 소켓 기준)")]
    // 12-08: 손바닥 홀로그램 원반. FpsHeldItemPose가 오른손바닥을 위로 펴 가슴 앞에 내밀고, 원반 바닥이 손바닥 가운데에 얹히도록
    //        (원반 위 = 손바닥 법선) 손 소켓(WorldWeaponSocket) 기준으로 잰 값
    public Vector3 worldPosition = new Vector3(-0.0205f, -0.0517f, -0.0650f);
    public Vector3 worldEuler = new Vector3(40.5f, 180f, 270f);
    [Min(0.1f)] public float worldScale = 1f;

    [Header("쿨타임 표시")]
    public bool showCooldownHud = true;

    FpsInventory inventory;
    FpsEquipment equipment;
    FpsInput input;
    ItemDetector detector;
    FpsUniqueItem unique;
    Transform fpRoot, worldRoot;
    HoloScannerFx fpFx, worldFx;
    float equip, recoil;
    bool wasHeld;

    GameObject hudRoot;
    TMPro.TMP_Text hudText;
    Image hudFill;

    public bool IsHeld { get; private set; }
    public bool IsEquipped => IsHeld && equip >= 1f;
    public ItemDetector Detector => detector;
    /// <summary>1인칭 스캐너 모델의 뿌리 (FpsItemHands가 팩 장갑을 여기에 맞춘다)</summary>
    public Transform FirstPersonRoot => fpRoot;
    bool IsLocal => inventory != null && !inventory.IsNetworkProxy && input != null && input.isActiveAndEnabled;

    void Awake()
    {
        inventory = GetComponent<FpsInventory>();
        equipment = GetComponent<FpsEquipment>();
        input = GetComponent<FpsInput>();
        detector = GetComponent<ItemDetector>();
        unique = FpsUniqueItem.For(gameObject);
        BuildViews();
    }

    void OnDestroy()
    {
        if (hudRoot != null) Destroy(hudRoot);
    }

    // ------------------------------------------------------------------ 모델

    void BuildViews()
    {
        var pickup = FarmingItems.PickupPrefab(FarmingItemKind.Scanner);
        var model = pickup != null ? pickup.transform.Find(ModelChildName) : null;
        if (model == null)
        {
            Debug.LogWarning("[스캐너] Resources/FarmingItems/Scanner 프리팹의 " + ModelChildName + "를 찾지 못해 손에 든 모습을 만들지 않았습니다.", this);
            return;
        }

        // 무전기와 같은 자리(1인칭 카메라 앞, 3인칭 손 소켓)를 쓴다
        var radio = GetComponent<FpsRadioView>();
        Transform firstPersonParent = radio != null ? radio.firstPersonParent : null;
        Transform gloveSource = radio != null ? radio.gloveSource : null;
        Transform worldSocket = radio != null ? radio.worldSocket : null;

        var fpRenderers = new List<Renderer>();
        var worldRenderers = new List<Renderer>();

        if (firstPersonParent != null)
        {
            fpRoot = new GameObject("ScannerRoot (1P)").transform;
            fpRoot.SetParent(firstPersonParent, false);
            int layer = gloveSource != null ? gloveSource.gameObject.layer : firstPersonParent.gameObject.layer;
            var gun = Instantiate(model.gameObject, fpRoot, false);
            gun.name = "Scanner (1P)";
            gun.transform.localPosition = Vector3.zero;
            gun.transform.localRotation = Quaternion.identity;
            gun.transform.localScale = Vector3.one;
            fpFx = gun.GetComponentInChildren<HoloScannerFx>(true);
            if (showGlove && gloveSource != null && !HasPackHands())
            {
                var glove = Instantiate(gloveSource.gameObject, fpRoot, false);
                glove.name = "Scanner Glove (1P)";
                glove.transform.localPosition = glovePosition;
                glove.transform.localRotation = Quaternion.Euler(gloveEuler);
                glove.transform.localScale = gloveSource.localScale;
                glove.SetActive(true);
            }
            Prepare(fpRoot, layer, fpRenderers);
            fpRoot.gameObject.SetActive(false);
        }

        if (worldSocket != null)
        {
            // WorldItemSocket은 주사기를 들 때만 켜지므로 같은 자리에 스캐너 전용 소켓을 따로 만든다 (무전기와 같은 방식)
            // 권총처럼 쥐므로 스턴 총 소켓(WorldWeaponSocket)이 있으면 그 자리·축을 쓴다 (12-07)
            var hand = worldSocket.parent != null ? worldSocket.parent : worldSocket;
            var frame = hand.Find("WorldWeaponSocket");
            if (frame == null) frame = worldSocket;
            var holder = new GameObject("ScannerSocket (3P)").transform;
            holder.SetParent(hand, false);
            holder.localPosition = frame.localPosition;
            holder.localRotation = frame.localRotation;
            holder.localScale = frame.localScale;
            worldRoot = Instantiate(model.gameObject, holder, false).transform;
            worldRoot.name = "Scanner (3P)";
            worldFx = worldRoot.GetComponentInChildren<HoloScannerFx>(true);
            Prepare(worldRoot, worldSocket.gameObject.layer, worldRenderers);
            worldRoot.gameObject.SetActive(false);
        }

        var visibility = GetComponent<FpsLocalVisibility>();
        if (visibility != null) visibility.AddRenderers(worldRenderers.ToArray(), fpRenderers.ToArray());
    }

    // 플레이어 프리팹에 스캐너를 따라가는 팩 장갑이 있는가 (있으면 뼈 없는 옛 장갑은 만들지 않는다)
    bool HasPackHands()
    {
        foreach (var hands in GetComponents<FpsItemHands>()) if (hands.FollowsScanner) return true;
        return false;
    }

    static void Prepare(Transform root, int layer, List<Renderer> renderers)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; renderers.Add(r); }
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) Destroy(c);
    }

    // ------------------------------------------------------------------ 사용

    void Update()
    {
        if (!IsLocal || detector == null || !IsEquipped) return;
        if (FpsInput.Blocked || Cursor.lockState != CursorLockMode.Locked || !Application.isFocused) return;
        if (input.Attack && detector.TryUseScanner()) Scanned();
    }

    void Scanned()
    {
        recoil = 1f;
        if (fpFx != null) fpFx.Pulse();
        if (worldFx != null) worldFx.Pulse();
    }

    /// <summary>검사·디버그용: 키 입력 없이 좌클릭 사용과 같은 조건으로 스캔한다</summary>
    public bool TryUse()
    {
        if (!IsLocal || detector == null || !IsEquipped) return false;
        if (!detector.TryUseScanner()) return false;
        Scanned();
        return true;
    }

    void LateUpdate()
    {
        // 4~6번 칸의 스캐너 또는 3번 칸의 고유 아이템 스캔
        bool held = inventory != null && inventory.IsAlive && (inventory.ItemAt(inventory.SelectedIndex) == FarmingItemKind.Scanner || unique != null && unique.InHand(UniqueItemKind.Scanner));
        if (held != wasHeld) { wasHeld = held; equip = 0f; recoil = 0f; }
        IsHeld = held;
        if (fpRoot != null && fpRoot.gameObject.activeSelf != held) fpRoot.gameObject.SetActive(held);
        if (worldRoot != null && worldRoot.gameObject.activeSelf != held) worldRoot.gameObject.SetActive(held);
        UpdateHud(held);
        if (!held) return;

        // 홀로그램 밝기: 배터리 없음 → 거의 꺼짐, 쿨타임 → 흐리게, TAB 지도를 보는 중 → 더 밝게 (12-08)
        if (detector != null)
        {
            float power = detector.ScannerUsesRemaining <= 0 ? 0.15f : detector.CooldownRemaining > 0f ? 0.45f : IsLocal && FloorMapView.IsOpen ? 1.5f : 1f;
            if (fpFx != null) fpFx.Power = power;
            if (worldFx != null) worldFx.Power = power;
        }

        float dt = Time.deltaTime;
        equip = Mathf.Min(1f, equip + dt / Mathf.Max(0.05f, equipDuration));
        recoil = Mathf.MoveTowards(recoil, 0f, dt * 4f);
        float e = Mathf.SmoothStep(0, 1, equip), k = Mathf.SmoothStep(0, 1, recoil);

        if (fpRoot != null)
        {
            fpRoot.localPosition = heldPosition + recoilOffset * k + equipOffset * (1 - e);
            fpRoot.localRotation = Quaternion.Euler(heldEuler) * Quaternion.Euler(recoilPitch * k, 0, 0);
            fpRoot.localScale = Vector3.one * firstPersonScale;
        }
        if (worldRoot != null)
        {
            worldRoot.localPosition = worldPosition;
            worldRoot.localRotation = Quaternion.Euler(worldEuler);
            worldRoot.localScale = Vector3.one * worldScale;
        }
    }

    // ------------------------------------------------------------------ 쿨타임 표시 (내 화면에만)

    void UpdateHud(bool held)
    {
        bool show = showCooldownHud && held && IsLocal && detector != null;
        if (!show) { if (hudRoot != null && hudRoot.activeSelf) hudRoot.SetActive(false); return; }
        if (hudRoot == null) BuildHud();
        if (!hudRoot.activeSelf) hudRoot.SetActive(true);

        float remaining = detector.CooldownRemaining;
        if (remaining > 0f)
        {
            hudText.text = "스캔 준비 중  " + Mathf.CeilToInt(remaining) + "초";
            hudText.color = HudStyle.Dim;
            hudFill.fillAmount = 1f - Mathf.Clamp01(remaining / Mathf.Max(0.01f, detector.LastCooldownDuration));
            hudFill.color = HudStyle.Dim;
        }
        else
        {
            hudText.text = "스캔 " + detector.ScannerUsesRemaining + "/" + detector.scannerMaxUses + (detector.ScannerUsesRemaining>0 ? "   좌클릭" : "   <color=" + HudStyle.DangerHex + ">배터리 필요</color>");
            hudText.color = HudStyle.Soft;
            hudFill.fillAmount = 1f;
            hudFill.color = HudStyle.Ink;
        }
    }

    void BuildHud()
    {
        hudRoot = new GameObject("ScannerHUD", typeof(RectTransform));
        var canvas = hudRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = hudRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        var panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(hudRoot.transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
        panel.pivot = new Vector2(0.5f, 0f);
        panel.anchoredPosition = new Vector2(0f, 190f);
        panel.sizeDelta = new Vector2(260f, 34f);

        // 최소 표시 스타일: 판 없이 글자 + 아래 얇은 선
        var back = NewImage(panel, "Back", HudStyle.Faint);
        Stretch(back.rectTransform, 30, 30, 32, 0);
        hudFill = NewImage(panel, "Fill", Color.white);
        Stretch(hudFill.rectTransform, 30, 30, 32, 0);
        hudFill.type = Image.Type.Filled;
        hudFill.fillMethod = Image.FillMethod.Horizontal;
        hudFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer));
        textGo.transform.SetParent(panel, false);
        hudText = textGo.AddComponent<TMPro.TextMeshProUGUI>();
        HudStyle.ApplyText(hudText);
        hudText.fontSize = 16;
        hudText.alignment = TMPro.TextAlignmentOptions.Center;
        Stretch(hudText.rectTransform, 0, 0, 0, 6);
        hudRoot.SetActive(false);
    }

    static Image NewImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // left, right, top, bottom 여백(px)
    static void Stretch(RectTransform r, float left, float right, float top, float bottom)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(left, bottom);
        r.offsetMax = new Vector2(-right, -top);
    }
}
