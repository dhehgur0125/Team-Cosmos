/* [ 코드 설명 ] 층 씬에 숨을 수 있는 캐비닛(VOID_LAST_HideCabinet)을 자동으로 골라 놓는 에디터 메뉴입니다.
   메뉴: Tools/VOID LAST/Hiding/1 Place Hide Cabinets (2F)  — 메뉴 9(층 씬 다시 나누기)도 2층에 자동 실행.
   기획서(개편 "학습형 추격 AI")의 배치 규칙:
     - 한 층 12~16개, 어디서든 약 15m 안에 하나 (여기서는 방·복도 모든 칸에서 직선 15m로 계산, 넓은 층은 다 못 덮을 수 있음)
     - 버티기 임무 방(2층 = 연료 공급실 fuelRoom)에는 2개 이상
   자리 고르는 법:
     1) 방·복도 안을 1m 간격으로 훑어 대원이 설 수 있는 칸을 찾는다 (계단실 제외)
     2) 그 칸에서 앞뒤좌우로 벽까지 광선을 쏴서, 평평한 벽이면 벽에 등을 붙인 자리를 후보로 한다
     3) 캐비닛 몸통이 들어갈 공간(충돌 + 소품 모양 삼각형, 옆·위 0.12m 여유), 앞쪽 1.6m가 트여 있는지, 문 앞·임무 장치·아이템·몬스터 시작 자리·고치 자리와 떨어져 있는지 확인
     4) 임무 방 2개 → 가장 많은 칸을 새로 덮는 자리부터 (서로 7m 이상) → 12개가 될 때까지 채움
   "Hide Cabinets" 묶음을 (다시) 만들고 번호(id)를 0부터 매긴다. 같은 씬이면 다시 돌려도 같은 자리. */
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Player;
using VoidLast.Monster;
using Object = UnityEngine.Object;

namespace VoidLast.MapTools
{
    public static class HideCabinetSetup
    {
        public const string RootName = "Hide Cabinets";
        const string PrefabPath = "Assets/Map/Props/HideCabinet/VOID_LAST_HideCabinet.prefab";
        const string LayoutPath = "Assets/Map/Stage2_Ship/ship_layout_v2.json";

        const float Cell = 1f;               // 훑는 간격
        const float HalfDepth = 0.44f;       // 캐비닛 앞뒤 반 (0.87/2 + 여유)
        const float CoverRadius = 15f;       // 이 거리(직선) 안이면 '가까이에 캐비닛 있음' (방·복도 모든 칸 기준)
        const float MinSpacing = 7f;         // 캐비닛끼리 최소 거리
        const int MinCount = 12, MaxCount = 16;

        [Serializable] class Layout { public LayoutFloor[] floors; }
        [Serializable] class LayoutFloor { public int n; public float y; public LayoutRoom[] rooms; public LayoutCor[] cors; public LayoutDoor[] doors; }
        [Serializable] class LayoutRoom { public string id, name; public float x0, z0, x1, z1; }
        [Serializable] class LayoutCor { public string id; public LayoutRect[] rects; }
        [Serializable] class LayoutRect { public float x0, z0, x1, z1; }
        [Serializable] class LayoutDoor { public string o, e1, e2; public float line, a, b; }

        struct Spot { public Vector3 pos; public Vector3 normal; public string room; }

        // 벽에 붙은 화면·표지판처럼 충돌이 없는 작은 장식 (캐비닛이 가리면 안 됨)
        static List<Bounds> smallRenderers = new List<Bounds>();
        static PropTris props;

        [MenuItem("Tools/VOID LAST/Hiding/1 Place Hide Cabinets (2F)")]
        public static void PlaceMenu() => Place(2);

        [MenuItem("Tools/VOID LAST/Hiding/1b Place Hide Cabinets (3F)")]
        public static void PlaceMenu3() => Place(3);

        [MenuItem("Tools/VOID LAST/Hiding/1c Place Hide Cabinets (4F)")]
        public static void PlaceMenu4() => Place(4);

        [MenuItem("Tools/VOID LAST/Hiding/1d Place Hide Cabinets (1F)")]
        public static void PlaceMenu1() => Place(1);

        static void Place(int floor)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[HideCabinetSetup] play 중에는 실행할 수 없음"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(floor), OpenSceneMode.Single);
            string result = BuildInOpenScene(floor);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[HideCabinetSetup] " + scene.name + ": " + result);
        }

        [MenuItem("Tools/VOID LAST/Hiding/2 Remove Hide Cabinets (Open Scene)")]
        public static void RemoveMenu()
        {
            var old = GameObject.Find(RootName);
            if (old == null) { Debug.Log("[HideCabinetSetup] 이 씬에 캐비닛 묶음 없음"); return; }
            Undo.DestroyObjectImmediate(old);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        /// <summary>지금 열려 있는 층 씬에 캐비닛을 (다시) 놓는다. 저장은 하지 않음</summary>
        public static string BuildInOpenScene(int floor)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return "캐비닛 프리팹을 찾지 못함";
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            Physics.SyncTransforms();

            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
            var data = layout.floors.FirstOrDefault(f => f.n == floor);
            if (data == null) return floor + "층 배치 정보 없음";
            float floorY = (floor - 1) * 8f;

            // 1) 대원이 설 수 있는 칸 (방 + 복도)
            var rects = new List<(Rect r, string name)>();
            foreach (var room in data.rooms) rects.Add((Rect.MinMaxRect(room.x0, room.z0, room.x1, room.z1), room.name));
            if (data.cors != null)
                foreach (var cor in data.cors) if (cor.rects != null) foreach (var r in cor.rects) rects.Add((Rect.MinMaxRect(r.x0, r.z0, r.x1, r.z1), "복도"));
            var standable = new List<Vector3>();
            var seen = new HashSet<Vector2Int>();
            foreach (var (r, _) in rects)
                for (float x = Mathf.Floor(r.xMin) + 0.5f; x < r.xMax; x += Cell)
                    for (float z = Mathf.Floor(r.yMin) + 0.5f; z < r.yMax; z += Cell)
                    {
                        var key = new Vector2Int(Mathf.RoundToInt(x * 2f), Mathf.RoundToInt(z * 2f));
                        if (!seen.Add(key)) continue;
                        if (InStairwell(x, z)) continue;
                        var p = new Vector3(x, floorY, z);
                        if (CanStand(p, floorY)) standable.Add(p);
                    }

            // 피해야 할 자리
            var avoid = new List<(Vector3 p, float r)>();
            foreach (var d in data.doors ?? Array.Empty<LayoutDoor>())
            {
                float mid = (d.a + d.b) * 0.5f;
                avoid.Add((d.o == "x" ? new Vector3(d.line, floorY, mid) : new Vector3(mid, floorY, d.line), 1.4f + Mathf.Abs(d.b - d.a) * 0.5f));
            }
            foreach (var m in Object.FindObjectsByType<MissionInteractable>(FindObjectsInactive.Include)) avoid.Add((m.transform.position, 3f));
            foreach (var p in Object.FindObjectsByType<FpsWorldPickup>(FindObjectsInactive.Include)) avoid.Add((p.transform.position, 1.6f));
            foreach (var m in Object.FindObjectsByType<MonsterHealth>(FindObjectsInactive.Include)) avoid.Add((m.transform.position, 4f));
            foreach (var s in Object.FindObjectsByType<StairDoorController>(FindObjectsInactive.Include)) avoid.Add((s.transform.position, 4f));
            var cocoons = Object.FindAnyObjectByType<CocoonSystem>(FindObjectsInactive.Include);
            if (cocoons != null && cocoons.spawnSpots != null) foreach (var c in cocoons.spawnSpots) avoid.Add((c, 1.8f));
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name.StartsWith("Arrival_") || t.name.StartsWith("Player Spawn")) avoid.Add((t.position, 2.5f));

            smallRenderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                .Where(r => r.enabled && !(r is ParticleSystemRenderer) && Mathf.Max(r.bounds.size.x, r.bounds.size.y, r.bounds.size.z) < 3f
                            && Mathf.Abs(r.bounds.center.y - floorY - 1.5f) < 3f)
                .Select(r => r.bounds).ToList();
            // 합쳐진 메시 안의 벽 화면(…Computer…)은 삼각형마다 따로 본다
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                string n = mr.name;
                if (n.IndexOf("Computer", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("Screen", StringComparison.OrdinalIgnoreCase) < 0
                    && n.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var m = mr.transform.localToWorldMatrix;
                // 읽기 금지 메시도 에디터에서는 MeshData로 읽을 수 있다
                using (var all = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var md = all[0];
                    using (var v = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp))
                    {
                        md.GetVertices(v);
                        for (int sub = 0; sub < md.subMeshCount; sub++)
                        {
                            int count = md.GetSubMesh(sub).indexCount;
                            using (var tris = new Unity.Collections.NativeArray<int>(count, Unity.Collections.Allocator.Temp))
                            {
                                md.GetIndices(tris, sub);
                                for (int i = 0; i + 2 < count; i += 3)
                                {
                                    var tb = new Bounds(m.MultiplyPoint3x4(v[tris[i]]), Vector3.zero);
                                    tb.Encapsulate(m.MultiplyPoint3x4(v[tris[i + 1]]));
                                    tb.Encapsulate(m.MultiplyPoint3x4(v[tris[i + 2]]));
                                    if (Mathf.Abs(tb.center.y - floorY - 1.5f) < 3f) smallRenderers.Add(tb);
                                }
                            }
                        }
                    }
                }
            }

            // 인테리어 소품 모양(삼각형) — 충돌이 없거나 커서 위에서 못 거른 소품과 몸통이 겹치지 않게 (2026-12-06)
            props = new PropTris(floorY);

            // 2~3) 벽에 붙일 수 있는 자리
            var candidates = new List<Spot>();
            var dirs = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            var taken = new HashSet<Vector3Int>();
            foreach (var p in standable)
                foreach (var dir in dirs)
                {
                    if (!WallSpot(p, dir, floorY, out var spot)) continue;
                    var key = Vector3Int.RoundToInt(new Vector3(spot.pos.x * 2f, 0f, spot.pos.z * 2f) + spot.normal * 10f);
                    if (!taken.Add(key)) continue;
                    bool bad = false;
                    foreach (var (ap, ar) in avoid)
                    {
                        Vector3 d = ap - spot.pos; if (Mathf.Abs(d.y) > 4f) continue; d.y = 0f;
                        if (d.magnitude < ar) { bad = true; break; }
                    }
                    if (bad) continue;
                    spot.room = RoomName(rects, spot.pos);
                    candidates.Add(spot);
                }

            // 2F: room-to-room corridors only, 19 cabinets (2026-12-09 playtest request).
            if (floor == 2) candidates.RemoveAll(s => s.room != "복도"
                || !data.cors.Any(c => c.rects != null && c.rects.Any(r =>
                    s.pos.x >= r.x0 && s.pos.x <= r.x1 && s.pos.z >= r.z0 && s.pos.z <= r.z1)));
            int minCount = floor == 2 ? 19 : MinCount;
            int maxCount = floor == 2 ? 19 : MaxCount;

            // 4) 고르기
            var chosen = new List<Spot>();
            bool FarEnough(Spot s) => chosen.All(c => Flat(c.pos - s.pos) >= MinSpacing);
            var missionRoom = floor == 2 ? (Bounds?)null : MissionRoom(floor);
            // 임무 방 범위는 벽보다 조금 안쪽까지라 벽에 붙인 자리가 빠짐 → 옆으로 0.6m씩 넓혀서 봄
            if (missionRoom.HasValue) { var mb = missionRoom.Value; mb.Expand(new Vector3(1.2f, 0f, 1.2f)); missionRoom = mb; }
            if (missionRoom.HasValue)
            {
                var inRoom = candidates.Where(s => Inside(missionRoom.Value, s.pos)).ToList();
                // 방 안에서 서로 가장 먼 둘 (방이 작으면 간격 규칙은 4m로 완화)
                float best = -1f; Spot a = default, b = default;
                for (int i = 0; i < inRoom.Count; i++)
                    for (int j = i + 1; j < inRoom.Count; j++)
                    {
                        float d = Flat(inRoom[i].pos - inRoom[j].pos);
                        if (d > best) { best = d; a = inRoom[i]; b = inRoom[j]; }
                    }
                if (best >= 4f) { chosen.Add(a); chosen.Add(b); }
                else if (inRoom.Count > 0) chosen.Add(inRoom[0]);
            }
            var covered = new bool[standable.Count];
            void Cover(Spot s) { for (int i = 0; i < standable.Count; i++) if (!covered[i] && Flat(standable[i] - s.pos) <= CoverRadius) covered[i] = true; }
            foreach (var c in chosen) Cover(c);
            while (chosen.Count < maxCount)
            {
                Spot pick = default; int bestGain = 0;
                foreach (var s in candidates)
                {
                    if (!FarEnough(s)) continue;
                    int gain = 0;
                    for (int i = 0; i < standable.Count; i++) if (!covered[i] && Flat(standable[i] - s.pos) <= CoverRadius) gain++;
                    if (gain > bestGain) { bestGain = gain; pick = s; }
                }
                if (bestGain == 0) break;
                chosen.Add(pick); Cover(pick);
            }
            // 다 덮였는데 12개가 안 되면, 가장 가까운 캐비닛이 먼 자리부터 채움
            while (chosen.Count < minCount)
            {
                Spot pick = default; float bestDist = 0f;
                foreach (var s in candidates)
                {
                    float d = chosen.Count == 0 ? 999f : chosen.Min(c => Flat(c.pos - s.pos));
                    if (d > bestDist) { bestDist = d; pick = s; }
                }
                if (bestDist < 4f) break;
                chosen.Add(pick); Cover(pick);
            }
            int uncovered = covered.Count(c => !c);

            // 놓기 (번호는 위치 순서로)
            chosen = chosen.OrderBy(s => Mathf.Round(s.pos.z)).ThenBy(s => s.pos.x).ToList();
            var root = new GameObject(RootName).transform;
            for (int i = 0; i < chosen.Count; i++)
            {
                var s = chosen[i];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                go.transform.SetPositionAndRotation(s.pos, Quaternion.LookRotation(s.normal, Vector3.up));
                go.name = "HideCabinet " + i + " (" + s.room + ")";
                var cab = go.GetComponent<HideCabinet>();
                cab.id = i;
                EditorUtility.SetDirty(cab);
            }

            string inMission = missionRoom.HasValue ? ", 임무 방 " + chosen.Count(s => Inside(missionRoom.Value, s.pos)) + "개" : "";
            return "캐비닛 " + chosen.Count + "개 (후보 " + candidates.Count + "곳, 걸을 수 있는 칸 " + standable.Count + " 중 " + CoverRadius + "m 밖 " + uncovered + inMission + ")";
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
        static bool Inside(Bounds b, Vector3 p) => p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;
        static bool InStairwell(float x, float z) => Mathf.Abs(x) > 40.5f && Mathf.Abs(z) < 10f;

        static string RoomName(List<(Rect r, string name)> rects, Vector3 p)
        {
            foreach (var (r, name) in rects) if (name != "복도" && r.Contains(new Vector2(p.x, p.z))) return name;
            return "복도";
        }

        /// <summary>층별 버티기 임무 방 (캐비닛 2개 이상)</summary>
        static Bounds? MissionRoom(int floor)
        {
            switch (floor)
            {
                case 1: return new Bounds(new Vector3(38f, 2f, -28f), new Vector3(16f, 6f, 20f));   // 발사 관제실 (발사 시퀀스·격벽 1 앞에서 모이는 곳)
                case 2: { var d = Object.FindAnyObjectByType<F2MissionDirector>(FindObjectsInactive.Include); return d != null ? d.fuelRoom : new Bounds(new Vector3(-62f, 10f, 26f), new Vector3(22f, 6f, 18f)); }
                case 3: return new Bounds(new Vector3(7f, 18f, -12f), new Vector3(28f, 6f, 20f));   // 중앙 관제실 (최종 전송 콘솔에서 경보를 버티는 곳)
                case 4: { var d = Object.FindAnyObjectByType<F4MissionDirector>(FindObjectsInactive.Include); return d != null ? d.generatorRoom : (Bounds?)null; }
            }
            return null;
        }

        /// <summary>그 칸에 바닥이 있고 대원이 설 공간이 있는지</summary>
        static bool CanStand(Vector3 p, float floorY)
        {
            if (!Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 1.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(hit.point.y - floorY) > 0.2f) return false;
            return !Physics.CheckCapsule(p + Vector3.up * 0.65f, p + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore);
        }

        /// <summary>p에서 dir 쪽 벽에 등을 붙여 캐비닛을 놓을 수 있는지</summary>
        static bool WallSpot(Vector3 p, Vector3 dir, float floorY, out Spot spot)
        {
            spot = default;
            // 세 높이에서 같은 거리에 벽이 있어야 평평한 벽 (선반·배관 같은 것 말고)
            float[] heights = { 0.4f, 1.2f, 2.1f };
            float first = -1f; Vector3 normal = Vector3.zero;
            foreach (float h in heights)
            {
                if (!Physics.Raycast(p + Vector3.up * h, dir, out var hit, 1.5f, ~0, QueryTriggerInteraction.Ignore)) return false;
                if (Vector3.Dot(hit.normal, -dir) < 0.95f) return false;
                if (first < 0f) { first = hit.distance; normal = -dir; }
                else if (Mathf.Abs(hit.distance - first) > 0.08f) return false;
            }
            if (first < 0.2f) return false;
            // 옆으로 0.5m씩 비켜서도 같은 벽 (캐비닛 너비만큼 벽이 이어짐)
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            foreach (float s in new[] { -0.5f, 0.5f })
                foreach (float h in new[] { 0.6f, 1.8f })
                {
                    if (!Physics.Raycast(p + side * s + Vector3.up * h, dir, out var hit, first + 0.3f, ~0, QueryTriggerInteraction.Ignore)) return false;
                    if (Mathf.Abs(hit.distance - first) > 0.1f || Vector3.Dot(hit.normal, -dir) < 0.95f) return false;
                }

            Vector3 wall = p + dir * first; wall.y = floorY;
            Vector3 pos = wall + normal * HalfDepth;
            Quaternion rot = Quaternion.LookRotation(normal, Vector3.up);
            // 바닥 높이 맞추기
            if (!Physics.Raycast(pos + Vector3.up * 1f, Vector3.down, out var ground, 1.5f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Mathf.Abs(ground.point.y - floorY) > 0.15f) return false;
            pos.y = ground.point.y;
            // 몸통 공간 (1.1 × 2.42 × 0.87, 조금 줄여서)
            if (Physics.CheckBox(pos + Vector3.up * 1.26f, new Vector3(0.54f, 1.17f, 0.41f), rot, ~0, QueryTriggerInteraction.Ignore)) return false;
            // 충돌 없는 벽 장식(화면 등)과 겹치지 않게: 바닥 위 0.3~2.4m, 벽 조금 뒤부터 캐비닛 앞면까지
            var look = new Bounds(pos + Vector3.up * 1.35f, Vector3.zero);
            Vector3 right = Vector3.Cross(Vector3.up, normal);
            look.Encapsulate(pos + right * 0.6f + normal * -0.8f + Vector3.up * 0.3f);   // 화면은 충돌 벽보다 0.2~0.3m 뒤에 있기도 함
            look.Encapsulate(pos - right * 0.6f + normal * 0.45f + Vector3.up * 2.4f);
            foreach (var b in smallRenderers) if (b.Intersects(look)) return false;
            // 소품 모양과 몸통이 겹치면 안 됨 (충돌을 끈 살덩이·배관, 3m 넘는 소품 등)
            if (props != null && props.Overlaps(pos, rot, out _)) return false;
            // 앞쪽 1.6m 트임 (대원이 드나들고 복도가 막히지 않게)
            if (Physics.CheckBox(pos + normal * (HalfDepth + 0.9f) + Vector3.up * 1.15f, new Vector3(0.6f, 0.85f, 0.8f), rot, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!CanStand(pos + normal * 0.9f, floorY) || !CanStand(pos + normal * 1.9f, floorY)) return false;
            // 몬스터가 문 앞까지 올 수 있어야 함
            if (!NavMesh.SamplePosition(pos + normal * 1.4f, out var nav, 0.6f, NavMesh.AllAreas) || Mathf.Abs(nav.position.y - floorY) > 0.4f) return false;
            spot = new Spot { pos = pos, normal = normal };
            return true;
        }

        /// <summary>열린 층 씬에 놓인 캐비닛 중 소품과 겹치는 것 목록 (확인용)</summary>
        public static List<string> FindOverlapsInOpenScene(int floor, float margin = PropTris.Margin)
        {
            var list = new List<string>();
            var root = GameObject.Find(RootName);
            if (root == null) return list;
            var tris = new PropTris((floor - 1) * 8f);
            foreach (Transform c in root.transform)
                if (tris.Overlaps(c.position, c.rotation, margin, out string who)) list.Add(c.name + " ↔ " + who);
            return list;
        }

        /// <summary>층 높이 근처 소품 메시의 삼각형 (2m 칸으로 나눠 둠). 캐비닛 몸통(상자)과 겹치는지 본다</summary>
        public class PropTris
        {
            const float GridSize = 2f;
            // 캐비닛 몸통 (원점 = 바닥 가운데, 앞 = +Z). 바닥·뒤 벽에 닿는 것은 겹침이 아니게 조금 줄임
            static readonly Vector3 BoxMin = new Vector3(-0.53f, 0.06f, -0.39f);
            static readonly Vector3 BoxMax = new Vector3(0.53f, 2.38f, 0.42f);

            readonly List<Vector3> v = new List<Vector3>();
            readonly List<int> owner = new List<int>();
            readonly List<string> names = new List<string>();
            readonly Dictionary<Vector2Int, List<int>> grid = new Dictionary<Vector2Int, List<int>>();

            public PropTris(float floorY)
            {
                float lo = floorY + 0.06f, hi = floorY + 2.38f + Margin;
                var cache = new Dictionary<Mesh, (Vector3[] v, int[] t)>();
                foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!mr.enabled || mr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                    if (mr.GetComponentInParent<HideCabinet>(true) != null) continue;
                    if (mr.name.IndexOf("Splat", StringComparison.OrdinalIgnoreCase) >= 0) continue;   // 바닥·벽에 납작하게 칠한 얼룩은 겹쳐도 됨
                    var b = mr.bounds;
                    if (b.max.y < lo || b.min.y > hi) continue;
                    var lg = mr.GetComponentInParent<LODGroup>();
                    if (lg != null)
                    {
                        var lods = lg.GetLODs();
                        if (lods.Length > 0 && !lods[0].renderers.Contains(mr)) continue;   // LOD0만
                    }
                    var mf = mr.GetComponent<MeshFilter>();
                    var mesh = mf != null ? mf.sharedMesh : null;
                    if (mesh == null) continue;
                    if (!cache.TryGetValue(mesh, out var data)) { data = Read(mesh); cache[mesh] = data; }
                    if (data.v == null) continue;
                    int id = names.Count;
                    names.Add(OneSidedFaceFix.PathOf(mr.transform));
                    var m = mr.transform.localToWorldMatrix;
                    var t = data.t;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(data.v[t[i]]), c = m.MultiplyPoint3x4(data.v[t[i + 1]]), d = m.MultiplyPoint3x4(data.v[t[i + 2]]);
                        float ymin = Mathf.Min(a.y, Mathf.Min(c.y, d.y)), ymax = Mathf.Max(a.y, Mathf.Max(c.y, d.y));
                        if (ymax < lo || ymin > hi) continue;   // 바닥·천장
                        int k = v.Count / 3;
                        v.Add(a); v.Add(c); v.Add(d); owner.Add(id);
                        int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(c.x, d.x)) / GridSize), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(c.x, d.x)) / GridSize);
                        int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(c.z, d.z)) / GridSize), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(c.z, d.z)) / GridSize);
                        if ((x1 - x0 + 1) * (z1 - z0 + 1) > 400) continue;   // 아주 큰 면(바깥 선체 등)은 무시
                        for (int x = x0; x <= x1; x++)
                            for (int z = z0; z <= z1; z++)
                            {
                                var key = new Vector2Int(x, z);
                                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                                l.Add(k);
                            }
                    }
                }
            }

            static (Vector3[] v, int[] t) Read(Mesh mesh)
            {
                using (var all = Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var md = all[0];
                    var verts = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
                    md.GetVertices(verts);
                    var tris = new List<int>();
                    for (int sub = 0; sub < md.subMeshCount; sub++)
                    {
                        var sm = md.GetSubMesh(sub);
                        if (sm.topology != MeshTopology.Triangles) continue;
                        var idx = new Unity.Collections.NativeArray<int>(sm.indexCount, Unity.Collections.Allocator.Temp);
                        md.GetIndices(idx, sub);
                        tris.AddRange(idx);
                        idx.Dispose();
                    }
                    var arr = verts.ToArray();
                    verts.Dispose();
                    return (arr, tris.ToArray());
                }
            }

            /// <summary>캐비닛을 pos·rot에 놓으면 소품 삼각형과 겹치는지 (겹치는 소품 이름)</summary>
            public bool Overlaps(Vector3 pos, Quaternion rot, out string who) => Overlaps(pos, rot, Margin, out who);

            /// <summary>몸통 둘레 여유 (옆·위·앞). 소품이 몸통에 딱 붙어 있어도 겹쳐 보이므로 조금 띄움</summary>
            public const float Margin = 0.12f;

            public bool Overlaps(Vector3 pos, Quaternion rot, float margin, out string who)
            {
                who = null;
                var inv = Matrix4x4.TRS(pos, rot, Vector3.one).inverse;
                Vector3 mn = BoxMin - new Vector3(margin, 0f, 0f), mx = BoxMax + new Vector3(margin, margin, margin);
                Vector3 center = (mn + mx) * 0.5f, half = (mx - mn) * 0.5f;
                var seenTri = new HashSet<int>();
                int gx0 = Mathf.FloorToInt((pos.x - 1.3f) / GridSize), gx1 = Mathf.FloorToInt((pos.x + 1.3f) / GridSize);
                int gz0 = Mathf.FloorToInt((pos.z - 1.3f) / GridSize), gz1 = Mathf.FloorToInt((pos.z + 1.3f) / GridSize);
                for (int x = gx0; x <= gx1; x++)
                    for (int z = gz0; z <= gz1; z++)
                    {
                        if (!grid.TryGetValue(new Vector2Int(x, z), out var l)) continue;
                        foreach (int k in l)
                        {
                            if (!seenTri.Add(k)) continue;
                            Vector3 a = inv.MultiplyPoint3x4(v[k * 3]) - center, b = inv.MultiplyPoint3x4(v[k * 3 + 1]) - center, c = inv.MultiplyPoint3x4(v[k * 3 + 2]) - center;
                            if (TriBox(a, b, c, half)) { who = names[owner[k]]; return true; }
                        }
                    }
                return false;
            }

            // 삼각형-상자 겹침 (분리축 13개, Akenine-Möller)
            static bool TriBox(Vector3 a, Vector3 b, Vector3 c, Vector3 h)
            {
                if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < -h.x || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > h.x) return false;
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < -h.y || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > h.y) return false;
                if (Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < -h.z || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > h.z) return false;
                Vector3 e0 = b - a, e1 = c - b, e2 = a - c;
                Vector3 n = Vector3.Cross(e0, e1);
                if (n.sqrMagnitude > 1e-12f)
                {
                    float r = h.x * Mathf.Abs(n.x) + h.y * Mathf.Abs(n.y) + h.z * Mathf.Abs(n.z);
                    if (Mathf.Abs(Vector3.Dot(n, a)) > r) return false;
                }
                Vector3[] edges = { e0, e1, e2 };
                Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
                foreach (var e in edges)
                    foreach (var u in axes)
                    {
                        Vector3 ax = Vector3.Cross(u, e);
                        if (ax.sqrMagnitude < 1e-12f) continue;
                        float pa = Vector3.Dot(a, ax), pb = Vector3.Dot(b, ax), pc = Vector3.Dot(c, ax);
                        float r = h.x * Mathf.Abs(ax.x) + h.y * Mathf.Abs(ax.y) + h.z * Mathf.Abs(ax.z);
                        if (Mathf.Min(pa, Mathf.Min(pb, pc)) > r || Mathf.Max(pa, Mathf.Max(pb, pc)) < -r) return false;
                    }
                return true;
            }
        }
    }
}
#endif
