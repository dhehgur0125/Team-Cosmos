/* [ 코드 설명 ] 게임 화면(HUD) 공통 재료. Resources/Hud/HudTheme 에 하나 있고, HudStyle이 불러 씁니다.
   글꼴(한글 TMP)과 아이콘 테두리 재질을 여기서 가리켜 두면 빌드에도 함께 들어갑니다. */
using TMPro;
using UnityEngine;

namespace VoidLast.Player
{
    [CreateAssetMenu(menuName = "VOID LAST/HUD Theme", fileName = "HudTheme")]
    public sealed class HudTheme : ScriptableObject
    {
        [Tooltip("HUD 글자에 쓰는 한글 TMP 글꼴 (NotoSansKR SDF)")]
        public TMP_FontAsset font;
        [Tooltip("파밍 아이템 그림을 흰 테두리 선으로 그리는 재질 (VoidLast/UI/IconOutline)")]
        public Material iconOutline;
    }
}
