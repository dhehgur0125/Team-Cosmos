#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class HoldoutValidation
{
    [MenuItem("Tools/VOID LAST/Missions/Validate Holdout Grace")]
    public static string Run()
    {
        var g = new HoldoutGrace(); int n = 0;
        Action<bool, string> check = (ok, msg) => { n++; if (!ok) throw new Exception(msg); };
        g.Reset(10);
        check(g.Advance(false, 9, 10) == 9 && g.Remaining == 1, "First 9 seconds continue");
        check(g.Advance(false, 2, 10) == 1 && g.Remaining == 0, "Crossing boundary only advances one second");
        check(g.Advance(false, 1, 10) == 0, "Empty after 10 seconds pauses");
        check(g.Advance(true, 0.2f, 10) == 0.2f && g.Remaining == 10, "Re-entry resumes and refreshes grace");
        check(g.Advance(false, 10, 10) == 10 && g.Remaining == 0, "New departure gets full grace");
        g.Reset(0); check(g.Advance(false, 1, 0) == 0, "Zero grace restores immediate pause");
        g.Reset(10); check(g.Advance(false, 0, 10) == 0 && g.Remaining == 10, "Paused game does not consume grace");
        check(g.Advance(false, -1, 10) == 0 && g.Remaining == 10, "Negative delta ignored");
        string result = "PASS: " + n + " holdout grace checks"; Debug.Log(result); return result;
    }
}
#endif
