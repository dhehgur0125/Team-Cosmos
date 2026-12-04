#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEditor;

namespace VoidLast.Monster.Editor
{
    public static class LearningValidation
    {
        static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        static bool Close(float a, float b) => Math.Abs(a - b) < 0.0001f;

        [MenuItem("Tools/VOID LAST/Learning/Validate Policy")]
        public static string Run()
        {
            var policy = new LearningPolicy();
            policy.Learn(ChaseContext.Armed, ChaseTactic.AvoidShooter, 5f, 0.2f);
            Check(Close(policy.Score(ChaseContext.Armed, ChaseTactic.AvoidShooter), 1f), "First EMA reward");
            policy.Learn(ChaseContext.Armed, ChaseTactic.AvoidShooter, -1f, 0.2f);
            Check(Close(policy.Score(ChaseContext.Armed, ChaseTactic.AvoidShooter), 0.6f), "Second EMA reward");
            Check(Close(policy.Score(ChaseContext.Normal, ChaseTactic.AvoidShooter), 0f), "Contexts must be isolated");
            policy.Learn(ChaseContext.Armed, ChaseTactic.AvoidShooter, float.NaN, 0.2f);
            Check(Close(policy.Score(ChaseContext.Armed, ChaseTactic.AvoidShooter), 0.6f), "NaN protection");
            Check(Close(LearningPolicy.Reward(30, 1, true, true), 0f), "Reward signs");
            Check(Close(LearningPolicy.Reward(900, 0, false, false), 5f), "Reward bounded");
            Check(Close(LearningPolicy.Curve(0, 12, 6, 2), 12), "Low aggression");
            Check(Close(LearningPolicy.Curve(50, 12, 6, 2), 6), "Mid aggression");
            Check(Close(LearningPolicy.Curve(100, 12, 6, 2), 2), "High aggression");
            Check(Close(LearningPolicy.Curve(55, 8, 15, 25), 16), "Interpolation");
            Check(Close(LearningPolicy.Curve(-9, 12, 6, 2), 12), "Aggression clamp");
            var exploring = new LearningPolicy();
            Check(exploring.Choose(ChaseContext.Normal, 1f, 0f, 0f, 1f) != ChaseTactic.Direct, "Exploration differs from best");
            Check(exploring.Choose(ChaseContext.Normal, 1f, 0f, 0.9f, 1f) != ChaseTactic.Direct, "Both exploration branches");
            var baseline = new LearningPolicy(); var trained = new LearningPolicy();
            for (int i = 0; i < 15; i++) trained.Learn(ChaseContext.Normal, ChaseTactic.Flank, 4f, 0.2f);
            int before = 0, after = 0;
            for (int i = 0; i < 1000; i++)
            {
                float pick = (i + 0.5f) / 1000f;
                if (baseline.Choose(ChaseContext.Normal, 0, 1, pick, 1) == ChaseTactic.Flank) before++;
                if (trained.Choose(ChaseContext.Normal, 0, 1, pick, 1) == ChaseTactic.Flank) after++;
            }
            Check(after > before * 2, "Reward must increase tactic frequency");
            Check(new LearningPolicy().Score(ChaseContext.Normal, ChaseTactic.Flank) == 0f, "Fresh session reset");
            string result = "PASS: 15 policy checks; rewarded flank frequency " + before + "/1000 -> " + after + "/1000";
            Debug.Log("[LearningValidation] " + result);
            return result;
        }
    }
}
#endif
