using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VoidLast.Monster
{
    /// <summary>F8 presentation overlay. Read-only; does not reveal player locations.</summary>
    public sealed class LearningDebugHud : MonoBehaviour
    {
        GameObject panel;
        TMP_Text status, history;
        readonly TMP_Text[] labels = new TMP_Text[7];
        readonly Image[] bars = new Image[7];
        bool visible;
        float nextRefresh;
        public void SetVisible(bool value)
        {
            visible = value;
            if (visible && panel == null) Build();
            if (panel != null) panel.SetActive(visible && AdaptiveChaseDirector.Floor > 0);
            nextRefresh = 0;
        }
        void Update()
        {
            if ((Application.isEditor || Debug.isDebugBuild || GameBalance.Current.learningShowDemoHud)
                && Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame && !GameKeys.Listening) SetVisible(!visible);
            if (panel != null && AdaptiveChaseDirector.Floor == 0) panel.SetActive(false);
            if (!visible || panel == null || Time.unscaledTime < nextRefresh) return;
            panel.SetActive(AdaptiveChaseDirector.Floor > 0); nextRefresh = Time.unscaledTime + 0.25f;
            var s = AdaptiveChaseDirector.CurrentSnapshot();
            if (s == null) { status.text = "방장 학습 상태를 기다리는 중"; return; }
            status.text = s.floor + "층 · " + (s.enabled ? "학습 AI" : "고정 AI") + "\n공격성 " + s.aggression.ToString("0")
                + "    추격 " + s.active + " / " + s.maxPursuers + "\n숨기 " + s.hideEntries + "회 · 사격 " + s.shots + "회 · 목소리 " + s.voiceSeconds.ToString("0") + "초";
            for (int t = 0; t < 7; t++)
            {
                float score = 0; int count = 0;
                for (int c = 0; c < 7; c++) { score += s.scores[c * 7 + t]; count += s.choices[c * 7 + t]; }
                score /= 7f;
                labels[t].text = LearningPolicy.Label((ChaseTactic)t) + "  " + score.ToString("+0.00;-0.00;0.00") + "   " + count + "회";
                bars[t].rectTransform.anchorMax = new Vector2(Mathf.Clamp01((score + 5) / 10f), 1f);
                bars[t].color = score < 0 ? new Color(0.9f, 0.35f, 0.3f) : new Color(0.25f, 0.8f, 0.65f);
            }
            history.text = "최근 선택\n" + (string.IsNullOrEmpty(s.recent) ? "아직 추격 기록이 없습니다." : s.recent);
        }
        void Build()
        {
            var canvas = UiKit.NewCanvas("Learning Demo", 850, transform);
            var bg = UiKit.NewImage(canvas, "Learning Panel", new Color(0.035f, 0.05f, 0.07f, 0.96f));
            bg.raycastTarget = false; bg.rectTransform.Place(new Vector2(0, 1), new Vector2(28, -170), new Vector2(510, 720)); panel = bg.gameObject;
            var title = UiKit.NewText(bg.transform, "학습형 추격 AI   <size=18>F8 닫기</size>", 29, Color.white);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(22, -18), new Vector2(466, 42));
            status = UiKit.NewText(bg.transform, "", 21, new Color(0.75f, 0.85f, 0.9f));
            status.rectTransform.Place(new Vector2(0, 1), new Vector2(22, -68), new Vector2(466, 98));
            var note = UiKit.NewText(bg.transform, "상황별 점수 평균 (-5 ~ +5) · 횟수는 현재 층", 17, Color.gray);
            note.rectTransform.Place(new Vector2(0, 1), new Vector2(22, -164), new Vector2(466, 28));
            for (int i = 0; i < 7; i++)
            {
                labels[i] = UiKit.NewText(bg.transform, "", 21, Color.white);
                labels[i].rectTransform.Place(new Vector2(0, 1), new Vector2(22, -198 - i * 49), new Vector2(466, 27));
                var track = UiKit.NewImage(bg.transform, "Score " + i, new Color(0.13f, 0.17f, 0.2f));
                track.raycastTarget = false; track.rectTransform.Place(new Vector2(0, 1), new Vector2(22, -228 - i * 49), new Vector2(466, 8));
                bars[i] = UiKit.NewImage(track.transform, "Fill", Color.green); bars[i].rectTransform.Fill(); bars[i].raycastTarget = false;

            }
            history = UiKit.NewText(bg.transform, "", 19, new Color(0.8f, 0.85f, 0.9f));
            history.rectTransform.Place(new Vector2(0, 1), new Vector2(22, -550), new Vector2(466, 156));
        }
    }
}
