// VOID LAST - 1층 탈출선(EscapeShip_Discovery) 탑승문 안쪽 정리
// 키트 실내 배치 그대로라 탑승문 바로 안쪽에 의자 2개·천장 모니터 팔 2개·문 쪽으로 내려오는 배관이 있어
// 문을 반쯤 막는 것처럼 보였다 → 그 소품들은 끄고(지우지 않음), 문 앞을 비운 채로 천장 입구등·바닥 경고 줄·벽 화살표만 붙인다.
// 메뉴: Tools/VOID LAST/Floors/Tidy Escape Ship Entrance (열린 씬에 적용, 다시 실행해도 같은 결과)
// ShipHullBuilder(탈출선 만들 때)와 FloorSceneBuilder(1층 씬 만들 때)도 이것을 부른다.
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VoidLast.MapTools
{
    public static class EscapeShipEntranceSetup
    {
        const string KitDir = "Assets/Creepy_Cat/3D Scifi Kit Vol 4/Prefabs/";
        public const string DressName = "Boarding_Bay_Dressing";
        // 탈출선 로컬 좌표 (ShipHullBuilder.HatchZ0/Z1 과 같은 값): 탑승문 z -6.8 ~ -3.8, 안쪽 벽면 x 4.45
        const float HatchZ0 = -6.8f, HatchZ1 = -3.8f, WallX = 4.45f;
        const float ZMid = (HatchZ0 + HatchZ1) * 0.5f;

        [MenuItem("Tools/VOID LAST/Floors/Tidy Escape Ship Entrance")]
        static void Menu()
        {
            string r = TidyOpenScene();
            Debug.Log("[EscapeShipEntrance] " + r);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        /// <summary>열린 씬의 탈출선을 찾아 정리한다. 탈출선이 없으면 아무것도 안 함.</summary>
        public static string TidyOpenScene()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "EscapeShip_Discovery" && t.Find("Boarding_Door") != null)
                    return Tidy(t);
            return "escape ship: 없음";
        }

        public static string Tidy(Transform ship)
        {
            // ---- 1) 문 앞을 막던 키트 소품 끄기 (지우지 않고 꺼 둠 → 되돌리기 쉬움)
            int hidden = 0;
            foreach (var t in ship.GetComponentsInChildren<Transform>(true))
            {
                if (t == ship || t.parent == null) continue;
                var lp = ship.InverseTransformPoint(t.position);
                bool hit = false;
                // 문 쪽을 등지고 놓인 조종 의자 2개 (콘솔에 딸린 의자는 부모가 P_Console_01 이라 해당 없음)
                if (t.name == "P_Ship_Interior_PilotChair_01" && t.parent.name == "P_Interior_03" && lp.x > 1.5f && Mathf.Abs(lp.z - ZMid) < 2.5f) hit = true;
                // 문 바로 안쪽 천장에 매달린 모니터 팔 2개 (문으로 들어올 때 눈높이)
                if (t.name == "P_Monitor_Support_01" && t.parent.name == "P_Interior_03" && lp.x > 1.5f && Mathf.Abs(lp.z - ZMid) < 3f) hit = true;
                // 천장 배관에서 문 쪽으로 비스듬히 내려오던 배관 (아래쪽은 예전에 꺼져서 공중에서 끊겨 보였음)
                if (t.name == "Angle_01" && lp.x > 0f && Mathf.Abs(lp.z - ZMid) < 1f) hit = true;
                if (hit && t.gameObject.activeSelf) { t.gameObject.SetActive(false); hidden++; }
            }

            // ---- 2) 꾸미기: 문 앞은 비워 두고 천장·바닥·벽 면에만 붙인다 (충돌 없음, 그림자 없음)
            var old = ship.Find(DressName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(DressName).transform;
            root.SetParent(ship, false);
            int added = 0;

            // 천장 입구등 + 약한 빛 (평평한 천장 부분, 문 정면)
            if (Put(root, ship, "SpaceShip_Discovery/Interior_Modules/P_Ship_Interior_Lamp_02", new Vector3(2.36f, 4.98f, ZMid), Vector3.zero)) added++;
            var lightGo = new GameObject("Entrance Light");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = new Vector3(2.4f, 4.6f, ZMid);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.range = 4.5f; light.intensity = 1.2f;
            light.color = new Color(0.8f, 0.9f, 1f);
            light.shadows = LightShadows.None; light.lightmapBakeType = LightmapBakeType.Realtime;

            // 바닥 경고 줄: 경사가 시작되는 곳(통로 가장자리)에 문 폭만큼, 문 쪽 길을 표시
            float floorY = FloorY(ship, new Vector3(2.46f, 3f, ZMid), 1.265f);
            if (Put(root, ship, "Props/Signs/P_Sign_Diagonal_Line", new Vector3(2.46f, floorY + 0.012f, ZMid - 0.68f), new Vector3(-90f, 90f, 0f))) added++;
            if (Put(root, ship, "Props/Signs/P_Sign_Diagonal_Line", new Vector3(2.46f, floorY + 0.012f, ZMid + 0.68f), new Vector3(-90f, 90f, 0f))) added++;

            // 벽 화살표: 문 양옆 벽(눈높이)에서 문 쪽을 가리킴
            if (Put(root, ship, "Props/Signs/P_Sign_Arrow_01", new Vector3(WallX - 0.02f, 2.92f, HatchZ0 - 0.88f), new Vector3(0f, -90f, 90f))) added++;
            if (Put(root, ship, "Props/Signs/P_Sign_Arrow_01", new Vector3(WallX - 0.02f, 2.92f, HatchZ1 + 0.88f), new Vector3(0f, -90f, -90f))) added++;

            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            return "escape ship entrance: hidden=" + hidden + " dressing=" + added;
        }

        static bool Put(Transform root, Transform ship, string path, Vector3 local, Vector3 localEuler)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + path + ".prefab");
            if (pf == null) { Debug.LogWarning("[EscapeShipEntrance] prefab 없음: " + path); return false; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, root.gameObject.scene);
            go.transform.SetParent(root, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            return true;
        }

        /// <summary>탈출선 로컬 위치에서 아래로 광선을 쏴 바닥 높이(로컬 y)를 찾는다. 못 찾으면 기본값.</summary>
        static float FloorY(Transform ship, Vector3 localFrom, float fallback)
        {
            var from = ship.TransformPoint(localFrom);
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(from, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(ship)) best = Mathf.Max(best, ship.InverseTransformPoint(h.point).y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }
    }
}
#endif
