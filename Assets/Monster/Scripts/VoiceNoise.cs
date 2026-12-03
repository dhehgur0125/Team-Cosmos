/* [ 코드 설명 ] 대원의 말소리를 몬스터에게 알리는 통로입니다 (개편 4단계 · 음성 어그로).
   각 대원 PC가 자기 마이크 크기(Vivox 음성 크기)를 GameBalance.voiceReportInterval(0.5초)마다 재서 단계(작게·보통·크게)로 바꿔 방장에게 보내고,
   방장이 그 대원 자리에서 소리를 만듭니다. Vivox가 "말하는 중"으로 볼 때만 보내므로 키보드·숨소리는 무시됩니다.
   근거리 대화와 무전(V) 모두 말하는 대원 자리에서 소리가 나고, 무전을 받는 쪽에서는 소리가 나지 않습니다.
   마이크를 끄면(M) 보내지 않고, 죽은 대원 말소리는 방장이 무시합니다. 캐비닛 안이면 들리는 거리가 voiceHiddenScale(절반)이 됩니다.
   말소리는 발소리(MoveNoise)와 같은 귀로 듣게 해서, 발소리를 듣는 몬스터(촉수형·눈 없는 대형)가 그대로 반응합니다.
   학습형 추격 AI(5단계)가 "말한 시간·크기"를 기록할 수 있도록 Emitted 이벤트도 따로 냅니다. */
using System;
using UnityEngine;

namespace VoidLast.Monster
{
    public static class VoiceNoise
    {
        /// <summary>말소리 크기 단계. None = 말하지 않음</summary>
        public enum Level : byte { None = 0, Quiet = 1, Normal = 2, Loud = 3 }

        /// <summary>방장 전용: 말소리가 난 위치, 들리는 반경, 크기 단계</summary>
        public static event Action<Vector3, float, Level> Emitted;

        /// <summary>방장 전용: 말소리를 낸다 (발소리를 듣는 몬스터도 함께 듣는다)</summary>
        public static void Emit(Vector3 origin, float radius, Level level)
        {
            if (level == Level.None || radius <= 0f) return;
            Emitted?.Invoke(origin, radius, level);
            MoveNoise.Emit(origin, radius);
        }

        /// <summary>마이크 크기(0~1, 감도 곱한 뒤) → 단계</summary>
        public static Level Classify(float energy)
        {
            var b = GameBalance.Current;
            if (energy <= 0.01f) return Level.None;
            if (energy >= b.voiceLoudLevel) return Level.Loud;
            if (energy >= b.voiceNormalLevel) return Level.Normal;
            return Level.Quiet;
        }

        /// <summary>단계 → 들리는 거리 (m). 캐비닛 안이면 줄어든다</summary>
        public static float RadiusOf(Level level, bool hidden)
        {
            var b = GameBalance.Current;
            float r = level == Level.Loud ? b.voiceLoudRadius : level == Level.Normal ? b.voiceNormalRadius : level == Level.Quiet ? b.voiceQuietRadius : 0f;
            return hidden ? r * b.voiceHiddenScale : r;
        }

        public static string NameOf(Level level) =>
            level == Level.Loud ? "크게" : level == Level.Normal ? "보통" : level == Level.Quiet ? "작게" : "조용함";
    }
}
