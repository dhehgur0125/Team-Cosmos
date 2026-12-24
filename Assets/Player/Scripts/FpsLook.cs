/* [ 코드 설명 ] 독립된 FPS 카메라의 마우스 회전, 상하 제한, 웅크린 눈높이와 커서 잠금을 관리합니다. 뼈 애니메이션은 시점에 전달하지 않습니다. */
using UnityEngine;

namespace VoidLast.Player
{
    [DefaultExecutionOrder(-200)]
    public sealed class FpsLook : MonoBehaviour
    {
        [SerializeField] Transform cameraPivot;
        [SerializeField, Min(0)] float mouseSensitivity = 0.08f;
        [SerializeField] float minimumPitch = -80;
        [SerializeField] float maximumPitch = 80;
        [SerializeField] float standingEyeHeight = 1.67f;
        [SerializeField] float crouchingEyeHeight = 1.02f;
        [SerializeField, Min(0.01f)] float heightSmoothTime = 0.06f;
        [Tooltip("총을 쏠 때 화면이 들리는 세기(도). 부드럽게 올라가서 실제로는 이 값의 65% 정도 들렸다가 제자리로 돌아온다")]
        [SerializeField, Min(0)] float recoilAngle = 4.2f;
        FpsWeaponView view;
        float recoil;
        FpsInput input;
        FpsMotor motor;
        float pitch, heightVelocity;
        // 캐비닛 안: 문틈 쪽으로만 조금 둘러볼 수 있게 좌우·위아래를 묶는다
        bool limited;
        float limitYaw, limitYawRange, limitPitchMin, limitPitchMax;
        public float Pitch => pitch;

        void Awake() { input = GetComponent<FpsInput>(); motor = GetComponent<FpsMotor>(); view = GetComponent<FpsWeaponView>(); }
        void OnEnable() => SetCursor(true);
        void OnDisable() => SetCursor(false);
        void OnApplicationFocus(bool focused) { if (!focused) SetCursor(false); }
        void Update()
        {
            if (input == null || cameraPivot == null) return;
            if (input.ReleaseCursor) SetCursor(false);
            else if (input.CaptureCursor && Cursor.lockState != CursorLockMode.Locked) SetCursor(true);
            if (Cursor.lockState == CursorLockMode.Locked && !motor.IsDead) Rotate(input.Look);
        }

        public void Rotate(Vector2 delta)
        {
            if (cameraPivot == null) return;
            transform.Rotate(0, delta.x * mouseSensitivity, 0, Space.Self);
            pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, minimumPitch, maximumPitch);
            if (limited)
            {
                float offset = Mathf.Clamp(Mathf.DeltaAngle(limitYaw, transform.eulerAngles.y), -limitYawRange, limitYawRange);
                transform.rotation = Quaternion.Euler(0, limitYaw + offset, 0);
                pitch = Mathf.Clamp(pitch, limitPitchMin, limitPitchMax);
            }
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        /// <summary>둘러보는 범위를 묶는다 (가운데 방향 yaw에서 좌우 ±yawRange도, 위아래 pitchMin~pitchMax)</summary>
        public void SetLimit(float yaw, float yawRange, float pitchMin, float pitchMax)
        {
            limited = true; limitYaw = yaw; limitYawRange = yawRange; limitPitchMin = pitchMin; limitPitchMax = pitchMax;
        }

        public void ClearLimit() => limited = false;

        /// <summary>보는 방향을 바로 정한다 (좌우 yaw, 위아래 pitch)</summary>
        public void SetView(float yaw, float newPitch)
        {
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            pitch = Mathf.Clamp(newPitch, minimumPitch, maximumPitch);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        void LateUpdate()
        {
            if (cameraPivot == null || motor == null) return;
            var position = cameraPivot.localPosition;
            float target = Mathf.Lerp(standingEyeHeight, crouchingEyeHeight, motor.CrouchFraction);
            position.y = Mathf.SmoothDamp(position.y, target, ref heightVelocity, heightSmoothTime);
            cameraPivot.localPosition = position;
            // 쏜 반동으로 화면이 잠깐 들린다. 보는 방향(pitch)은 바꾸지 않아 저절로 제자리로 돌아온다
            float kick = view != null ? recoilAngle * view.RecoilKick : 0;
            if (recoil == 0 && kick == 0) return;
            recoil = Mathf.Lerp(recoil, kick, 1 - Mathf.Exp(-30 * Time.deltaTime));
            if (kick == 0 && recoil < 0.01f) recoil = 0;
            cameraPivot.localRotation = Quaternion.Euler(pitch - recoil, 0, 0);
        }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
