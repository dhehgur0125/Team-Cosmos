// 8단계 비교 시험 중 사람 없이 할 수 있는 부분: 학습 정책 시뮬레이션
// 메뉴: Tools/VOID LAST/Learning/Run Step 8 Simulation
//  - 게임과 같은 코드(LearningPolicy, AdaptiveChaseDirector.DetectContext/RecentWindow/TacticMask)를 그대로 쓰고,
//    "대원 행동"과 "전술이 먹혔는지"만 아래 가정(Outcome)으로 흉내 낸다.
//  - 1부: 학습 효과 조정값(기본 가중치·보상 배율·고르는 방식·최근 기록 반감기) 조합 비교
//  - 2부: 지금 GameBalance 값으로 반복 행동·방식 바꾸기·사격 팀 시험
//  - 결과: Docs/Step8/simulation_summary.md, Docs/Step8/simulation_curves.csv
// 가정이 바뀌면 숫자도 바뀐다. 이 시험은 "학습이 가정한 대로 따라가는가"를 보는 것이고, 실제 사람에게 효과가 있는지는 이용자 시험으로 본다.
#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VoidLast.Monster.Editor
{
    public static class LearningSimulation
    {
        const int Runs = 500, Players = 3, ChasesPerFloor = 8, Seconds = 60, Seed = 8008;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        enum Style { Baseline, Hide, Talk, Group, HideAndStun }
        enum Mode { Learning, PriorOnly, Fixed }

        public struct Tuning
        {
            public string name; public float prior, rewardScale, halfLife, temperature; public bool greedy;
            public Tuning(string name, float prior, float rewardScale, bool greedy, float halfLife, float temperature = 0f) { this.name = name; this.prior = prior; this.rewardScale = rewardScale; this.greedy = greedy; this.halfLife = halfLife; this.temperature = temperature; }
            public static Tuning FromBalance(string name) { var b = GameBalance.Current; return new Tuning(name, b.learningPriorBonus, b.learningRewardScale, b.learningGreedy, b.learningContextHalfLife, b.learningTemperature); }
            public string Describe() => $"기본 가중치 {prior:0.0} · 보상 ×{rewardScale:0.#} · {(greedy ? "1등 위주" : temperature > 0 ? "softmax 온도 " + temperature.ToString("0.##", Inv) : "비율 추첨")} · 상황 판단 {(halfLife > 0 ? "최근 " + halfLife.ToString("0", Inv) + "초" : "층 누적")}";
        }

        // 층 순서와 몬스터 배치표 (남은 구현 목록 PDF): 4층 촉수1·눈있는1 / 3층 촉수1·개구리1·눈있는1 / 2층 촉수2·개구리1·눈있는1·눈없는대형1
        static readonly int[] FloorOrder = { 4, 3, 2 };
        static GameBalance.MonsterKind[] Monsters(int floor)
        {
            switch (floor)
            {
                case 4: return new[] { GameBalance.MonsterKind.Tentacle, GameBalance.MonsterKind.EyedLarge };
                case 3: return new[] { GameBalance.MonsterKind.Tentacle, GameBalance.MonsterKind.Frog, GameBalance.MonsterKind.EyedLarge };
                default: return new[] { GameBalance.MonsterKind.Tentacle, GameBalance.MonsterKind.Tentacle, GameBalance.MonsterKind.Frog, GameBalance.MonsterKind.EyedLarge, GameBalance.MonsterKind.BlindLarge };
            }
        }
        static float StartAggression(int floor) => floor == 4 ? 35 : floor == 3 ? 45 : 55;

        /// <summary>이 행동을 하는 팀에게 "맞는" 전술 (가정)</summary>
        static ChaseTactic Effective(Style s)
        {
            switch (s)
            {
                case Style.Hide: return ChaseTactic.SearchHiding;
                case Style.Talk: return ChaseTactic.Listen;
                case Style.Group: return ChaseTactic.Flank;
                case Style.HideAndStun: return ChaseTactic.Ambush;   // 숨은 곳을 뒤지면 스턴을 맞으니, 길목에서 기다리는 쪽이 먹힌다고 가정
                default: return ChaseTactic.Direct;
            }
        }

        /// <summary>한 번의 추격 결과 → LearningPolicy.Reward 와 같은 식의 보상 (가정한 확률)</summary>
        static float Outcome(Style s, ChaseTactic t, float strength, System.Random r, bool shooters)
        {
            float success = t == Effective(s) ? strength : t == ChaseTactic.Direct ? 0.30f : 0.22f;
            float stunChance = 0.10f + (shooters ? 0.15f : 0f);
            if (s == Style.HideAndStun && t == ChaseTactic.SearchHiding) stunChance = 0.75f;   // 캐비닛을 열면 기다리던 대원이 스턴
            bool hit = r.NextDouble() < success;
            float damage = hit && r.NextDouble() < 0.5 ? 30f : 0f;
            bool forcedHide = hit && damage == 0;
            int stuns = r.NextDouble() < stunChance ? 1 : 0;
            bool quicklyLost = !hit && r.NextDouble() < 0.5;
            return LearningPolicy.Reward(damage, stuns, forcedHide, quicklyLost);
        }

        /// <summary>추격 사이 60초 동안의 팀 행동을 1초씩 층 기록과 최근 기록에 쌓는다 (게임의 1초 표본과 같게)</summary>
        static void Play(AdaptiveChaseDirector.FloorTelemetry t, AdaptiveChaseDirector.RecentWindow w, float halfLife, Style s, System.Random r, bool shooters)
        {
            bool hide = s == Style.Hide || s == Style.HideAndStun, talk = s == Style.Talk, group = s == Style.Group;
            int shotAt = shooters && r.NextDouble() < 0.5 ? r.Next(Seconds) : -1;   // "보통 팀": 추격 두 번에 한 발꼴로 쏜다
            int pairs = Players * (Players - 1) / 2; float pair = group ? 5f : 14f;
            for (int sec = 0; sec < Seconds; sec++)
            {
                w.Decay(1f, halfLife);
                t.playerSeconds += Players; w.playerSeconds += Players;
                if (hide) { t.hiddenSeconds += Players * 0.35f; w.hiddenSeconds += Players * 0.35f; }
                float voice = Players * (talk ? 0.30f : 0.04f);   // 아무 팀이나 조금은 말한다
                if (talk) t.normalVoiceSeconds += voice; else t.quietVoiceSeconds += voice;
                w.voiceSeconds += voice;
                t.pairDistanceSum += pair * pairs; t.pairSamples += pairs; w.pairDistanceSum += pair * pairs; w.pairSamples += pairs;
                if (!group) { t.aloneSeconds += Players * 0.10f; w.aloneSeconds += Players * 0.10f; }
                if (sec == shotAt) { t.shots++; w.shots++; }
            }
            if (hide) t.hideEntries += 2;
        }

        sealed class Curve
        {
            public double[] p = new double[FloorOrder.Length * ChasesPerFloor], top = new double[FloorOrder.Length * ChasesPerFloor], ctx = new double[FloorOrder.Length * ChasesPerFloor];
        }

        /// <summary>한 시나리오: style(앞부분) → switchTo(switchAt 번째 추격부터). switchAt &lt; 0 이면 바꾸지 않음</summary>
        static Curve Run(Tuning tune, Mode mode, Style style, Style switchTo, int switchAt, float strength, bool shooters, int seed)
        {
            var c = new Curve();
            var r = new System.Random(seed);
            float exploration = GameBalance.Current.learningExploration, rate = GameBalance.Current.learningRate;
            for (int run = 0; run < Runs; run++)
            {
                var policy = new LearningPolicy { PriorBonus = tune.prior, Greedy = tune.greedy, Temperature = tune.temperature };
                int k = 0;
                foreach (int floor in FloorOrder)
                {
                    var t = new AdaptiveChaseDirector.FloorTelemetry();   // 게임처럼 층마다 기록을 새로 쌓는다 (점수는 판 내내 유지)
                    var w = new AdaptiveChaseDirector.RecentWindow();
                    var kinds = Monsters(floor);
                    float tactical = LearningPolicy.Curve(StartAggression(floor), 0.5f, 1f, 1.5f);
                    for (int i = 0; i < ChasesPerFloor; i++, k++)
                    {
                        var now = switchAt >= 0 && k >= switchAt ? switchTo : style;
                        Play(t, w, tune.halfLife, now, r, shooters);
                        var context = AdaptiveChaseDirector.DetectContext(t, tune.halfLife > 0 ? w : null);
                        var want = Effective(now);
                        // 맞는 전술을 쓸 수 있는 몬스터가 추격한다고 본다 (귀 기울이기는 눈 없는 몬스터만 가능)
                        GameBalance.MonsterKind kind;
                        do kind = kinds[r.Next(kinds.Length)]; while ((AdaptiveChaseDirector.TacticMask(kind) & (1 << (int)want)) == 0 && Array.Exists(kinds, x => (AdaptiveChaseDirector.TacticMask(x) & (1 << (int)want)) != 0));
                        int mask = mode == Mode.Fixed ? 1 : AdaptiveChaseDirector.TacticMask(kind);
                        c.p[k] += policy.Probability(context, want, exploration, tactical, mask);
                        policy.Weights(context, tactical, mask, out int best, out _, out _);
                        if (best == (int)want) c.top[k]++;
                        if (context == Context(now)) c.ctx[k]++;
                        var chosen = policy.Choose(context, exploration, (float)r.NextDouble(), (float)r.NextDouble(), tactical, mask);
                        if (mode == Mode.Learning) policy.Learn(context, chosen, tune.rewardScale * Outcome(now, chosen, strength, r, shooters), rate);
                    }
                }
            }
            for (int i = 0; i < c.p.Length; i++) { c.p[i] /= Runs; c.top[i] /= Runs; c.ctx[i] /= Runs; }
            return c;
        }

        static ChaseContext Context(Style s)
        {
            switch (s)
            {
                case Style.Hide: case Style.HideAndStun: return ChaseContext.FrequentHiding;
                case Style.Talk: return ChaseContext.Noisy;
                case Style.Group: return ChaseContext.Grouped;
                default: return ChaseContext.Normal;
            }
        }

        static string Pct(double v) => (v * 100).ToString("0", Inv) + "%";
        static double Avg(double[] a, int from, int to) { double s = 0; for (int i = from; i < to; i++) s += a[i]; return s / (to - from); }
        static int FirstAtLeast(double[] a, int from, double value) { for (int i = from; i < a.Length; i++) if (a[i] >= value) return i - from + 1; return -1; }
        static int N => FloorOrder.Length * ChasesPerFloor;

        /// <summary>비교하는 조정값 조합 (기존 + 하나씩 + 섞어서)</summary>
        public static Tuning[] Candidates => new[]
        {
            new Tuning("기존", 1.1f, 1f, false, 0f),
            new Tuning("A 기본값 낮춤", 0.4f, 1f, false, 0f),
            new Tuning("B 보상 ×3", 1.1f, 3f, false, 0f),
            new Tuning("C 1등 위주", 1.1f, 1f, true, 0f),
            new Tuning("D 최근 60초", 1.1f, 1f, false, 60f),
            new Tuning("C+D", 1.1f, 1f, true, 60f),
            new Tuning("C+D, 기본값 0.6", 0.6f, 1f, true, 60f),
            new Tuning("C+D, 기본값 0.6, 보상 ×2", 0.6f, 2f, true, 60f),
            new Tuning("C+D, 기본값 0.3, 보상 ×2", 0.3f, 2f, true, 60f),
            new Tuning("C+D(90초), 기본값 0.6, 보상 ×2", 0.6f, 2f, true, 90f),
            new Tuning("D + softmax 0.3", 1.1f, 1f, false, 60f, 0.3f),
            new Tuning("D + softmax 0.3, 기본값 0.6, 보상 ×2", 0.6f, 2f, false, 60f, 0.3f),
            new Tuning("D + softmax 0.4, 기본값 0.6, 보상 ×2", 0.6f, 2f, false, 60f, 0.4f),
            new Tuning("D + softmax 0.4, 기본값 0.8, 보상 ×3 (채택)", 0.8f, 3f, false, 60f, 0.4f),
        };

        /// <summary>한 조합의 요약 지표</summary>
        public struct Score
        {
            public double repeatLast, repeatFirst, priorOnlyLast, counterLast, switchAfter3, armedLast; public int switchTo50;
            public double LearningGain => repeatLast - priorOnlyLast;
        }

        public static Score Evaluate(Tuning t)
        {
            int n = N; var s = new Score();
            foreach (var style in new[] { Style.Hide, Style.Talk, Style.Group })
            {
                var learn = Run(t, Mode.Learning, style, style, -1, 0.6f, false, Seed);
                var prior = Run(t, Mode.PriorOnly, style, style, -1, 0.6f, false, Seed);
                s.repeatLast += Avg(learn.p, n - 3, n) / 3; s.repeatFirst += Avg(learn.p, 0, 3) / 3; s.priorOnlyLast += Avg(prior.p, n - 3, n) / 3;
            }
            s.counterLast = Avg(Run(t, Mode.Learning, Style.HideAndStun, Style.HideAndStun, -1, 0.6f, false, Seed).p, n - 3, n);
            var sw = Run(t, Mode.Learning, Style.Hide, Style.Talk, 12, 0.6f, false, Seed + 12);
            s.switchAfter3 = Avg(sw.p, 12, 15); s.switchTo50 = FirstAtLeast(sw.p, 12, 0.5);
            s.armedLast = Avg(Run(t, Mode.Learning, Style.Talk, Style.Talk, -1, 0.6f, true, Seed + 99).p, n - 3, n);
            return s;
        }

        [MenuItem("Tools/VOID LAST/Learning/Run Step 8 Simulation")]
        public static string RunAll()
        {
            Directory.CreateDirectory("Docs/Step8");
            int n = N;
            var csv = new StringBuilder("scenario,mode,strength,chase,floor,p_effective,effective_is_top,context_matches\n");
            var md = new StringBuilder();
            md.AppendLine("# 8단계 시뮬레이션 결과");
            md.AppendLine();
            md.AppendLine($"- 실행: {DateTime.Now:yyyy-MM-dd HH:mm} · 판 {Runs}번 평균 · 대원 {Players}명 · 층 순서 4→3→2층 · 층마다 추격 {ChasesPerFloor}번 · 추격 사이 {Seconds}초 (1초 표본)");
            md.AppendLine($"- 게임 값: 탐색 {GameBalance.Current.learningExploration:0.00} · 학습률 {GameBalance.Current.learningRate:0.00} · 공격성 시작 4층 35 / 3층 45 / 2층 55 (시뮬레이션에서는 난이도 조절 없음)");
            md.AppendLine("- 게임과 같은 코드: LearningPolicy(점수·선택), AdaptiveChaseDirector.DetectContext·RecentWindow(상황 판단), TacticMask(몬스터 감각)");
            md.AppendLine("- **가정** (게임 코드가 아님): 맞는 전술의 성공 확률 0.6 (2부는 0.45 / 0.6 / 0.75도), 정면 추격 0.30, 나머지 0.22. 성공하면 절반은 피해 30, 절반은 숨게 만듦. 실패하면 절반은 금방 놓침. 스턴 10% (총 쏘는 팀 25%).");
            md.AppendLine("- p = 그 추격에서 맞는 전술을 고를 확률 (정확한 값)");
            md.AppendLine();

            md.AppendLine("## 1부. 학습 효과 조정값 비교");
            md.AppendLine();
            md.AppendLine("| 조합 | 반복 행동: 마지막 3번 | 학습이 더한 몫 | 대조(기본값이 틀린 경우) | 방식 바꾼 뒤 3번 | 50% 넘기까지 | 총 쏘는 팀 |");
            md.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var t in Candidates)
            {
                var s = Evaluate(t);
                md.AppendLine($"| {t.name} | {Pct(s.repeatLast)} | {(s.LearningGain >= 0 ? "+" : "")}{(s.LearningGain * 100).ToString("0", Inv)}%p | {Pct(s.counterLast)} | {Pct(s.switchAfter3)} | {(s.switchTo50 < 0 ? "못 넘김" : s.switchTo50 + "번째")} | {Pct(s.armedLast)} |");
            }
            md.AppendLine();
            md.AppendLine("- 반복 행동 = 계속 숨기·말하기·뭉치기 세 경우 평균. 학습이 더한 몫 = 같은 조합에서 학습을 끄고 기본값만 쓸 때와의 차이.");
            md.AppendLine("- 대조 = 숨지만 캐비닛을 열면 스턴을 거는 팀. 맞는 전술은 길목 매복인데 기본값은 숨은 곳 수색을 밀어 준다.");
            md.AppendLine("- 방식 바꾸기 = 3층 중간에 숨기 → 말하기. 총 쏘는 팀 = 말하면서 추격 두 번에 한 발꼴로 쏘는 팀의 귀 기울이기 확률.");
            md.AppendLine();

            var now = Tuning.FromBalance("지금 GameBalance");
            md.AppendLine("## 2부. 지금 GameBalance 값으로 자세히");
            md.AppendLine();
            md.AppendLine("- " + now.Describe());
            md.AppendLine();
            md.AppendLine("| 행동 | 맞는 전술 | 강도 | 고정 AI | 학습 없이 기본값만 | 학습: 첫 3번 | 학습: 마지막 3번 | 학습: 마지막 top |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var style in new[] { Style.Hide, Style.Talk, Style.Group, Style.HideAndStun })
                foreach (float strength in new[] { 0.45f, 0.6f, 0.75f })
                {
                    var learn = Run(now, Mode.Learning, style, style, -1, strength, false, Seed);
                    var prior = Run(now, Mode.PriorOnly, style, style, -1, strength, false, Seed);
                    var fixd = Run(now, Mode.Fixed, style, style, -1, strength, false, Seed);
                    Emit(csv, style.ToString(), "learning", strength, learn); Emit(csv, style.ToString(), "prior_only", strength, prior); Emit(csv, style.ToString(), "fixed", strength, fixd);
                    md.AppendLine($"| {Name(style)} | {LearningPolicy.Label(Effective(style))} | {strength:0.00} | {Pct(Avg(fixd.p, 0, n))} | {Pct(Avg(prior.p, n - 3, n))} | {Pct(Avg(learn.p, 0, 3))} | {Pct(Avg(learn.p, n - 3, n))} | {Pct(Avg(learn.top, n - 3, n))} |");
                }
            md.AppendLine();
            md.AppendLine("| 방식 바꾸기 (숨기 → 말하기) | 상황 판단이 '말소리'로 바뀌기까지 | 귀 기울이기 확률 50% 넘기까지 | 바꾼 뒤 3번 평균 | 마지막 3번 |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (var at in new[] { (12, "3층 중간 (같은 층 안)"), (8, "4층 → 3층 넘어갈 때") })
            {
                var c = Run(now, Mode.Learning, Style.Hide, Style.Talk, at.Item1, 0.6f, false, Seed + at.Item1);
                Emit(csv, "Switch@" + at.Item1, "learning", 0.6f, c);
                int ctx = FirstAtLeast(c.ctx, at.Item1, 0.5), p50 = FirstAtLeast(c.p, at.Item1, 0.5);
                md.AppendLine($"| {at.Item2} | {(ctx < 0 ? "끝까지 안 바뀜" : ctx + "번째 추격")} | {(p50 < 0 ? "넘지 못함" : p50 + "번째 추격")} | {Pct(Avg(c.p, at.Item1, Math.Min(n, at.Item1 + 3)))} | {Pct(Avg(c.p, n - 3, n))} |");
            }
            var armed = Run(now, Mode.Learning, Style.Talk, Style.Talk, -1, 0.6f, true, Seed + 99);
            Emit(csv, "TalkWithShots", "learning", 0.6f, armed);
            md.AppendLine();
            md.AppendLine($"- 말하면서 가끔 쏘는 팀: 상황이 '말소리'로 판단된 비율 4층 {Pct(Avg(armed.ctx, 0, 8))} · 3층 {Pct(Avg(armed.ctx, 8, 16))} · 2층 {Pct(Avg(armed.ctx, 16, 24))}, 귀 기울이기 확률 처음 3번 {Pct(Avg(armed.p, 0, 3))} → 마지막 3번 {Pct(Avg(armed.p, n - 3, n))}");

            File.WriteAllText("Docs/Step8/simulation_curves.csv", csv.ToString(), new UTF8Encoding(true));
            File.WriteAllText("Docs/Step8/simulation_summary.md", md.ToString(), new UTF8Encoding(false));
            Debug.Log("[LearningSimulation] Docs/Step8/simulation_summary.md\n" + md);
            return md.ToString();
        }

        static string Name(Style s)
        {
            switch (s) { case Style.Hide: return "계속 숨기"; case Style.Talk: return "계속 말하기"; case Style.Group: return "뭉쳐 다니기"; case Style.HideAndStun: return "숨고 스턴하기 (대조)"; default: return "보통"; }
        }

        static void Emit(StringBuilder csv, string scenario, string mode, float strength, Curve c)
        {
            for (int i = 0; i < c.p.Length; i++)
                csv.Append(scenario).Append(',').Append(mode).Append(',').Append(strength.ToString("0.00", Inv)).Append(',').Append(i + 1).Append(',')
                   .Append(FloorOrder[i / ChasesPerFloor]).Append(',').Append(c.p[i].ToString("0.0000", Inv)).Append(',')
                   .Append(c.top[i].ToString("0.0000", Inv)).Append(',').Append(c.ctx[i].ToString("0.0000", Inv)).Append('\n');
        }
    }
}
#endif
