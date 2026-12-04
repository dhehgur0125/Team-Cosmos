using System;

namespace VoidLast.Monster
{
    public enum ChaseTactic { Direct, Flank, AvoidShooter, Ambush, SearchHiding, Listen, Isolate }
    public enum ChaseContext { Normal, Grouped, FrequentHiding, Armed, Noisy, RepeatedRoute, Separated }

    [Serializable]
    public sealed class LearningPolicy
    {
        public const int Tactics = 7, Contexts = 7;
        readonly float[] scores = new float[Tactics * Contexts];
        readonly int[] choices = new int[Tactics * Contexts];
        public float Score(ChaseContext c, ChaseTactic t) => scores[(int)c * Tactics + (int)t];
        public int Choices(ChaseContext c, ChaseTactic t) => choices[(int)c * Tactics + (int)t];
        public float[] ExportScores() => (float[])scores.Clone();
        public int[] ExportChoices() => (int[])choices.Clone();
        public void Clear() { Array.Clear(scores, 0, scores.Length); Array.Clear(choices, 0, choices.Length); }
        public void Restore(float[] values, int[] counts)
        {
            if (values == null || counts == null || values.Length != scores.Length || counts.Length != choices.Length)
                throw new ArgumentException("Invalid learning snapshot size");
            for (int i = 0; i < scores.Length; i++) if (!float.IsFinite(values[i]) || counts[i] < 0) throw new ArgumentException("Invalid learning snapshot value");
            Array.Copy(values, scores, scores.Length); Array.Copy(counts, choices, choices.Length);
        }
        public ChaseTactic Choose(ChaseContext context, float exploration, float roll, float pick, float tacticalWeight, int allowedMask = 127)
        {
            var weights = new float[Tactics]; int best = -1, available = 0; float total = 0;
            for (int i = 0; i < Tactics; i++)
            {
                if ((allowedMask & (1 << i)) == 0) continue;
                available++;
                float prior = i == 0 ? 1f : 0.55f;
                if ((context == ChaseContext.Grouped && i == 1) || (context == ChaseContext.Armed && i == 2)
                    || (context == ChaseContext.RepeatedRoute && i == 3) || (context == ChaseContext.FrequentHiding && i == 4)
                    || (context == ChaseContext.Noisy && i == 5) || (context == ChaseContext.Separated && i == 6)) prior += 1.1f;
                weights[i] = Math.Max(0.05f, prior + Score(context, (ChaseTactic)i));
                if (i == 1 || i == 3 || i == 4) weights[i] *= Math.Max(0.1f, tacticalWeight);
                total += weights[i]; if (best < 0 || weights[i] > weights[best]) best = i;
            }
            if (best < 0) best = 0;
            int selected = best;
            if (available > 1 && roll < Math.Clamp(exploration, 0f, 1f))
            {
                int rank = Math.Min(available - 2, (int)(Math.Clamp(pick, 0f, 0.999999f) * (available - 1)));
                for (int i = 0; i < Tactics; i++) if (i != best && weights[i] > 0 && rank-- == 0) { selected = i; break; }
            }
            else if (total > 0)
            {
                float cursor = Math.Clamp(pick, 0f, 0.999999f) * total;
                for (int i = 0; i < Tactics; i++) { cursor -= weights[i]; if (weights[i] > 0 && cursor < 0) { selected = i; break; } }
            }
            choices[(int)context * Tactics + selected]++;
            return (ChaseTactic)selected;
        }
        public void Learn(ChaseContext c, ChaseTactic t, float reward, float rate)
        {
            if (!float.IsFinite(reward) || !float.IsFinite(rate)) return;
            rate = Math.Clamp(rate, 0f, 1f); int i = (int)c * Tactics + (int)t;
            scores[i] = scores[i] * (1f - rate) + Math.Clamp(reward, -5f, 5f) * rate;
        }
        public static float Reward(float damage, int stuns, bool forcedHide, bool quicklyLost)
            => Math.Clamp(damage / 30f + (forcedHide ? 1f : 0f) - stuns - (quicklyLost ? 1f : 0f), -5f, 5f);
        public static float Curve(float a, float low, float middle, float high)
        { a = Math.Clamp(a, 0f, 100f); return a <= 50f ? low + (middle - low) * a / 50f : middle + (high - middle) * (a - 50f) / 50f; }
        public static int PursuitLimit(int players, float aggression) => Math.Clamp((players >= 4 ? 3 : 2) + (aggression >= 75 ? 1 : aggression <= 25 ? -1 : 0), 1, 4);
        public static int PerformanceDelta(bool newlyCleared, int downs, int players)
            => downs >= Math.Max(2, players) ? -15 : newlyCleared && downs == 0 ? 10 : 0;
        public static string Label(ChaseTactic tactic)
        {
            switch (tactic) { case ChaseTactic.Flank: return "우회 포위"; case ChaseTactic.AvoidShooter: return "사수 피하기";
                case ChaseTactic.Ambush: return "길목 매복"; case ChaseTactic.SearchHiding: return "숨은 곳 수색";
                case ChaseTactic.Listen: return "귀 기울이기"; case ChaseTactic.Isolate: return "낙오자 노리기"; default: return "정면 추격"; }
        }
    }
}
