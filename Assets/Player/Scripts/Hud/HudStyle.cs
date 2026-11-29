/* [ 코드 설명 ] 게임 화면(HUD) 공통 규칙 — "시안 C · 최소 표시" (claude.ai/artifact/AAnTidyfzQPxLYfikZvkND).
   상자 없이 글자·얇은 선·아이콘만 쓰고, 어두운 장면에서도 읽히도록 글자 뒤에 부드러운 그림자를 깐다.
   색: 뼈 흰색(Ink) 한 가지 + 위험 빨강. 글꼴: NotoSansKR SDF.
   ESC 메뉴·설정·시작 화면·로비는 이 파일을 쓰지 않는다(그대로 둠). */
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VoidLast.Player
{
    public enum HudGlyph { Pistol, Melee, Medkit, Stun, Syringe, Ammo, Mic, Empty }

    public static class HudStyle
    {
        // ------------------------------------------------------------------ 색
        public static readonly Color Ink = new Color(0.953f, 0.945f, 0.925f, 1f);       // #F3F1EC 강조 글자
        public static readonly Color Soft = new Color(0.914f, 0.902f, 0.875f, 0.9f);    // #E9E6DF 보통 글자
        public static readonly Color Dim = new Color(0.914f, 0.902f, 0.875f, 0.5f);     // 보조 글자
        public static readonly Color Faint = new Color(0.914f, 0.902f, 0.875f, 0.18f);  // 막대 바탕
        public static readonly Color Danger = new Color(0.878f, 0.325f, 0.247f, 1f);    // #E0533F
        public static readonly Color Warn = new Color(0.98f, 0.72f, 0.45f, 1f);         // 지쳤을 때 등
        public const string DimHex = "#E9E6DF80", SoftHex = "#E9E6DFE6", DangerHex = "#E0533F", WarnHex = "#FAB873";
        public const float Margin = 56f;

        // ------------------------------------------------------------------ 글꼴 · 그림자
        static HudTheme _theme;
        static bool _themeLoaded;
        static TMP_FontAsset _font;
        static readonly Dictionary<TMP_FontAsset, Material> ShadowMats = new Dictionary<TMP_FontAsset, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _theme = null; _themeLoaded = false; _font = null; ShadowMats.Clear(); }

        static HudTheme Theme
        {
            get
            {
                if (!_themeLoaded) { _themeLoaded = true; _theme = Resources.Load<HudTheme>("Hud/HudTheme"); }
                return _theme;
            }
        }

        public static TMP_FontAsset Font
        {
            get
            {
                if (_font == null) _font = Theme != null && Theme.font != null ? Theme.font : LootFeedback.KoreanFont();
                return _font;
            }
        }

        /// <summary>글자 뒤 부드러운 그림자(언더레이)를 켠 재질. 글꼴마다 하나만 만든다.</summary>
        public static Material ShadowMaterial(TMP_FontAsset font)
        {
            if (font == null || font.material == null) return null;
            if (ShadowMats.TryGetValue(font, out var m) && m != null) return m;
            m = new Material(font.material) { name = font.material.name + " (HUD Shadow)" };
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.9f));
            m.SetFloat("_UnderlayOffsetX", 0f);
            m.SetFloat("_UnderlayOffsetY", -0.35f);
            m.SetFloat("_UnderlayDilate", 0.35f);
            m.SetFloat("_UnderlaySoftness", 0.65f);
            ShadowMats[font] = m;
            return m;
        }

        /// <summary>최소 표시 스타일 글자 (그림자 있음, 줄바꿈 없음)</summary>
        public static TMP_Text Text(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align, TMP_FontAsset font = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            ApplyText(t, font);
            t.text = text ?? ""; t.fontSize = size; t.color = color; t.alignment = align;
            return t;
        }

        /// <summary>이미 있는 TMP 글자에 HUD 글꼴·그림자를 입힌다</summary>
        public static void ApplyText(TMP_Text t, TMP_FontAsset font = null)
        {
            if (t == null) return;
            var f = font != null ? font : Font;
            if (f != null) t.font = f;
            var m = ShadowMaterial(t.font);
            if (m != null) t.fontSharedMaterial = m;
            t.raycastTarget = false; t.richText = true;
            t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Overflow;
        }

        /// <summary>예전 글자(UnityEngine.UI.Text)용: 그림자 컴포넌트를 붙이고 색을 맞춘다</summary>
        public static void ApplyLegacy(Text t, int size, Color color)
        {
            if (t == null) return;
            t.fontSize = size; t.color = color; t.raycastTarget = false;
            var s = t.GetComponent<UnityEngine.UI.Shadow>() ?? t.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            s.effectColor = new Color(0, 0, 0, 0.85f); s.effectDistance = new Vector2(1.5f, -1.5f);
        }

        public static Image Img(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color; img.raycastTarget = false; img.sprite = sprite;
            return img;
        }

        public static RectTransform Group(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>1920×1080 기준 화면 위 캔버스</summary>
        public static Canvas Canvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
        }

        public static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }

        /// <summary>가로 막대 (바탕 + 채움). fill은 왼쪽 기준으로 늘어난다.</summary>
        public static Image Bar(Transform parent, string name, Vector2 anchor, Vector2 pos, float width, float height, Color back, Color fill, out Image backImage)
        {
            backImage = Img(parent, name, back);
            Place(backImage.rectTransform, anchor, new Vector2(0, 0.5f), pos, new Vector2(width, height));
            var f = Img(backImage.transform, "Fill", fill);
            var r = f.rectTransform;
            r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0, 0.5f);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return f;
        }

        /// <summary>SetBar로 채움 비율을 바꾼다 (0~1)</summary>
        public static void SetBar(Image fill, float t)
        {
            if (fill == null) return;
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(t), 1);
        }

        // ------------------------------------------------------------------ 아이콘 테두리 재질
        static Material _outline;
        public static Material IconOutline
        {
            get
            {
                if (_outline == null && Theme != null) _outline = Theme.iconOutline;
                return _outline;
            }
        }

        // ------------------------------------------------------------------ 코드로 그린 그림
        static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();

        /// <summary>둥근 고리 (안내 F 둘레). 128px, 두께 5px</summary>
        public static Sprite Ring => Cached("ring", () => Radial(128, (d) => Mathf.Clamp01(2.6f - Mathf.Abs(d - 60f))));
        /// <summary>꽉 찬 원</summary>
        public static Sprite Disc => Cached("disc", () => Radial(64, (d) => Mathf.Clamp01(31.5f - d)));

        public static Sprite Glyph(HudGlyph g) => Cached("glyph_" + g, () => DrawGlyph(g));

        static Sprite Cached(string key, System.Func<Sprite> make)
        {
            if (Sprites.TryGetValue(key, out var s) && s != null) return s;
            s = make();
            Sprites[key] = s;
            return s;
        }

        static Sprite Radial(int size, System.Func<float, float> alpha)
        {
            var tex = NewTexture(size);
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(alpha(d) * 255));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        static Texture2D NewTexture(int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        }

        // 24×24 칸 좌표(위가 0)로 적은 선 그림. 각 배열 = 이어진 선 하나 (x, y, x, y …)
        static float[][] Lines(HudGlyph g)
        {
            switch (g)
            {
                case HudGlyph.Pistol: return new[] { new[] { 3f, 8, 19, 8, 20.5f, 6.5f, 21, 6.5f, 21, 11, 16.5f, 11, 15.5f, 13, 12, 13, 10.8f, 18, 7.5f, 18, 8.7f, 13, 3, 13, 3, 8 } };
                case HudGlyph.Melee: return new[] { new[] { 4f, 18, 17, 5, 20, 5.5f, 19.5f, 8.5f, 7, 21, 4, 18 }, new[] { 3f, 21, 6, 18 } };
                case HudGlyph.Medkit: return new[] { new[] { 3f, 7, 21, 7, 21, 20, 3, 20, 3, 7 }, new[] { 9f, 7, 9, 4.5f, 15, 4.5f, 15, 7 }, new[] { 12f, 10.5f, 12, 16.5f }, new[] { 9f, 13.5f, 15, 13.5f } };
                case HudGlyph.Syringe: return new[] { new[] { 18f, 2, 22, 6 }, new[] { 20f, 4, 17, 7 }, new[] { 14.5f, 5.5f, 18.5f, 9.5f }, new[] { 16.5f, 7.5f, 8, 16, 5, 16, 5, 13, 13.5f, 4.5f }, new[] { 5f, 19, 2, 22 } };
                case HudGlyph.Ammo: return new[] { new[] { 5f, 21, 5, 10, 7, 5, 9, 10, 9, 21, 5, 21 }, new[] { 10.5f, 21, 10.5f, 10, 12.5f, 5, 14.5f, 10, 14.5f, 21, 10.5f, 21 }, new[] { 16f, 21, 16, 10, 18, 5, 20, 10, 20, 21, 16, 21 } };
                case HudGlyph.Mic: return new[] { new[] { 9f, 6, 9, 11, 10, 13, 12, 14, 14, 13, 15, 11, 15, 6, 14, 4, 12, 3, 10, 4, 9, 6 }, new[] { 5f, 11, 6, 14.5f, 9, 17.3f, 12, 18, 15, 17.3f, 18, 14.5f, 19, 11 }, new[] { 12f, 18, 12, 21 } };
                case HudGlyph.Stun:
                {
                    var list = new List<float[]>();
                    var circle = new List<float>();
                    for (int i = 0; i <= 24; i++) { float a = i / 24f * Mathf.PI * 2; circle.Add(12 + Mathf.Cos(a) * 3.6f); circle.Add(12 + Mathf.Sin(a) * 3.6f); }
                    list.Add(circle.ToArray());
                    for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; list.Add(new[] { 12 + Mathf.Cos(a) * 6.5f, 12 + Mathf.Sin(a) * 6.5f, 12 + Mathf.Cos(a) * 9.5f, 12 + Mathf.Sin(a) * 9.5f }); }
                    return list.ToArray();
                }
                default: // 빈 칸: 작은 동그라미
                {
                    var circle = new List<float>();
                    for (int i = 0; i <= 16; i++) { float a = i / 16f * Mathf.PI * 2; circle.Add(12 + Mathf.Cos(a) * 2.2f); circle.Add(12 + Mathf.Sin(a) * 2.2f); }
                    return new[] { circle.ToArray() };
                }
            }
        }

        static Sprite DrawGlyph(HudGlyph g)
        {
            const int size = 96;
            const float scale = size / 24f;
            float half = (g == HudGlyph.Empty ? 0.9f : 1.5f) * scale * 0.5f;
            var lines = Lines(g);
            var segs = new List<Vector4>();
            foreach (var l in lines)
                for (int i = 0; i + 3 < l.Length; i += 2)
                    segs.Add(new Vector4(l[i] * scale, (24 - l[i + 1]) * scale, l[i + 2] * scale, (24 - l[i + 3]) * scale));
            var tex = NewTexture(size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float best = float.MaxValue;
                    foreach (var s in segs)
                    {
                        var a = new Vector2(s.x, s.y); var b = new Vector2(s.z, s.w);
                        var ab = b - a; float len = ab.sqrMagnitude;
                        float t = len > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len) : 0;
                        float d = (p - (a + ab * t)).magnitude;
                        if (d < best) best = d;
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(half - best + 0.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    /// <summary>
    /// 화면 가운데 아래 안내: 키를 동그라미 안에 넣고, 길게 누르는 동안 동그라미 둘레가 차오른다.
    /// Set("[F] 길게 눌러 문 열기   보조 설명", 0.4f) 처럼 쓰던 글자를 그대로 넣으면 키·본문·보조 설명으로 나눠 보여 준다.
    /// </summary>
    public sealed class HudPrompt
    {
        readonly RectTransform _root, _keyRoot;
        readonly Image _ringBack, _ring;
        readonly TMP_Text _key, _label, _sub;
        string _last;
        float _lastProgress = -1f;

        public HudPrompt(Transform parent, float y, TMP_FontAsset font = null)
        {
            _root = HudStyle.Group(parent, "Prompt");
            HudStyle.Place(_root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(1200, 140));
            _keyRoot = HudStyle.Group(_root, "Key");
            HudStyle.Place(_keyRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(48, 48));
            var shade = HudStyle.Img(_keyRoot, "Shade", new Color(0, 0, 0, 0.35f), HudStyle.Disc);
            HudStyle.Stretch(shade.rectTransform);
            _ringBack = HudStyle.Img(_keyRoot, "RingBack", HudStyle.Faint, HudStyle.Ring);
            HudStyle.Stretch(_ringBack.rectTransform);
            _ring = HudStyle.Img(_keyRoot, "Ring", HudStyle.Ink, HudStyle.Ring);
            HudStyle.Stretch(_ring.rectTransform);
            _ring.type = Image.Type.Filled; _ring.fillMethod = Image.FillMethod.Radial360; _ring.fillOrigin = (int)Image.Origin360.Top; _ring.fillClockwise = true; _ring.fillAmount = 0;
            _key = HudStyle.Text(_keyRoot, "Letter", "", 18, HudStyle.Ink, TextAlignmentOptions.Center, font);
            _key.fontStyle = FontStyles.Bold;
            HudStyle.Stretch(_key.rectTransform);
            _label = HudStyle.Text(_root, "Label", "", 19, HudStyle.Soft, TextAlignmentOptions.Center, font);
            _sub = HudStyle.Text(_root, "Sub", "", 15, HudStyle.Dim, TextAlignmentOptions.Center, font);
            _root.gameObject.SetActive(false);
        }

        public RectTransform Root => _root;
        public bool Visible => _root.gameObject.activeSelf;

        public void Set(string text, float progress = 0f)
        {
            text = text ?? "";
            progress = Mathf.Clamp01(progress);
            if (text == _last && Mathf.Abs(progress - _lastProgress) < 0.002f) return;
            _lastProgress = progress;
            if (text != _last)
            {
                _last = text;
                _root.gameObject.SetActive(text.Length > 0);
                if (text.Length == 0) return;
                string key = null, body = text.Trim();
                if (body.StartsWith("["))
                {
                    int close = body.IndexOf(']');
                    if (close > 1 && close <= 12) { key = body.Substring(1, close - 1); body = body.Substring(close + 1).TrimStart(); }
                }
                bool hold = body.StartsWith("길게 눌러 ");
                if (hold) body = body.Substring(6);
                string sub = "";
                int gap = body.IndexOf("   ", System.StringComparison.Ordinal);
                if (gap > 0) { sub = body.Substring(gap).Trim(); body = body.Substring(0, gap).Trim(); }
                if (hold) sub = sub.Length > 0 ? "길게 누르기 · " + sub : "길게 누르기";

                bool hasKey = !string.IsNullOrEmpty(key);
                _keyRoot.gameObject.SetActive(hasKey);
                if (hasKey) { _key.text = key; _key.fontSize = key.Length <= 1 ? 18 : key.Length <= 3 ? 13 : 10; }
                _label.text = body;
                float top = hasKey ? -58f : 0f;
                HudStyle.Place(_label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, top), new Vector2(1200, 28));
                _sub.text = sub;
                HudStyle.Place(_sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, top - 28), new Vector2(1200, 22));
            }
            if (_ring != null) _ring.fillAmount = progress;
        }
    }
}
