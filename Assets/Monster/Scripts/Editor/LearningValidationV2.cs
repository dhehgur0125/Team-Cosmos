#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace VoidLast.Monster.Editor
{
    public static class LearningValidationV2
    {
        static int count;
        static void Check(bool value, string why) { count++; if (!value) throw new Exception("Learning validation: " + why); }
        [MenuItem("Tools/VOID LAST/Learning/Validate Full Policy")]
        public static string Run()
        {
            count = 0;
            var p = new LearningPolicy();
            p.Learn(ChaseContext.Noisy, ChaseTactic.Listen, 5, 0.2f);
            Check(Mathf.Abs(p.Score(ChaseContext.Noisy, ChaseTactic.Listen)-1)<0.0001f, "EMA");
            p.Learn(ChaseContext.Noisy, ChaseTactic.Listen, -1, 0.2f);
            Check(Mathf.Abs(p.Score(ChaseContext.Noisy, ChaseTactic.Listen)-0.6f)<0.0001f, "EMA negative");
            Check(p.Score(ChaseContext.Armed, ChaseTactic.Listen)==0,"Context isolation");
            var copy = new LearningPolicy(); copy.Restore(p.ExportScores(),p.ExportChoices());
            Check(copy.Score(ChaseContext.Noisy,ChaseTactic.Listen)==p.Score(ChaseContext.Noisy,ChaseTactic.Listen),"Round trip");
            bool rejected=false; try { copy.Restore(new float[1],new int[1]); } catch(ArgumentException) {rejected=true;}
            Check(rejected,"Reject partial snapshot");
            int mask=0;
            for(int i=0;i<1000;i++) mask |= 1 << (int)p.Choose(ChaseContext.Normal,0,1,(i+0.5f)/1000f,1);
            Check(mask==127,"All seven implemented tactics selectable");
            for(int i=0;i<7;i++)
                Check(p.Choose(ChaseContext.Normal,1,0,0.3f,1,1<<i)==(ChaseTactic)i,"Capability mask "+i);
            for(int i=0;i<20;i++)
                Check(new LearningPolicy().Choose(ChaseContext.Normal,1,0,i/20f,1)!=ChaseTactic.Direct,"Exploration excludes best");
            Check(LearningPolicy.PursuitLimit(2,50)==2,"2 players limit");
            Check(LearningPolicy.PursuitLimit(3,50)==2,"3 players limit");
            Check(LearningPolicy.PursuitLimit(4,50)==3,"4 players limit");
            Check(LearningPolicy.PursuitLimit(2,0)==1,"Low aggression -1");
            Check(LearningPolicy.PursuitLimit(4,100)==4,"High aggression +1");
            Check(LearningPolicy.PerformanceDelta(true,0,4)==10,"Clean clear +10");
            Check(LearningPolicy.PerformanceDelta(true,4,4)==-15,"Many downs takes precedence");
            Check(LearningPolicy.PerformanceDelta(false,0,2)==0,"No repeat clear bonus");
            Check(LearningPolicy.Curve(0,40,20,8)==40 && LearningPolicy.Curve(100,40,20,8)==8,"Chase cooldown endpoints");
            Check(Mathf.Abs(LearningPolicy.Curve(55,8,15,25)-16)<0.001f,"Search interpolation");
            var snapshot=new AdaptiveChaseDirector.Snapshot { scores=p.ExportScores(),choices=p.ExportChoices(),recent="우회 포위",hint="캐비닛 수색" };
            string json=JsonUtility.ToJson(snapshot);
            Check(System.Text.Encoding.UTF8.GetByteCount(json)<4093,"Fits network variable");
            var restored=JsonUtility.FromJson<AdaptiveChaseDirector.Snapshot>(json);
            Check(restored.scores.Length==49 && restored.choices.Length==49 && restored.recent==snapshot.recent,"Snapshot round trip including Korean");
            Check(AdaptiveChaseDirector.LogHeader().Split(',').Length==AdaptiveChaseDirector.LogValues().Split(',').Length,"CSV columns match");
            p.Clear(); Check(p.Score(ChaseContext.Noisy,ChaseTactic.Listen)==0 && p.Choices(ChaseContext.Normal,ChaseTactic.Flank)==0,"New run clears scores/counts");
            string report="PASS: "+count+" full policy checks";
            Debug.Log("[LearningValidationV2] "+report); return report;
        }
    }
}
#endif
