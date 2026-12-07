/* [ 코드 설명 ] 기존 Input System에서 FPS 조작을 읽습니다. 입력은 다른 역할과 분리하며 커서 해제 시 게임 입력을 차단합니다. */
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VoidLast.Player
{
    [DefaultExecutionOrder(-300)]
    public sealed class FpsInput : MonoBehaviour
    {
        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        public bool Sprint { get; private set; }
        public bool Crouch { get; private set; }
        public bool Aim { get; private set; }
        public bool Attack { get; private set; }
        public bool AttackHeld { get; private set; }
        public bool AimPressed { get; private set; }
        public bool Jump { get; private set; }
        public bool Interact { get; private set; }
        public bool InteractHeld { get; private set; }
        public bool Drop { get; private set; }
        public bool Reload { get; private set; }
        /// <summary>장전 키(R)를 누르고 있음 — 개편: 직업 장비를 든 채 길게 눌러 배터리로 충전</summary>
        public bool ReloadHeld { get; private set; }
        public bool HalveHealth { get; private set; }
        /// <summary>E: 권총 손전등 켜기/끄기</summary>
        public bool Flashlight { get; private set; }
        public int Slot { get; private set; }
        public bool ReleaseCursor { get; private set; }
        public bool CaptureCursor { get; private set; }

        /// <summary>연출(층 이동 등) 중에는 모든 조작 입력을 막는다</summary>
        public static bool Blocked;
        /// <summary>캐비닛에 숨어 있는 동안: 둘러보기(마우스)와 상호작용(F)만 남기고 나머지 조작을 지운다</summary>
        public static bool HideLock;
        /// <summary>TAB 층 지도를 보는 중(FloorMapView): 걷기·둘러보기·달리기·앉기·점프·손전등만 남긴다. 스캐너 직업이 스캐너를 들고 있으면 왼쪽 클릭(스캔)도 남긴다.</summary>
        public static bool MapOpen;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Blocked = false; HideLock = false; MapOpen = false; }

        FpsInventory _inventory;

        /// <summary>무거운 물건(전력 셀)을 들고 있으면 달리기·사격 입력을 지운다</summary>
        void ApplyHeavyLoad()
        {
            if (_inventory == null) _inventory = GetComponent<FpsInventory>();
            if (_inventory == null || !_inventory.HasHeavyItem) return;
            Sprint = false; Attack = false; AttackHeld = false;
        }

        void Update()
        {
            Clear();
            ReadInput();
            ApplyHeavyLoad();
            if (HideLock) KeepOnlyLookAndInteract();
            else if (MapOpen) ApplyMapLimits();
        }

        FpsEquipment _equipment;

        void ApplyMapLimits()
        {
            Interact = false; InteractHeld = false; Drop = false; Reload = false; ReloadHeld = false;
            Slot = 0; Aim = false; AimPressed = false;
            if (_equipment == null) _equipment = GetComponent<FpsEquipment>();
            bool scanner = FpsUniqueItem.For(gameObject).Kind == UniqueItemKind.Scanner
                           && _equipment != null && _equipment.SelectedSlot == _equipment.JobSlot;
            if (!scanner) { Attack = false; AttackHeld = false; }
        }

        void KeepOnlyLookAndInteract()
        {
            Vector2 look = Look;
            bool interact = Interact, interactHeld = InteractHeld, release = ReleaseCursor, capture = CaptureCursor;
            Clear();
            Look = look; Interact = interact; InteractHeld = interactHeld; ReleaseCursor = release; CaptureCursor = capture;
        }

        void ReadInput()
        {
            if (Blocked || PauseMenu.IsOpen || MonsterNoteView.IsOpen) return;   // 연출 중, ESC 메뉴나 정보 종이가 열려 있으면 조작 없음
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            ReleaseCursor = keyboard != null && keyboard.escapeKey.wasPressedThisFrame && PauseMenu.EscUsedFrame != Time.frameCount;
            CaptureCursor = mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (Cursor.lockState != CursorLockMode.Locked || !Application.isFocused) return;
            if (keyboard != null)
            {
                // 키는 설정 창(Key 탭)에서 바꿀 수 있다 (GameKeys)
                Move = Vector2.ClampMagnitude(new Vector2(
                    (GameKeys.Held(GameAction.MoveRight) ? 1 : 0) - (GameKeys.Held(GameAction.MoveLeft) ? 1 : 0),
                    (GameKeys.Held(GameAction.MoveForward) ? 1 : 0) - (GameKeys.Held(GameAction.MoveBack) ? 1 : 0)), 1);
                Sprint = GameKeys.Held(GameAction.Sprint);
                Crouch = GameKeys.Held(GameAction.Crouch);
                Jump = GameKeys.Down(GameAction.Jump);
                Interact = GameKeys.Down(GameAction.Interact);
                InteractHeld = GameKeys.Held(GameAction.Interact);
                Drop = GameKeys.Down(GameAction.Drop);
                Reload = GameKeys.Down(GameAction.Reload);
                ReloadHeld = GameKeys.Held(GameAction.Reload);
                HalveHealth = keyboard.hKey.wasPressedThisFrame;
                Flashlight = GameKeys.Down(GameAction.Flashlight);
                Slot = (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) ? 1 : (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) ? 2 : (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) ? 3 : (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame) ? 4 : 0;   // 5번 이후 키는 쓰지 않음
            }
            if (mouse != null)
            {
                Look = mouse.delta.ReadValue() * GameSettings.MouseSensitivity;   // 설정의 마우스 감도
                Aim = mouse.rightButton.isPressed;
                Attack = mouse.leftButton.wasPressedThisFrame;
                AttackHeld = mouse.leftButton.isPressed;
                AimPressed = mouse.rightButton.wasPressedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            ReleaseCursor = Input.GetKeyDown(KeyCode.Escape);
            CaptureCursor = Input.GetMouseButtonDown(0);
            if (Cursor.lockState != CursorLockMode.Locked || !Application.isFocused) return;
            Move = Vector2.ClampMagnitude(new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)), 1);
            Look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f * GameSettings.MouseSensitivity;
            Sprint = Input.GetKey(KeyCode.LeftShift);
            Crouch = Input.GetKey(KeyCode.LeftControl);
            Aim = Input.GetMouseButton(1);
            Attack = Input.GetMouseButtonDown(0);
            AttackHeld = Input.GetMouseButton(0);
            AimPressed = Input.GetMouseButtonDown(1);
            Jump = Input.GetKeyDown(KeyCode.Space);
            Interact = Input.GetKeyDown(KeyCode.F);
            InteractHeld = Input.GetKey(KeyCode.F);
            Drop = Input.GetKeyDown(KeyCode.Q);
            Reload = Input.GetKeyDown(KeyCode.R);
            ReloadHeld = Input.GetKey(KeyCode.R);
            HalveHealth = Input.GetKeyDown(KeyCode.H);
            Flashlight = Input.GetKeyDown(KeyCode.E);
            Slot = (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) ? 1 : (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) ? 2 : (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) ? 3 : (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) ? 4 : 0;
#endif
        }

        void OnDisable() => Clear();
        void Clear()
        {
            Move = Look = Vector2.zero;
            Sprint = Crouch = Aim = Attack = Jump = ReleaseCursor = CaptureCursor = false;
            InteractHeld = Interact = Drop = Reload = ReloadHeld = HalveHealth = Flashlight = false;
            AttackHeld = AimPressed = false;
            Slot = 0;
        }
    }
}
