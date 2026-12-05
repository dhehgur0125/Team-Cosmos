/* [ 코드 설명 ] 상자 수색 안내 — 최소 표시 스타일(HudStyle): 가운데 아래 키 동그라미가 수색 진행만큼 차오른다. */
using UnityEngine;
namespace VoidLast.Player
{
    public sealed class ContainerSearchHud : MonoBehaviour
    {
        FpsItemInteractor interactor;
        FpsInventory inventory;
        GameObject root;
        HudPrompt prompt;
        void Start()
        {
            interactor=GetComponent<FpsItemInteractor>();inventory=GetComponent<FpsInventory>();
            var canvas=HudStyle.Canvas(transform,"Container Search HUD",45);
            root=canvas.gameObject;
            prompt=new HudPrompt(canvas.transform,-100f);
            root.SetActive(false);
        }
        void Update()
        {
            if(root==null)return;
            bool visible=interactor!=null&&interactor.isActiveAndEnabled&&inventory!=null&&!inventory.IsNetworkProxy&&inventory.IsAlive&&interactor.ContainerTarget!=null&&!FpsInput.Blocked&&!PauseMenu.IsOpen&&!LoadingScreen.IsShowing;
            root.SetActive(visible);if(!visible)return;
            string key="["+GameKeys.Label(GameAction.Interact)+"] ";
            string text=inventory.IsFull?"인벤토리가 가득 찼습니다   칸을 비우고 다시 시도해 주십시오":!interactor.ContainerTarget.seedReady?"상자 정보 맞추는 중…":interactor.ContainerHoldCompleted?"수색 완료   "+key.Trim()+" 키를 놓아 주십시오":key+"길게 눌러 상자 수색   "+interactor.ContainerSearchSeconds.ToString("0.0")+"초";
            prompt.Set(text,interactor.ContainerSearchProgress);
        }
        void OnDisable() { if(root!=null)root.SetActive(false); }
    }
}
