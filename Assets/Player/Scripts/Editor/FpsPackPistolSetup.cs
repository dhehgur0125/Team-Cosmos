/* [ 코드 설명 ] Fps Weapons Pack의 팔·권총 모델과 Hand/Gun Animator로 1인칭 권총 리그 프리팹을 만들고 Player 프리팹에 연결합니다. 원본 팩 에셋은 수정하지 않으며(머티리얼은 URP 복사본 사용), 기존 SciFi 권총과 장갑은 삭제하지 않고 비활성화만 합니다. 여러 번 실행해도 같은 결과가 되도록 만들었습니다. */
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoidLast.Player.Editor
{
    public static class FpsPackPistolSetup
    {
        const string Pack = "Assets/fps weapons pack/";
        const string ArmsFbx = Pack + "GunAndArmMeshes/FirstPersonArms.fbx";
        const string PistolFbx = Pack + "GunAndArmMeshes/Pistol.fbx";
        const string HandController = Pack + "GunAndArmMeshes/HandAnimator.controller";
        const string GunController = Pack + "GunAndArmMeshes/GunAnimator.controller";
        const string MaterialFolder = "Assets/Player/Materials/PackPistol";
        const string RigPrefab = "Assets/Player/Prefabs/Weapons/VOID_LAST_PackPistolRig.prefab";
        const string PlayerPrefab = "Assets/Player/Prefabs/Player/VOID_LAST_FPS.prefab";

        [MenuItem("VOID LAST/Player/Build Pack Pistol Rig (assets only)")]
        public static void BuildAssets()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var arms = UrpCopy("gloved arms mat");
            var pistol = UrpCopy("pistol mat");
            var root = new GameObject("PackPistolRig");
            try
            {
                var hand = Place(ArmsFbx, root.transform, HandController, arms);
                var gun = Place(PistolFbx, root.transform, GunController, pistol);
                hand.name = "FirstPersonArms"; gun.name = "Pistol";
                PrefabUtility.SaveAsPrefabAsset(root, RigPrefab);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("Pack pistol rig prefab: " + RigPrefab);
        }

        [MenuItem("VOID LAST/Player/Apply Pack Pistol Rig To Player Prefab")]
        public static void ApplyToPlayer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var rigAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefab);
            if (rigAsset == null) throw new InvalidOperationException("Run 'Build Pack Pistol Rig' first.");
            AssetDatabase.ImportAsset(PlayerPrefab, ImportAssetOptions.ForceUpdate); // Make sure no stale cached copy is saved back.
            var player = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                var camera = player.GetComponentInChildren<Camera>(true).transform;
                var weaponRoot = camera.Find("WeaponRoot");
                var rig = camera.Find("PackPistolRig");
                if (rig == null)
                {
                    rig = ((GameObject)PrefabUtility.InstantiatePrefab(rigAsset, camera)).transform;
                    rig.name = "PackPistolRig"; rig.localPosition = Vector3.zero; rig.localRotation = Quaternion.identity; rig.localScale = Vector3.one;
                }
                var hand = rig.Find("FirstPersonArms").GetComponent<Animator>();
                var gun = rig.Find("Pistol").GetComponent<Animator>();

                // Old first-person pistol model and glove stay in the prefab but no longer render.
                foreach (string name in new[] { "SciFiPistol02_2", "FPS Right Glove" })
                { var old = weaponRoot.Find(name); if (old != null) old.gameObject.SetActive(false); }

                if (!player.TryGetComponent<FpsPackPistolRig>(out var driver)) driver = player.AddComponent<FpsPackPistolRig>();
                var so = new SerializedObject(driver);
                so.FindProperty("rigRoot").objectReferenceValue = rig.gameObject;
                so.FindProperty("handAnimator").objectReferenceValue = hand;
                so.FindProperty("gunAnimator").objectReferenceValue = gun;
                // Muzzle flash and flashlight ride the animated gun body (offsets measured from the idle pose, master-bone local units).
                var master = rig.Find("Pistol/PistolRig/master");
                var followers = so.FindProperty("followers");
                followers.arraySize = 2;
                SetFollower(followers.GetArrayElementAtIndex(0), weaponRoot.Find("MuzzleFlash"), master, new Vector3(0.000048f, 0.001574f, 0.000082f));
                SetFollower(followers.GetArrayElementAtIndex(1), weaponRoot.Find("Flashlight (1P)"), master, new Vector3(0.000048f, 0.00078f, -0.000248f));
                so.ApplyModifiedPropertiesWithoutUndo();

                // Rig renderers follow the existing "first-person camera only" rule.
                var visibility = new SerializedObject(player.GetComponent<FpsLocalVisibility>());
                var list = visibility.FindProperty("firstPersonRenderers");
                var existing = new HashSet<UnityEngine.Object>();
                for (int i = 0; i < list.arraySize; i++) existing.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
                foreach (var skin in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (existing.Add(skin)) { list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = skin; }
                visibility.ApplyModifiedPropertiesWithoutUndo();

                // The pack reload animates its own magazine, so the old SciFi clip drop is disconnected.
                var drop = player.GetComponent<FpsMagazineDrop>();
                if (drop != null) { var d = new SerializedObject(drop); d.FindProperty("localClip").objectReferenceValue = null; d.ApplyModifiedPropertiesWithoutUndo(); }

                // The pack animation owns the 1P pose, so the earlier rotation layer is off; draw (0.667s) needs the longest allowed equip time.
                var weapon = new SerializedObject(player.GetComponent<FpsWeaponView>());
                weapon.FindProperty("motions").objectReferenceValue = null;
                weapon.FindProperty("equipDuration").floatValue = 0.4f;
                weapon.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            Debug.Log("Pack pistol rig applied to " + PlayerPrefab);
        }

        const string ArmsFbx2 = ArmsFbx;
        // Pistol grip in the pack's hip idle, measured in FPS-camera space: centroid and the grip's downward axis.
        static readonly Vector3 GripCentre = new Vector3(0.154f, -0.186f, 0.314f);
        static readonly Vector3 GripDown = new Vector3(0, -0.891f, -0.454f);
        static readonly Vector3 ArmsPlacement = new Vector3(0, -1.761f, 0.188f);

        /// <summary>4~6번 파밍 아이템(주사기)을 권총과 같은 팩 장갑으로 잡게 한다. 팩 권총 대기 자세의 오른손 그립에 주사기를 끼운다.</summary>
        [MenuItem("VOID LAST/Player/Apply Pack Hands To Syringe")]
        public static void ApplySyringeHands()
        {
            EditPlayer(player =>
            {
                var camera = player.GetComponentInChildren<Camera>(true).transform;
                var view = player.GetComponent<FpsItemView>();
                var itemRoot = camera.Find("ItemRoot");
                var arms = BuildArms(player, camera, "ItemArms (Syringe)");
                HideOldGlove(itemRoot.Find("FPS Right Glove"));

                // Syringe held in the grip: needle down through the fist, pump cap just above the thumb.
                const float scale = 0.9f;
                Quaternion held = Quaternion.LookRotation(GripDown.normalized, Vector3.ProjectOnPlane(Vector3.forward, GripDown).normalized);
                Vector3 heldPosition = GripCentre - held * (new Vector3(0, 0, -0.035f) * scale);
                var itemFields = new SerializedObject(view);
                itemFields.FindProperty("modelScale").floatValue = scale;
                itemFields.FindProperty("heldPosition").vector3Value = heldPosition;
                itemFields.FindProperty("heldEuler").vector3Value = held.eulerAngles;
                // Self: wrist turns the needle back toward the body. Other: needle forward, arm reaching out.
                itemFields.FindProperty("usePosition").vector3Value = heldPosition + SelfUseOffset;
                itemFields.FindProperty("useEuler").vector3Value = (Quaternion.Euler(SelfUseTilt) * held).eulerAngles;
                itemFields.FindProperty("otherUsePosition").vector3Value = heldPosition + OtherUseOffset;
                itemFields.FindProperty("otherUseEuler").vector3Value = (Quaternion.Euler(OtherUseTilt) * held).eulerAngles;
                itemFields.ApplyModifiedPropertiesWithoutUndo();

                var handFields = HandsFor(player, itemRoot, arms, held, heldPosition);
                var bones = handFields.FindProperty("thumbBones"); var press = handFields.FindProperty("thumbPressEuler");
                string[] thumb = { "Thumb1.R", "Thumb2.R", "Thumb3.R" }; Vector3[] bend = { new Vector3(0, 35, 0), new Vector3(0, 30, 0), new Vector3(0, 30, 0) };
                bones.arraySize = press.arraySize = thumb.Length;
                for (int i = 0; i < thumb.Length; i++) { bones.GetArrayElementAtIndex(i).objectReferenceValue = FindChild(arms, thumb[i]); press.GetArrayElementAtIndex(i).vector3Value = bend[i]; }
                handFields.ApplyModifiedPropertiesWithoutUndo();
            });
            Debug.Log("Syringe now held by the pack gloves");
        }

        /// <summary>3번 고유 아이템(구급상자·빛 방출기)도 팩 장갑으로 잡게 한다. 아이템의 화면 위치는 그대로 두고, 손잡이가 권총 그립 자리에 오도록 팔을 맞춘다.</summary>
        [MenuItem("VOID LAST/Player/Apply Pack Hands To Slot 3 Items")]
        public static void ApplySlot3Hands()
        {
            EditPlayer(player =>
            {
                var camera = player.GetComponentInChildren<Camera>(true).transform;
                Vector3 down = GripDown.normalized;

                // Medical kit: held with both hands on its sides (12-08, no carry handle any more).
                var kitRoot = camera.Find("MedicalKitRoot");
                HideOldGlove(kitRoot.Find("FPS Right Glove"));
                ApplyMedkitHands(player, camera);

                // Flash emitter: held like a torch, the lower body in the fist and the lit head standing above it.
                var emitterRoot = camera.Find("FlashEmitterRoot");
                Vector3 up = -down;
                Quaternion emitterGrip = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward, up).normalized, up);
                var emitterArms = BuildArms(player, camera, "ItemArms (FlashEmitter)");
                HideOldGlove(emitterRoot.Find("FPS Right Glove"));
                HandsFor(player, emitterRoot, emitterArms, emitterGrip, GripCentre - emitterGrip * new Vector3(0, -0.035f, 0)).ApplyModifiedPropertiesWithoutUndo();
            });
            Debug.Log("Slot 3 items now held by the pack gloves");
        }
        /// <summary>탄약 팩(4~6번)도 구급상자처럼 팩 장갑이 윗 손잡이를 쥐게 한다. 들고 있는 모델은 실행 중에 만들어지므로 아이템 종류로 찾아 따라간다.</summary>
        [MenuItem("VOID LAST/Player/Apply Pack Hands To Ammo Pack")]
        public static void ApplyAmmoPackHands()
        {
            var pickup = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/FarmingItems/AmmoPack.prefab");
            if (pickup == null) throw new InvalidOperationException("Run 'Build Ammo Pack Item' first.");
            float handleTop = float.MinValue;
            foreach (var r in pickup.transform.Find("Model").GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = r.GetComponent<MeshFilter>(); var b = filter.sharedMesh.bounds;
                handleTop = Mathf.Max(handleTop, r.transform.localPosition.y + b.max.y * r.transform.localScale.y);
            }
            EditPlayer(player =>
            {
                var camera = player.GetComponentInChildren<Camera>(true).transform;
                var arms = BuildArms(player, camera, "ItemArms (AmmoPack)");
                // Same grip as the medical kit: the handle bar (pack +X) runs through the fist, the hand comes in from the right.
                Vector3 down = GripDown.normalized;
                Vector3 forward = Vector3.ProjectOnPlane(Vector3.forward, down).normalized;
                Quaternion grip = Quaternion.LookRotation(forward, Vector3.Cross(forward, down));
                Vector3 gripPosition = GripCentre - grip * new Vector3(0, handleTop - 0.015f, 0);

                FpsItemHands hands = null;
                foreach (var existing in player.GetComponents<FpsItemHands>())
                    if (new SerializedObject(existing).FindProperty("carriedItem").intValue == (int)FarmingItemKind.AmmoPack) hands = existing;
                if (hands == null) hands = player.AddComponent<FpsItemHands>();
                var fields = new SerializedObject(hands);
                fields.FindProperty("anchor").objectReferenceValue = null;
                fields.FindProperty("carriedItem").intValue = (int)FarmingItemKind.AmmoPack;
                fields.FindProperty("arms").objectReferenceValue = arms;
                Quaternion inverse = Quaternion.Inverse(grip);
                fields.FindProperty("offsetPosition").vector3Value = inverse * (ArmsPlacement - gripPosition);
                fields.FindProperty("offsetEuler").vector3Value = inverse.eulerAngles;
                fields.ApplyModifiedPropertiesWithoutUndo();
            });
            Debug.Log("Ammo pack now held by the pack gloves (handle top " + handleTop.ToString("F3") + ")");
        }

        /// <summary>손에 드는 고유 아이템 손 모양 (12-07).
        /// 1인칭: 스캐너도 팩 장갑으로 쥐고(뼈 없는 옛 장갑 대신), 구급상자는 손잡이 위로 손을 옮겨 손가락을 감싼다.
        /// 3인칭: 스턴 총 손잡이를 주먹 안으로, 구급상자는 손잡이를 쥐고 아래로 늘어뜨린다.</summary>
        [MenuItem("VOID LAST/Player/Apply Item Hand Grips (Scanner, Medkit, 3P)")]
        public static void ApplyScannerHands()
        {
            EditPlayer(player =>
            {
                var camera = player.GetComponentInChildren<Camera>(true).transform;
                var arms = BuildArms(player, camera, "ItemArms (Scanner)");
                FpsItemHands hands = null;
                foreach (var existing in player.GetComponents<FpsItemHands>())
                    if (new SerializedObject(existing).FindProperty("followScanner").boolValue) hands = existing;
                if (hands == null) hands = player.AddComponent<FpsItemHands>();
                var fields = new SerializedObject(hands);
                fields.FindProperty("anchor").objectReferenceValue = null;
                fields.FindProperty("carriedItem").intValue = (int)FarmingItemKind.None;
                fields.FindProperty("followScanner").boolValue = true;
                fields.FindProperty("arms").objectReferenceValue = arms;
                fields.FindProperty("offsetPosition").vector3Value = ScannerArmsOffset;
                fields.FindProperty("offsetEuler").vector3Value = ScannerArmsEuler;
                var bones = fields.FindProperty("gripBones"); var euler = fields.FindProperty("gripEuler");
                bones.arraySize = euler.arraySize = ScannerBones.Length;
                for (int i = 0; i < ScannerBones.Length; i++)
                {
                    bones.GetArrayElementAtIndex(i).objectReferenceValue = FindChild(arms, ScannerBones[i]);
                    euler.GetArrayElementAtIndex(i).vector3Value = ScannerBoneEuler[i];
                }
                fields.ApplyModifiedPropertiesWithoutUndo();

                ApplyMedkitHands(player, camera);

                // 3인칭 소켓 (오른손 뼈 기준)
                var hand = player.GetComponentInChildren<Animator>(true).GetBoneTransform(HumanBodyBones.RightHand);
                // 팩 권총은 옛 SciFi 총보다 짧아 총구 자리에 맞추면 손잡이가 주먹 앞에 떠 있었다 → 총신 방향으로 5cm 뒤로
                hand.Find("WorldWeaponSocket").localPosition = WeaponSocketPosition;
                var kit = hand.Find("WorldMedicalKitSocket");
                kit.localPosition = MedkitSocketPosition; kit.localRotation = MedkitSocketRotation;
                var pose = new SerializedObject(player.GetComponentInChildren<FpsHeldItemPose>(true));
                pose.FindProperty("medkitHandPosition").vector3Value = MedkitHandPosition3P;
                pose.FindProperty("medkitRightRotation").quaternionValue = MedkitRightRotation3P;
                pose.FindProperty("medkitLeftRotation").quaternionValue = MedkitLeftRotation3P;
                pose.FindProperty("medkitGrip").floatValue = 0.6f;   // 손잡이 없는 상자 옆면: 손가락만 살짝 (옛 손잡이 주먹 1.7이 남아 있었다)
                // 스캐너: 오른손바닥을 위로 펴 원반을 얹는다 (FpsScannerItem.worldPosition/worldEuler와 짝)
                pose.FindProperty("scannerHandPosition").vector3Value = ScannerHandPosition3P;
                pose.FindProperty("scannerRightRotation").quaternionValue = ScannerRightRotation3P;
                pose.FindProperty("scannerGrip").floatValue = ScannerGrip3P;
                pose.ApplyModifiedPropertiesWithoutUndo();

                // 위 손잡이를 뗀 구급상자 (1·3인칭 모두, 12-08)
                var handleless = HandlelessKit();
                kit.GetComponentInChildren<MeshFilter>(true).sharedMesh = handleless;
                var kitRoot = camera.Find("MedicalKitRoot");
                if (kitRoot != null) kitRoot.GetComponentInChildren<MeshFilter>(true).sharedMesh = handleless;
            });
            Debug.Log("Item hand grips applied (scanner pack gloves, medkit two hands, 3P sockets)");
        }

        // 1인칭 구급상자: 화면 가운데 아래에 H 면을 앞으로 들고, 두 팩 장갑 손바닥이 상자 양옆을 잡는다 (12-08).
        // 오른팔은 권총 대기 자세에서 팔꿈치(Forearm.R)·손목(Hand.R)을 다시 굽혀 어깨가 화면 오른쪽 아래 밖에 오게 맞춘 값,
        // 왼팔은 같은 오른팔을 X 스케일 -1로 뒤집어 상자 가운데(상자 X=0)를 기준으로 좌우 대칭으로 둔다.
        static void ApplyMedkitHands(GameObject player, Transform camera)
        {
            var view = new SerializedObject(player.GetComponent<FpsMedicalKitView>());
            view.FindProperty("heldPosition").vector3Value = MedkitHeldPosition;
            view.FindProperty("heldEuler").vector3Value = MedkitHeldEuler;
            view.FindProperty("selfOffset").vector3Value = new Vector3(0f, 0.02f, -0.06f);   // 좌우로 밀지 않는다 (양손 대칭)
            view.FindProperty("otherOffset").vector3Value = new Vector3(0f, 0.02f, 0.07f);
            view.ApplyModifiedPropertiesWithoutUndo();
            var kitRoot = camera.Find("MedicalKitRoot");
            var mirrored = Quaternion.Euler(MedkitArmsEuler); mirrored = new Quaternion(mirrored.x, -mirrored.y, -mirrored.z, mirrored.w);
            for (int side = 0; side < 2; side++)
            {
                var arms = BuildArms(player, camera, side == 0 ? "ItemArms (MedicalKit)" : "ItemArms (MedicalKit L)");
                if (side == 1) arms.localScale = new Vector3(-arms.localScale.x, arms.localScale.y, arms.localScale.z);
                FpsItemHands hands = null;
                foreach (var existing in player.GetComponents<FpsItemHands>())
                    if (new SerializedObject(existing).FindProperty("arms").objectReferenceValue == arms) hands = existing;
                if (hands == null) hands = player.AddComponent<FpsItemHands>();
                var f = new SerializedObject(hands);
                f.FindProperty("anchor").objectReferenceValue = kitRoot;
                f.FindProperty("arms").objectReferenceValue = arms;
                f.FindProperty("offsetPosition").vector3Value = side == 0 ? MedkitArmsOffset : new Vector3(-MedkitArmsOffset.x, MedkitArmsOffset.y, MedkitArmsOffset.z);
                f.FindProperty("offsetEuler").vector3Value = side == 0 ? MedkitArmsEuler : mirrored.eulerAngles;
                var bones = f.FindProperty("gripBones"); var euler = f.FindProperty("gripEuler");
                bones.arraySize = euler.arraySize = MedkitBones.Length;
                for (int i = 0; i < MedkitBones.Length; i++)
                {
                    bones.GetArrayElementAtIndex(i).objectReferenceValue = FindChild(arms, MedkitBones[i]);
                    euler.GetArrayElementAtIndex(i).vector3Value = MedkitBoneEuler[i];
                }
                f.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // 스캐너 1인칭 (12-08, 손바닥 홀로그램 원반): 팔 위치·회전은 스캐너 1인칭 뿌리(FirstPersonRoot = 원반 바닥 가운데) 기준.
        // 손바닥을 위로(카메라 쪽으로 약 25°) 펴 원반을 얹고, 손가락은 왼쪽 앞으로 뻗어 원반 가장자리를 살짝 감싼다.
        // 권총 대기 자세에서 팔꿈치(Forearm.R)·손목(Hand.R)을 다시 굽혀 어깨가 화면 오른쪽 아래 밖에 오게 맞춘 값 (FpsScannerItem.heldPosition/heldEuler와 짝)
        static readonly Vector3 ScannerHandPosition3P = new Vector3(0.13f, -0.12f, 0.28f);
        static readonly Quaternion ScannerRightRotation3P = new Quaternion(-0.53177f, -0.12536f, -0.83095f, 0.10502f);
        const float ScannerGrip3P = 0.12f;
        static readonly Vector3 ScannerArmsOffset =new Vector3(-0.3209f, -0.6513f, 1.1602f);
        static readonly Vector3 ScannerArmsEuler = new Vector3(308.81f, 287.74f, 55.12f);
        static readonly string[] ScannerBones = {
            "Pointer1.R", "Pointer2.R", "Pointer3.R", "Middle1.R", "Middle2.R", "Middle3.R",
            "Second1.R", "Second2.R", "Second3.R", "Pinky1.R", "Pinky2.R", "Pinky3.R", "Forearm.R", "Hand.R" };
        static readonly Vector3[] ScannerBoneEuler = {
            new Vector3(351.1f, 0f, 359.8f), Vector3.zero, new Vector3(0.1f, 0f, 336.5f),
            new Vector3(346.1f, 1.1f, 351f), new Vector3(359.4f, 0.3f, 303.9f), new Vector3(359.5f, 0.1f, 332.4f),
            new Vector3(357.2f, 0.4f, 344.8f), new Vector3(0.7f, 359.7f, 318.5f), new Vector3(358.8f, 0.3f, 328.8f),
            new Vector3(11.2f, 0.1f, 0.5f), new Vector3(359.6f, 0.2f, 321.1f), new Vector3(359.9f, 0f, 315.8f),
            new Vector3(34.32f, 345.51f, 317.13f), new Vector3(33.20f, 228.75f, 356.68f) };
        // 구급상자 1인칭 (12-08): 상자 뿌리(MedicalKitRoot)는 카메라 앞 가운데 아래, H 면이 카메라 쪽 (Y 180°)
        static readonly Vector3 MedkitHeldPosition = new Vector3(0f, -0.06f, 0.45f);
        static readonly Vector3 MedkitHeldEuler = new Vector3(12f, 180f, 0f);
        // 오른팔 (상자 뿌리 기준). 손바닥이 상자 오른쪽 면 가운데(높이 45%)에 붙고, 손가락은 앞으로 뻗어 상자 뒷모서리를 감싼다
        static readonly Vector3 MedkitArmsOffset = new Vector3(-0.4503f, -0.7922f, -1.2853f);
        static readonly Vector3 MedkitArmsEuler = new Vector3(321.96f, 120.38f, 66.49f);
        static readonly string[] MedkitBones = {
            "Pointer1.R", "Pointer2.R", "Pointer3.R", "Middle1.R", "Middle2.R", "Middle3.R",
            "Second1.R", "Second2.R", "Second3.R", "Pinky1.R", "Pinky2.R", "Pinky3.R", "Forearm.R", "Hand.R" };
        static readonly Vector3[] MedkitBoneEuler = {
            Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero, new Vector3(359.9f, 0f, 351.9f), new Vector3(0f, 0f, 359.4f),
            Vector3.zero, Vector3.zero, new Vector3(359.8f, 0f, 355.8f), Vector3.zero, Vector3.zero, new Vector3(0f, 0f, 342.8f),
            new Vector3(12.52f, 358.39f, 347.32f), new Vector3(35.54f, 323.47f, 342.17f) };
        // 3인칭 (가슴 기준 오른손 위치, 손 뼈 회전 = 바라보는 방향 기준). 왼손은 X 대칭
        // 손목 위치는 상자(가슴 앞 0.36m, 0.2m 아래) 가운데에서 손바닥 반 길이만큼 뒤. 손가락은 앞·조금 아래, 손바닥은 상자 쪽
        static readonly Vector3 MedkitHandPosition3P = new Vector3(0.14f, -0.185f, 0.30f);
        static readonly Quaternion MedkitRightRotation3P = new Quaternion(-0.42442f, -0.47577f, -0.52141f, 0.56713f);
        static readonly Quaternion MedkitLeftRotation3P = new Quaternion(0.56713f, 0.52141f, -0.47577f, 0.42442f);
        // 3인칭 소켓 (오른손 뼈 기준)
        static readonly Vector3 WeaponSocketPosition = new Vector3(0.1667f, -0.0289f, 0.0297f);
        // 3인칭 구급상자 소켓: 상자 오른쪽 면이 오른손바닥에 붙고 상자 가운데가 두 손 사이에 오게 (12-08)
        static readonly Vector3 MedkitSocketPosition = new Vector3(0.0397f, -0.1294f, 0.1386f);
        static readonly Quaternion MedkitSocketRotation = new Quaternion(0.42442f, 0.47577f, 0.52141f, 0.56713f);

        const string HandlelessKitPath = "Assets/Player/Prefabs/Item/SciFiMedKit01_NoHandle.asset";
        const float HandleBottom = 0.345f;   // 모델 좌표: 상자 윗면은 y ≤ 0.337, 손잡이 아치는 y ≥ 0.352

        // 위 손잡이 아치를 뗀 구급상자 메시. 손잡이와 상자가 한 덩어리라 높이로 자른다 (자른 자리는 윗면의 홈으로 남는다)
        static Mesh HandlelessKit()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(HandlelessKitPath);
            var source = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/TirgamesAssets/SciFiWorld/Shared/Weapons/Models/SciFiMedKit01.FBX");
            var mesh = UnityEngine.Object.Instantiate(source); mesh.name = "SciFiMedKit01_NoHandle";
            var vertices = mesh.vertices;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var triangles = mesh.GetTriangles(sub); var kept = new List<int>();
                for (int i = 0; i < triangles.Length; i += 3)
                    if (vertices[triangles[i]].y <= HandleBottom && vertices[triangles[i + 1]].y <= HandleBottom && vertices[triangles[i + 2]].y <= HandleBottom)
                    { kept.Add(triangles[i]); kept.Add(triangles[i + 1]); kept.Add(triangles[i + 2]); }
                mesh.SetTriangles(kept, sub);
            }
            mesh.RecalculateBounds();
            if (existing == null) AssetDatabase.CreateAsset(mesh, HandlelessKitPath);
            else { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            AssetDatabase.SaveAssets();
            return mesh;
        }

        // Chosen from Play renders: self = pressed down toward the body (hand stays on screen); other = needle forward, arm reaching out.
        static readonly Vector3 SelfUseOffset = new Vector3(-0.04f, -0.05f, -0.03f);
        static readonly Vector3 SelfUseTilt = new Vector3(20, 0, 0);
        static readonly Vector3 OtherUseOffset = new Vector3(-0.02f, 0.02f, 0.1f);
        static readonly Vector3 OtherUseTilt = new Vector3(-60, 0, 0);

        static void EditPlayer(Action<GameObject> edit)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            AssetDatabase.ImportAsset(PlayerPrefab, ImportAssetOptions.ForceUpdate); // No stale cached copy is saved back.
            var player = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try { edit(player); PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefab); }
            finally { PrefabUtility.UnloadPrefabContents(player); }
        }

        // A pack-arms copy frozen in the pistol hip-idle grip, right hand only, listed as first-person-only.
        static Transform BuildArms(GameObject player, Transform camera, string name)
        {
            var arms = camera.Find(name);
            if (arms == null)
            {
                arms = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArmsFbx2), camera)).transform;
                arms.name = name;
            }
            if (arms.TryGetComponent<Animator>(out var animator)) animator.enabled = false; // The baked grip pose must not be reset.
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(ArmsFbx2))
                if (item is AnimationClip clip && clip.name == "PistolHipFire") clip.SampleAnimation(arms.gameObject, 0);
            arms.localPosition = ArmsPlacement; arms.localRotation = Quaternion.identity; arms.localScale = new Vector3(1, 1, 0.6f);
            var leftShoulder = FindChild(arms, "Sholder.L"); if (leftShoulder != null) leftShoulder.localScale = Vector3.one * 0.001f; // One-handed item: hide the support hand.
            var glove = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/gloved arms mat URP.mat");
            var visibility = new SerializedObject(player.GetComponent<FpsLocalVisibility>());
            var list = visibility.FindProperty("firstPersonRenderers");
            foreach (var skin in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                skin.sharedMaterial = glove; skin.updateWhenOffscreen = true;
                bool present = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == skin) present = true;
                if (!present) { list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = skin; }
            }
            visibility.ApplyModifiedPropertiesWithoutUndo();
            arms.gameObject.SetActive(false);
            return arms;
        }

        static void HideOldGlove(Transform glove) { if (glove != null) glove.gameObject.SetActive(false); }

        // gripRotation/gripPosition: where the item sits inside the frozen pistol grip while the arms are at their camera placement.
        // The arms keep that offset from the item, so wherever the item's view holds it, the hand stays on its handle.
        static SerializedObject HandsFor(GameObject player, Transform anchor, Transform arms, Quaternion gripRotation, Vector3 gripPosition)
        {
            FpsItemHands hands = null;
            // 같은 anchor를 두 장갑이 따라갈 수 있어(구급상자 양손) 팔까지 같은 것을 찾는다
            foreach (var existing in player.GetComponents<FpsItemHands>())
            {
                var e = new SerializedObject(existing);
                if (e.FindProperty("anchor").objectReferenceValue == anchor && e.FindProperty("arms").objectReferenceValue == arms) hands = existing;
            }
            if (hands == null) hands = player.AddComponent<FpsItemHands>();
            var fields = new SerializedObject(hands);
            fields.FindProperty("anchor").objectReferenceValue = anchor;
            fields.FindProperty("arms").objectReferenceValue = arms;
            Quaternion inverse = Quaternion.Inverse(gripRotation);
            fields.FindProperty("offsetPosition").vector3Value = inverse * (ArmsPlacement - gripPosition);
            fields.FindProperty("offsetEuler").vector3Value = inverse.eulerAngles;
            return fields;
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        const string SuitAlbedo = "Assets/Astronauts_Pack/Astronaut_Pilot/Textures/Body/Astronaut_Suit_Body_Albedo.tga";
        const string GloveAlbedo = Pack + "materials/texture resources/gloved arms/gloved arms albedo.png";
        const string SuitGloveAlbedo = MaterialFolder + "/gloved arms albedo suit.png";

        /// <summary>1인칭 팩 장갑(초록 소매·갈색 가죽)을 3인칭 우주복의 주황 원단 색으로 다시 칠한다. 명암·주름·회색 패드와 버클은 그대로 둔다.</summary>
        [MenuItem("VOID LAST/Player/Match Pack Gloves To Suit Colour")]
        public static void MatchGlovesToSuit()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            Color suit = SuitFabricColour();
            const int N = 2048;
            var glove = Readable(AssetDatabase.LoadAssetAtPath<Texture>(GloveAlbedo), N);
            var px = glove.GetPixels();
            // Region saturation (box-averaged) separates fabric/leather from the grey pads; per-pixel tests leave speckles.
            var integral = new double[(N + 1) * (N + 1)];
            for (int y = 0; y < N; y++)
            {
                double row = 0;
                for (int x = 0; x < N; x++) { Color.RGBToHSV(px[y * N + x], out _, out float s, out _); row += s; integral[(y + 1) * (N + 1) + x + 1] = integral[y * (N + 1) + x + 1] + row; }
            }
            const int R = 12; // ~6 px at 1024, the preview that looked clean
            var output = new Color[px.Length];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int x0 = Mathf.Max(0, x - R), x1 = Mathf.Min(N, x + R + 1), y0 = Mathf.Max(0, y - R), y1 = Mathf.Min(N, y + R + 1);
                    double regionSaturation = (integral[y1 * (N + 1) + x1] - integral[y0 * (N + 1) + x1] - integral[y1 * (N + 1) + x0] + integral[y0 * (N + 1) + x0]) / ((x1 - x0) * (y1 - y0));
                    var c = px[y * N + x];
                    Color.RGBToHSV(c, out float h, out _, out float v);
                    float w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.10f, 0.16f, (float)regionSaturation));
                    if (v > 0.8f) w = 0; // studs and buckles stay metal
                    float reference = h >= 0.12f && h <= 0.5f ? 0.17f : 0.21f; // average brightness of the green sleeve / brown leather
                    float k = Mathf.Clamp(v / reference, 0.45f, 1.5f);
                    output[y * N + x] = Color.Lerp(c, new Color(Mathf.Clamp01(suit.r * k), Mathf.Clamp01(suit.g * k), Mathf.Clamp01(suit.b * k), c.a), w);
                }
            glove.SetPixels(output); glove.Apply();
            File.WriteAllBytes(SuitGloveAlbedo, glove.EncodeToPNG());
            AssetDatabase.ImportAsset(SuitGloveAlbedo, ImportAssetOptions.ForceUpdate);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SuitGloveAlbedo);

            var material = UrpCopy("gloved arms mat"); // Shared by the pistol arms and every item arm.
            material.SetTexture("_BaseMap", texture); material.SetTexture("_MainTex", texture);
            material.SetFloat("_Smoothness", 0.3f); // Suit fabric, not shiny leather.
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            Debug.Log("Pack gloves recoloured to the suit orange " + suit);
        }

        static Color SuitFabricColour()
        {
            var suit = Readable(AssetDatabase.LoadAssetAtPath<Texture>(SuitAlbedo), 512);
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var c in suit.GetPixels())
            {
                Color.RGBToHSV(c, out float h, out float s, out float v);
                if (h > 0.02f && h < 0.08f && s > 0.45f && v > 0.45f) { sum += new Vector3(c.r, c.g, c.b); n++; }
            }
            sum /= Mathf.Max(1, n);
            return new Color(sum.x, sum.y, sum.z);
        }

        static Texture2D Readable(Texture source, int size)
        {
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            var previous = RenderTexture.active; RenderTexture.active = rt;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, size, size), 0, 0); texture.Apply();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            return texture;
        }

        const string WorldMesh = "Assets/Player/Prefabs/Weapons/PackPistol_World.asset";

        /// <summary>3인칭(다른 플레이어가 보는) 손 소켓의 권총도 팩 권총으로 바꾼다. 기존 SciFi 총과 같은 총구 위치에 맞춘다.</summary>
        [MenuItem("VOID LAST/Player/Apply Pack Pistol To World (3P) Socket")]
        public static void ApplyWorldPistol()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            var mesh = BakeWorldMesh();
            var material = UrpCopy("pistol mat");
            AssetDatabase.ImportAsset(PlayerPrefab, ImportAssetOptions.ForceUpdate);
            var player = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                var animator = player.GetComponentInChildren<Animator>(true);
                var socket = animator.GetBoneTransform(HumanBodyBones.RightHand).Find("WorldWeaponSocket");
                var model = socket.Find("PackPistol (3P)");
                if (model == null) { model = new GameObject("PackPistol (3P)").transform; model.SetParent(socket, false); }
                var muzzle = socket.Find("MuzzleFlash");
                model.localPosition = muzzle != null ? muzzle.localPosition : new Vector3(0, 0.032f, 0.128f); // Mesh origin is its muzzle.
                model.localRotation = Quaternion.identity; model.localScale = Vector3.one;
                if (!model.TryGetComponent<MeshFilter>(out var filter)) filter = model.gameObject.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                if (!model.TryGetComponent<MeshRenderer>(out var renderer)) renderer = model.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                var old = socket.Find("SciFiPistol02_2"); if (old != null) old.gameObject.SetActive(false);
                var light = socket.Find("Flashlight (3P)"); if (light != null) light.localPosition = new Vector3(0, -0.005f, 0.085f); // Under the shorter pack barrel.

                var visibility = new SerializedObject(player.GetComponent<FpsLocalVisibility>());
                var list = visibility.FindProperty("worldRenderers");
                bool present = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == renderer) present = true;
                if (!present) { list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = renderer; }
                visibility.ApplyModifiedPropertiesWithoutUndo();

                var drop = player.GetComponent<FpsMagazineDrop>();
                if (drop != null) { var d = new SerializedObject(drop); d.FindProperty("worldClip").objectReferenceValue = null; d.ApplyModifiedPropertiesWithoutUndo(); }
                PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            Debug.Log("World pistol replaced with pack pistol");
        }

        // Static copy of the pack pistol in its idle pose: barrel +Z, up +Y, origin at the muzzle face centre.
        static Mesh BakeWorldMesh()
        {
            var go = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PistolFbx));
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
                foreach (var item in AssetDatabase.LoadAllAssetsAtPath(PistolFbx))
                    if (item is AnimationClip clip && clip.name == "PistolHipFire") clip.SampleAnimation(go, 0);
                var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
                var baked = new Mesh(); skin.BakeMesh(baked, true);
                var toRoot = go.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                var normalMatrix = toRoot.inverse.transpose;
                var vertices = baked.vertices; var normals = baked.normals; var tangents = baked.tangents;
                float front = float.MinValue;
                for (int i = 0; i < vertices.Length; i++) { vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]); front = Mathf.Max(front, vertices[i].z); }
                Vector3 muzzle = Vector3.zero; int count = 0;
                foreach (var v in vertices) if (v.z > front - 0.006f) { muzzle += v; count++; }
                muzzle /= Mathf.Max(1, count);
                for (int i = 0; i < vertices.Length; i++) vertices[i] -= muzzle;
                for (int i = 0; i < normals.Length; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
                for (int i = 0; i < tangents.Length; i++) { var t = toRoot.MultiplyVector(tangents[i]).normalized; tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w); }
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(WorldMesh);
                bool create = mesh == null;
                if (create) mesh = new Mesh { name = "PackPistol_World" };
                mesh.Clear();
                mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents; mesh.uv = baked.uv;
                mesh.subMeshCount = baked.subMeshCount;
                for (int i = 0; i < baked.subMeshCount; i++) mesh.SetTriangles(baked.GetTriangles(i), i);
                mesh.RecalculateBounds();
                if (create) AssetDatabase.CreateAsset(mesh, WorldMesh); else EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssets();
                return mesh;
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static void SetFollower(SerializedProperty item, Transform target, Transform bone, Vector3 position)
        {
            item.FindPropertyRelative("target").objectReferenceValue = target;
            item.FindPropertyRelative("bone").objectReferenceValue = bone;
            item.FindPropertyRelative("localPosition").vector3Value = position;
            item.FindPropertyRelative("localEuler").vector3Value = new Vector3(270.02f, 180, 0); // Camera-aligned at idle.
        }

        static GameObject Place(string fbx, Transform parent, string controllerPath, Material material)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), parent);
            go.transform.localPosition = new Vector3(0, -1.761f, 0.188f); go.transform.localRotation = Quaternion.identity; go.transform.localScale = new Vector3(1, 1, 0.6f); // Same offset as the pack's own FpsController.
            if (!go.TryGetComponent<Animator>(out var animator)) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
            animator.applyRootMotion = false;
            foreach (var skin in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.sharedMaterials = new[] { material };
            return go;
        }

        // The pack's materials use the built-in Standard shader, which this URP project cannot render.
        static Material UrpCopy(string sourceName)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Player/Materials", "PackPistol");
            string path = MaterialFolder + "/" + sourceName + " URP.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var source = AssetDatabase.LoadAssetAtPath<Material>(Pack + "materials/" + sourceName + ".mat");
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = sourceName + " URP" };
            material.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            material.SetColor("_BaseColor", source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
            if (source.GetTexture("_BumpMap") != null) { material.SetTexture("_BumpMap", source.GetTexture("_BumpMap")); material.EnableKeyword("_NORMALMAP"); }
            if (source.GetTexture("_MetallicGlossMap") != null) { material.SetTexture("_MetallicGlossMap", source.GetTexture("_MetallicGlossMap")); material.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            if (source.GetTexture("_OcclusionMap") != null) material.SetTexture("_OcclusionMap", source.GetTexture("_OcclusionMap"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
