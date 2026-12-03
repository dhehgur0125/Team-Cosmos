/* [ 코드 설명 ] 내 대원 화면 표시 — "시안 C · 최소 표시" 스타일 (HudStyle).
   왼쪽 아래 HP 숫자·얇은 막대(+지구력), 가운데 아래 1~6번 아이콘 핫바, 오른쪽 아래 탄약, 가운데 줍기·사용 안내.
   프리팹에 있던 예전 글자·막대·핫바는 숨기고(값은 계속 갱신 → 예전 검사 도구도 그대로 동작) 실행 중 코드로 새로 만든다. */
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VoidLast.Player
{
    public sealed class FpsHud : MonoBehaviour
    {
        [SerializeField] Text healthLabel;
        [SerializeField] Image healthFill;
        [SerializeField] CanvasGroup hotbar;
        [SerializeField] Text[] slotLabels;
        [SerializeField] Image[] slotBorders;
        [SerializeField] Image[] slotIcons;
        [SerializeField] Sprite syringeIcon;
        [SerializeField] Sprite radioIcon;
        [SerializeField, Min(1)] float healthBarWidth = 400;
        [SerializeField] Text contextLabel;
        [SerializeField] Text ammoLabel;
        [SerializeField, Min(0)] float visibleSeconds = 3;
        [SerializeField, Min(0.01f)] float fadeSeconds = 0.5f;
        FpsHealth health;
        FpsInventory inventory;
        FpsItemInteractor interactor;
        FpsEquipment equipment;
        FpsPistol pistol;
        FpsUniqueItem unique;
        FpsMedicalKit medicalKit;
        FpsFlashEmitter flashEmitter;
        float lastActivity;

        // 새 화면 (최소 표시)
        const float BarWidth = 280f;
        TMP_Text hpNumber, hpUnit, ammoNow, ammoReserve;
        Image hpFill;
        CanvasGroup barGroup;
        RectTransform barRect;
        readonly Image[] barIcons = new Image[6];
        readonly Image[] barMarks = new Image[6];
        readonly TMP_Text[] barNumbers = new TMP_Text[6];
        readonly CanvasGroup[] barSlots = new CanvasGroup[6];
        HudPrompt prompt;
        int shownHp = -1;

        public float HotbarAlpha => barGroup != null ? barGroup.alpha : hotbar.alpha;
        /// <summary>핫바 위치 (관전 중인 대원 이름을 그 위에 표시할 때 사용)</summary>
        public RectTransform HotbarRect => barRect != null ? barRect : hotbar != null ? (RectTransform)hotbar.transform : null;
        public string HealthText => healthLabel.text;

        void Awake()
        {
            health = GetComponent<FpsHealth>(); inventory = GetComponent<FpsInventory>(); interactor = GetComponent<FpsItemInteractor>();
            equipment = GetComponent<FpsEquipment>(); pistol = GetComponent<FpsPistol>(); unique = GetComponent<FpsUniqueItem>();
            medicalKit = GetComponent<FpsMedicalKit>(); flashEmitter = GetComponent<FpsFlashEmitter>();
            BuildMinimal();
        }

        void OnEnable()
        {
            health.Changed += Refresh; inventory.Changed += Refresh; inventory.Activity += ShowHotbar;
            equipment.SlotSelected += OnSlotSelected;
            if (pistol != null) pistol.Changed += RefreshAmmo;
            if (unique != null) unique.Changed += Refresh;
            Refresh(); ShowHotbar();
        }

        void OnDisable()
        {
            health.Changed -= Refresh; inventory.Changed -= Refresh; inventory.Activity -= ShowHotbar; equipment.SlotSelected -= OnSlotSelected;
            if (pistol != null) pistol.Changed -= RefreshAmmo;
            if (unique != null) unique.Changed -= Refresh;
        }

        // ------------------------------------------------------------------ 만들기
        void BuildMinimal()
        {
            // 온라인 대원은 FPS HUD 캔버스가 꺼진 채 생겨서(주인만 FpsNetworkPlayer가 켬) healthFill.canvas가 비어 있다 → 꺼져 있어도 찾는다
            var canvas = healthFill != null ? healthFill.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
            if (canvas == null) return;
            var root = canvas.transform;

            // 예전 표시 숨기기 (값은 계속 갱신)
            if (healthLabel != null) healthLabel.enabled = false;
            if (healthFill != null) healthFill.enabled = false;
            var oldBack = root.Find("Health Background");
            if (oldBack != null && oldBack.GetComponent<Image>() != null) oldBack.GetComponent<Image>().enabled = false;
            if (hotbar != null) hotbar.gameObject.SetActive(false);
            if (contextLabel != null) contextLabel.enabled = false;
            if (ammoLabel != null) ammoLabel.enabled = false;

            // 가운데 점: 작게
            var dot = root.Find("Center Dot") as RectTransform;
            if (dot != null) { dot.sizeDelta = new Vector2(4, 4); var di = dot.GetComponent<Image>(); if (di != null) di.color = new Color(HudStyle.Ink.r, HudStyle.Ink.g, HudStyle.Ink.b, 0.85f); }

            // HP (왼쪽 아래): 숫자 → 막대 → 지구력
            var hp = HudStyle.Group(root, "HP (Minimal)");
            HudStyle.Place(hp, Vector2.zero, Vector2.zero, new Vector2(HudStyle.Margin, HudStyle.Margin), new Vector2(BarWidth, 60));
            hpNumber = HudStyle.Text(hp, "Number", "100", 32, HudStyle.Ink, TextAlignmentOptions.BottomLeft);
            hpNumber.fontStyle = FontStyles.Bold;
            HudStyle.Place(hpNumber.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 16), new Vector2(110, 42));
            hpUnit = HudStyle.Text(hp, "Unit", "HP", 14, HudStyle.Dim, TextAlignmentOptions.BottomLeft);
            hpFill = HudStyle.Bar(hp, "Bar", Vector2.zero, new Vector2(0, 10), BarWidth, 3, HudStyle.Faint, HudStyle.Ink, out _);
            var stamina = GetComponent<FpsStaminaHud>() ?? gameObject.AddComponent<FpsStaminaHud>();
            stamina.Init(hp, new Vector2(0, 2), 200f);

            // 탄약 (오른쪽 아래)
            var ammo = HudStyle.Group(root, "Ammo (Minimal)");
            HudStyle.Place(ammo, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-HudStyle.Margin, HudStyle.Margin), new Vector2(260, 48));
            ammoReserve = HudStyle.Text(ammo, "Reserve", "/ 20", 18, HudStyle.Dim, TextAlignmentOptions.BottomRight);
            HudStyle.Place(ammoReserve.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(0, 4), new Vector2(80, 26));
            ammoNow = HudStyle.Text(ammo, "Magazine", "10", 40, HudStyle.Ink, TextAlignmentOptions.BottomRight);
            ammoNow.fontStyle = FontStyles.Bold;
            HudStyle.Place(ammoNow.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-62, -2), new Vector2(120, 52));

            // 의료 키트 남은 횟수 글자 (FpsMedicalKitView가 내용을 씀): 탄약 자리에 같은 모양으로
            var kitLabel = root.Find("Medical Kit Uses");
            var kitText = kitLabel != null ? kitLabel.GetComponent<Text>() : null;
            if (kitText != null)
            {
                HudStyle.ApplyLegacy(kitText, 22, HudStyle.Soft);
                kitText.alignment = TextAnchor.LowerRight;
                HudStyle.Place(kitText.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-HudStyle.Margin, HudStyle.Margin), new Vector2(420, 70));
            }

            // 핫바 (가운데 아래): 상자 없이 아이템 그림 + 번호
            const float step = 90f;
            barRect = HudStyle.Group(root, "Hotbar (Minimal)");
            HudStyle.Place(barRect, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(BarCount * step, 92));
            barGroup = barRect.gameObject.AddComponent<CanvasGroup>();
            barGroup.interactable = false; barGroup.blocksRaycasts = false;
            for (int i = 0; i < BarCount; i++)
            {
                var slot = HudStyle.Group(barRect, "Slot " + (i + 1));
                HudStyle.Place(slot, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2((i - (BarCount - 1) * 0.5f) * step, 0), new Vector2(86, 92));
                barSlots[i] = slot.gameObject.AddComponent<CanvasGroup>();
                barIcons[i] = HudStyle.Img(slot, "Icon", Color.white);
                barIcons[i].preserveAspect = true;
                HudStyle.Place(barIcons[i].rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -32), new Vector2(54, 54));
                barMarks[i] = HudStyle.Img(slot, "Mark", HudStyle.Ink);
                HudStyle.Place(barMarks[i].rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -68), new Vector2(28, 2));
                barNumbers[i] = HudStyle.Text(slot, "Number", (i + 1).ToString(), 13, HudStyle.Ink, TextAlignmentOptions.Bottom);
                HudStyle.Place(barNumbers[i].rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(90, 20));
            }

            // 줍기·사용 안내 (가운데 아래)
            prompt = new HudPrompt(root, -100f);
        }

        // ------------------------------------------------------------------ 매 프레임
        void Update()
        {
            float target = Time.unscaledTime - lastActivity <= visibleSeconds ? 1 : 0;
            hotbar.alpha = Mathf.MoveTowards(hotbar.alpha, target, Time.unscaledDeltaTime / fadeSeconds);
            if (barGroup != null) barGroup.alpha = Mathf.MoveTowards(barGroup.alpha, target, Time.unscaledDeltaTime / fadeSeconds);

            string context = "";
            float progress = 0f;
            if (charge == null) charge = FpsBatteryCharge.For(gameObject);
            if (inventory.IsAlive)
            {
                if (charge != null && charge.IsCharging)
                {
                    context = "배터리로 충전 중   " + (charge.Progress * FpsBatteryCharge.Seconds).ToString("F1") + " / " + FpsBatteryCharge.Seconds.ToString("F1") + "초";
                    progress = charge.Progress;
                }
                else if (inventory.IsUsing)
                {
                    var k = inventory.UsingItem;
                    string what = k == FarmingItemKind.Battery ? "배터리 충전 중" : k == FarmingItemKind.AmmoPack ? "탄약 채우는 중" : inventory.IsUsingOnOther ? "동료 치료 중" : "치료 중";
                    context = what + "   " + (inventory.UseProgress * inventory.UseDuration).ToString("F1") + " / " + inventory.UseDuration.ToString("F1") + "초";
                    progress = inventory.UseProgress;
                }
                else if (interactor.ContainerTarget == null && interactor.Target != null)
                    context = inventory.IsFull ? "인벤토리가 가득 찼어요   2~4번 칸을 비우고 다시 주우세요"
                        : "[" + GameKeys.Label(GameAction.Interact) + "] 줍기 · " + KoreanName(interactor.Target.Item);
                else if (inventory.HeldKind == FarmingItemKind.Battery)
                    context = "1번 장비를 들고 [" + GameKeys.Label(GameAction.Reload) + "] 길게 = 배터리로 충전";
            }
            contextLabel.text = context;
            if (prompt != null) prompt.Set(context, progress);
            if (barGroup != null) RefreshUniqueCount();
        }

        void Refresh()
        {
            RefreshAmmo();
            healthLabel.text = "HP " + health.Current.ToString("0.#") + " / " + health.Maximum.ToString("0.#");
            healthFill.fillAmount = health.Current / health.Maximum;
            var size = healthFill.rectTransform.sizeDelta; size.x = healthBarWidth * health.Current / health.Maximum; healthFill.rectTransform.sizeDelta = size;
            for (int i = 0; i < FpsInventory.Capacity; i++)
            {
                slotLabels[i].text = (i + 3).ToString();
                if (slotIcons != null && i < slotIcons.Length)
                {
                    var kind = inventory.ItemAt(i);
                    slotIcons[i].sprite = kind == FarmingItemKind.Radio ? radioIcon : FarmingItems.IsCatalogItem(kind) ? FarmingItems.Icon(kind) : syringeIcon;
                    slotIcons[i].enabled = kind != FarmingItemKind.None && slotIcons[i].sprite != null;
                }
                slotBorders[i].color = inventory.SelectedIndex == i ? new Color(0.35f, 0.9f, 1) : new Color(0.35f, 0.4f, 0.45f);
            }
            RefreshMinimal();
        }

        void RefreshMinimal()
        {
            if (hpNumber == null) return;
            float ratio = health.Maximum > 0 ? Mathf.Clamp01(health.Current / health.Maximum) : 0;
            int hpValue = Mathf.CeilToInt(health.Current);
            bool low = ratio <= 0.3f;
            if (hpValue != shownHp) { shownHp = hpValue; hpNumber.text = hpValue.ToString(); }
            hpNumber.color = low ? HudStyle.Danger : HudStyle.Ink;
            hpFill.color = low ? HudStyle.Danger : HudStyle.Ink;
            HudStyle.SetBar(hpFill, ratio);
            float w = hpNumber.GetPreferredValues(hpNumber.text).x;
            HudStyle.Place(hpUnit.rectTransform, Vector2.zero, Vector2.zero, new Vector2(w + 8, 20), new Vector2(40, 22));

            int selectedKey = FpsEquipment.SlotToKey(equipment.SelectedSlot);
            for (int i = 0; i < BarCount; i++)
            {
                var icon = barIcons[i];
                bool empty;
                SetSlotIcon(icon, i + 1, out empty);
                bool on = selectedKey == i + 1;
                barMarks[i].enabled = on;
                barSlots[i].alpha = on ? 1f : empty ? 0.3f : 0.5f;
                icon.rectTransform.sizeDelta = empty ? new Vector2(30, 30) : on ? new Vector2(62, 62) : new Vector2(54, 54);
            }
            RefreshUniqueCount();
        }

        /// <summary>핫바 칸 수: 1 직업 장비, 2~4 인벤토리(배터리·임무 물건, 한 칸에 1개) (개편 2026-12-03)</summary>
        const int BarCount = 4;
        FpsBatteryCharge charge;

        /// <summary>칸에 아이템 그림(실제 모델을 찍은 사진)을 넣는다. 빈 칸은 작은 점. key = 화면 번호(1~4)</summary>
        void SetSlotIcon(Image icon, int key, out bool empty)
        {
            empty = false;
            Sprite picture = null;
            if (key == 1)
            {
                var kind = unique != null ? unique.Kind : UniqueItemKind.None;
                if (kind == UniqueItemKind.Healer) picture = ItemPicture("Medkit");
                else if (kind == UniqueItemKind.Stun) picture = ItemPicture("Pistol");
                else if (kind == UniqueItemKind.Scanner) picture = FarmingItems.Icon(FarmingItemKind.Scanner);
                else empty = true;
            }
            else
            {
                var kind = inventory.ItemAt(key - 2);
                if (kind == FarmingItemKind.None) empty = true;
                else if (kind == FarmingItemKind.Radio) picture = radioIcon;
                else if (FarmingItems.IsCatalogItem(kind)) picture = FarmingItems.Icon(kind);
                else picture = ItemPicture("Syringe") ?? syringeIcon;
            }
            icon.material = null;
            if (picture != null && !empty) { icon.sprite = picture; icon.color = Color.white; }
            else { icon.sprite = HudStyle.Glyph(HudGlyph.Empty); icon.color = HudStyle.Ink; }
        }

        static readonly System.Collections.Generic.Dictionary<string, Sprite> pictures = new System.Collections.Generic.Dictionary<string, Sprite>();
        /// <summary>Resources/Hud/Items 의 아이템 사진 (메뉴 Tools/VOID LAST/Player/Render Hotbar Item Icons 로 만듦)</summary>
        static Sprite ItemPicture(string name)
        {
            if (!pictures.TryGetValue(name, out var s) || s == null) { s = Resources.Load<Sprite>("Hud/Items/" + name); pictures[name] = s; }
            return s;
        }

        /// <summary>직업 장비 남은 양과 최대 (없으면 false)</summary>
        bool JobCharge(out int left, out int max)
        {
            left = max = 0;
            var kind = unique != null ? unique.Kind : UniqueItemKind.None;
            if (kind == UniqueItemKind.Stun && pistol != null) { left = pistol.Magazine; max = pistol.Capacity; return true; }
            if (kind == UniqueItemKind.Healer && medicalKit != null) { left = medicalKit.RemainingUses; max = medicalKit.MaximumUses; return true; }
            if (kind == UniqueItemKind.Scanner) { var d = GetComponent<ItemDetector>(); if (d != null) { left = d.ScannerUsesRemaining; max = d.ScannerMaxUses; return true; } }
            return false;
        }

        void RefreshUniqueCount()
        {
            string job = JobCharge(out int left, out int max) ? "1 · " + left + "/" + max : "1";
            if (barNumbers[0].text != job) barNumbers[0].text = job;
        }

        public void ShowHotbar() { lastActivity = Time.unscaledTime; hotbar.alpha = 1; if (barGroup != null) barGroup.alpha = 1; }

        void RefreshAmmo()
        {
            if (pistol == null) return;
            if (ammoLabel != null) ammoLabel.text = pistol.Magazine + " / " + pistol.Reserve;
            if (ammoNow == null) return;
            // 직업 장비를 들고 있으면 남은 양 / 최대 (스턴 총 탄·스캐너·구급상자 횟수)
            bool show = !health.IsDead && equipment.SelectedSlot == equipment.JobSlot && JobCharge(out _, out _);
            ammoNow.enabled = ammoReserve.enabled = show;
            if (!show) return;
            JobCharge(out int left, out int max);
            ammoNow.text = left.ToString();
            ammoNow.color = left == 0 ? HudStyle.Danger : HudStyle.Ink;
            ammoReserve.text = "/ " + max;
            float w = ammoReserve.GetPreferredValues(ammoReserve.text).x;
            ammoNow.rectTransform.anchoredPosition = new Vector2(-(w + 8f), -2);
        }

        void OnSlotSelected(int slot) { Refresh(); if (slot >= 1 && slot <= 6) ShowHotbar(); }
        float nextJobRefresh;
        void LateUpdate()
        {
            // 스캐너·구급상자 횟수는 이벤트가 없어서 가끔 다시 그린다
            if (Time.unscaledTime < nextJobRefresh || ammoNow == null) return;
            nextJobRefresh = Time.unscaledTime + 0.25f;
            RefreshAmmo();
        }

        static string KoreanName(FarmingItemKind kind)
        {
            switch (kind)
            {
                case FarmingItemKind.Syringe: return "주사기";
                case FarmingItemKind.Radio: return "무전기";
                case FarmingItemKind.Battery: return "배터리";
                case FarmingItemKind.QuarantineCard: return "검역 카드";
                case FarmingItemKind.Cutter: return "절단기";
                case FarmingItemKind.PowerModule: return "전력 모듈";
                case FarmingItemKind.FuelCoupler: return "연료 커플러";
                case FarmingItemKind.Scanner: return "스캐너";
                case FarmingItemKind.AdminCard: return "관리자 카드";
                case FarmingItemKind.ToolKit: return "공구";
                case FarmingItemKind.PowerCell: return "전력 셀";
                case FarmingItemKind.AmmoPack: return "탄알집";
                default: return FarmingItems.IsMap(kind) ? "지도" : FarmingItems.HudLabel(kind);
            }
        }
    }
}
