/* [ 코드 설명 ] 지구력 막대 (HP 막대 바로 아래 얇은 줄). FpsHud가 자동으로 붙입니다(프리팹 수정 없음).
   지구력이 가득 차 있으면 막대가 서서히 사라지고, 쓰기 시작하면 나타납니다. 다 써서 못 달리는 동안은 막대가 주황색이 됩니다.
   (다 썼을 때 나던 거친 숨소리는 2026-12-07 삭제) */
using UnityEngine;
using UnityEngine.UI;

namespace VoidLast.Player
{
    [DisallowMultipleComponent]
    public sealed class FpsStaminaHud : MonoBehaviour
    {
        static readonly Color Normal = new Color(0.914f, 0.902f, 0.875f, 0.6f);   // HudStyle 보조 색
        static readonly Color Tired = HudStyle.Warn;

        FpsMotor _motor;
        FpsHealth _health;
        RectTransform _fill;
        Image _fillImage, _back;
        CanvasGroup _group;
        float _width, _shownUntil;

        /// <summary>parent 안 왼쪽 아래 기준 pos에 너비 width, 두께 2px 막대를 만든다 (FpsHud가 HP 막대 아래에 둠)</summary>
        public void Init(RectTransform parent, Vector2 pos, float width)
        {
            _width = width;
            var root = new GameObject("Stamina", typeof(RectTransform), typeof(CanvasGroup));
            var rt = (RectTransform)root.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(width, 2f);
            _group = root.GetComponent<CanvasGroup>();
            _group.alpha = 0f; _group.interactable = false; _group.blocksRaycasts = false;
            _back = MakeImage(rt, "Background", HudStyle.Faint);
            _fillImage = MakeImage(rt, "Fill", Normal);
            _fill = _fillImage.rectTransform;
        }

        static Image MakeImage(RectTransform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = Vector2.zero; rt.sizeDelta = new Vector2(parent.sizeDelta.x, 0);
            var img = go.GetComponent<Image>();
            img.color = color; img.raycastTarget = false;
            return img;
        }

        void Awake() { _motor = GetComponent<FpsMotor>(); _health = GetComponent<FpsHealth>(); }

        void Update()
        {
            if (_motor == null || _fill == null || _motor.IsNetworkProxy) return;
            float s = _motor.Stamina;
            bool dead = _health != null && _health.IsDead;
            _fill.sizeDelta = new Vector2(_width * s, 0);
            _fillImage.color = _motor.Exhausted ? Tired : Normal;
            if (s < 0.999f && !dead) _shownUntil = Time.unscaledTime + 1.2f;
            float target = Time.unscaledTime < _shownUntil ? 1f : 0f;
            _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime * 3f);
        }
    }
}
