// [ 코드 설명 ] 걸어서 뚫고 지나가는 소품 찾기·고치기 (2026-12-07, 플레이테스트 수정 기획 3번).
// 찾기: 층의 걸을 수 있는 자리(NavMesh) 여러 곳에서 무릎(0.35m)·허리(1.0m)·가슴(1.5m) 높이로 사방에 광선을 쏜다.
//       눈에 보이는 소품(렌더러 모양을 잠깐 충돌로 만든 것)에는 맞는데 실제 충돌에는 안 맞으면(더 멀거나 없음) → 뚫리는 소품.
//       여러 광선(기본 6개 이상)이 뚫으면 고칠 목록에 넣는다.
// 빼는 것: 벽에 붙은 찌꺼기(Splat·BioWall·Decal 등 납작한 것), 바닥에서 2.2m 넘게 떠 있는 것(천장 배관·전선),
//          바닥에서 0.4m 넘게 떠 있는 바이오 살덩이(12-05에 일부러 충돌을 끈 것), 아주 작은 것(30cm 미만), 층 벽·계단실 조각, 선체 밖.
// 고치기: 그 소품의 보이는 메시마다 조각별 볼록 충돌(PropCollisionFix와 같은 방식)을 자식 "Collision (Walk Fix)"로 붙인다.
//         원본 씬(Stage2_Ship.unity)의 같은 소품에도 붙여 메뉴 9로 다시 나눠도 남게 한다.
// 메뉴: Tools/VOID LAST/Optimize/Scan Walk-Through Props (Open Scene), Fix Walk-Through Props (Floors)
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Player;

namespace VoidLast.MapTools
{
    public static class PropWalkCheck
    {
        public const string FixChildName = "Collision (Walk Fix)";
        const string SourceScene = "Assets/Map/Scenes/Stage2_Ship.unity";
        const int ProbeLayer = 31;
        const float RayLength = 2.2f;
        static readonly float[] Heights = { 0.35f, 1.0f, 1.5f };
        public static int MinRays = 4;

        static readonly string[] SkipWords = { "splat", "biowall", "decal", "wire", "cable", "particle", "light", "lamp", "glass", "fog", "beam", "door", "_lod1", "_lod2", "_lod3", "screen", "hologram" };

        public class Hit
        {
            public GameObject root;
            public readonly List<MeshFilter> meshes = new List<MeshFilter>();
            public int rays;
            public Vector3 example;
        }

        public class Logged { public string mesh; public Vector3 pos; }
        public static readonly List<Logged> FixedLog = new List<Logged>();

        // ───────────────────────── 메뉴 ─────────────────────────

        [MenuItem("Tools/VOID LAST/Optimize/Scan Walk-Through Props (Open Scene)")]
        public static void ScanMenu()
        {
            int floor = OneSidedFaceFix.FloorOfOpenScene();
            if (floor < 1) { Debug.LogWarning("[WalkCheck] 층 씬(Stage2_Ship_○f)을 열고 실행"); return; }
            var hits = Scan(floor, 500, out string info);
            Debug.Log("[WalkCheck] " + info + "\n" + Report(hits, 60));
        }

        [MenuItem("Tools/VOID LAST/Optimize/Fix Walk-Through Props (Floors)")]
        public static void FixAllMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            FixedLog.Clear();
            var log = new List<string>();
            for (int f = 5; f >= 1; f--) log.Add(FixFloor(f));
            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
            log.Add(src.name + ": " + ApplyLoggedInOpenScene());
            EditorSceneManager.SaveScene(src);
            Debug.Log("[WalkCheck] " + string.Join("\n", log));
        }

        /// <summary>층 씬 하나: 열기 → 찾기·고치기 → 다시 찾기 → 저장</summary>
        public static string FixFloor(int f, int points = 500)
        {
            var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(f), OpenSceneMode.Single);
            var hits = Scan(f, points, out string info);
            string fixLog = Fix(hits.Where(h => h.rays >= MinRays).ToList());
            var after = Scan(f, points, out string info2);
            EditorSceneManager.MarkSceneDirty(scene);
            StairDoorSetup.SaveWithNetworkHashes(scene);
            return scene.name + " (" + info + "): " + fixLog + "\n  after (" + info2 + "): " + after.Count(h => h.rays >= MinRays) + " left\n" + Report(after, 10);
        }

        public static string Report(List<Hit> hits, int max)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var h in hits.Take(max))
                sb.AppendLine((h.rays >= MinRays ? "* " : "  ") + h.rays + " rays  " + OneSidedFaceFix.PathOf(h.root.transform) + "  @" + h.example.ToString("F1"));
            return sb.ToString();
        }

        // ───────────────────────── 찾기 ─────────────────────────

        static bool Skip(Renderer r, float floorY)
        {
            if (!(r is MeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) return true;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return true;
            if (OneSidedFaceFix.IsStructural(mf.sharedMesh)) return true;
            var b = r.bounds;
            if (Mathf.Max(b.size.x, b.size.y, b.size.z) < 0.3f) return true;      // 아주 작은 것
            if (b.size.y < 0.08f) return true;                                     // 바닥·벽에 붙은 납작한 것
            float bottom = b.min.y - floorY;
            if (bottom > 2.2f || b.max.y - floorY < 0.2f || bottom < -1.5f) return true;   // 천장 배관·전선, 바닥 밑
            if (b.size.y > 6f) return true;                                        // 방·복도 구조물
            string n = (r.name + " " + mf.sharedMesh.name).ToLowerInvariant();
            if (SkipWords.Any(n.Contains)) return true;
            if (r.GetComponentInParent<FpsWorldPickup>() != null || r.GetComponentInParent<FpsHealth>() != null) return true;
            if (r.GetComponentInParent<VoidLast.Monster.MonsterHealth>() != null) return true;
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(r.gameObject);
            bool bio = src != null && AssetDatabase.GetAssetPath(src).Contains("BioHorrorSciFiEnvironment");
            if (bio && bottom > 0.4f) return true;                                  // 12-05에 일부러 충돌을 끈 벽·천장 살덩이
            for (var p = r.transform; p != null; p = p.parent)
                if (p.name == "VOID_LAST_Hull" || p.name.StartsWith("Exterior")) return true;   // 선체 밖 우주 정거장
            var lod = r.GetComponentInParent<LODGroup>();
            if (lod != null)
            {
                var lods = lod.GetLODs();
                if (lods.Length > 0 && !lods[0].renderers.Contains(r)) return true;   // LOD0만
            }
            return false;
        }

        /// <summary>소품 하나로 묶는 단위: 가장 가까운 프리팹 인스턴스 루트 (없으면 LOD 묶음, 없으면 그 물체)</summary>
        static GameObject RootOf(Renderer r)
        {
            var pr = PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject);
            if (pr != null && pr.GetComponentsInChildren<Renderer>(true).Length <= 40) return pr;
            var lod = r.GetComponentInParent<LODGroup>();
            return lod != null ? lod.gameObject : r.gameObject;
        }

        public static List<Hit> Scan(int floor, int pointCount, out string info)
        {
            float floorY = (floor - 1) * 8f;
            var scene = EditorSceneManager.GetActiveScene();
            var probes = new List<GameObject>();
            var byProbe = new Dictionary<Collider, (GameObject root, MeshFilter mf)>();
            int candidates = 0;
            try
            {
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var r in go.GetComponentsInChildren<Renderer>(false))
                    {
                        if (Skip(r, floorY)) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        var probe = new GameObject("__walk_probe") { hideFlags = HideFlags.HideAndDontSave, layer = ProbeLayer };
                        probe.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                        probe.transform.localScale = r.transform.lossyScale;
                        var mc = probe.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        probes.Add(probe);
                        byProbe[mc] = (RootOf(r), mf);
                        candidates++;
                    }
                Physics.SyncTransforms();

                // 소품마다: 둘레 16방향, 소품 가장자리에서 0.6m 떨어진 걸을 수 있는 자리(NavMesh)에 서서 소품 가운데를 향해 무릎·허리·가슴 높이로 쏜다
                var groups = new Dictionary<GameObject, Bounds>();
                foreach (var kv in byProbe)
                {
                    var b = kv.Value.mf.GetComponent<Renderer>().bounds;
                    if (groups.TryGetValue(kv.Value.root, out var gb)) { gb.Encapsulate(b); groups[kv.Value.root] = gb; }
                    else groups[kv.Value.root] = b;
                }
                var hits = new Dictionary<GameObject, Hit>();
                int probeMask = 1 << ProbeLayer, worldMask = ~probeMask & ~(1 << 2);   // Ignore Raycast(계단 투명 벽)은 실제 충돌로 안 봄
                int rays = 0;
                foreach (var g in groups)
                {
                    var b = g.Value;
                    float reach = Mathf.Max(b.extents.x, b.extents.z) + 0.6f;
                    var center = new Vector3(b.center.x, floorY, b.center.z);
                    for (int d = 0; d < 16; d++)
                    {
                        var dir = Quaternion.Euler(0f, d * 22.5f, 0f) * Vector3.forward;
                        if (!NavMesh.SamplePosition(center + dir * reach, out var nh, 0.5f, NavMesh.AllAreas)) continue;
                        var foot = nh.position;
                        if (Mathf.Abs(foot.y - floorY) > 1.2f) continue;
                        // 대원이 서 있을 수 있는 자리만 (몸통 자리에 다른 충돌이 없어야)
                        if (Physics.CheckCapsule(foot + Vector3.up * 0.45f, foot + Vector3.up * 1.4f, 0.3f, worldMask, QueryTriggerInteraction.Ignore)) continue;
                        foreach (float h in Heights)
                        {
                            var o = foot + Vector3.up * h;
                            var to = new Vector3(b.center.x, o.y, b.center.z) - o;
                            float len = to.magnitude + 0.2f;
                            if (len < 0.05f) continue;
                            to /= to.magnitude;
                            rays++;
                            if (!Physics.Raycast(o, to, out var ph, len, probeMask, QueryTriggerInteraction.Ignore)) continue;
                            if (!byProbe.TryGetValue(ph.collider, out var info2) || info2.root != g.Key) continue;
                            if (Physics.Raycast(o, to, out var wh, len, worldMask, QueryTriggerInteraction.Ignore) && wh.distance <= ph.distance + 0.15f) continue;
                            // 몸이 거기까지 갈 수 있어야 함: 무릎 높이로 그 거리까지 다른 충돌(책상·선반 등)에 막히지 않아야
                            var knee = new Vector3(o.x, foot.y + 0.35f, o.z);
                            if (Physics.Raycast(knee, to, ph.distance, worldMask, QueryTriggerInteraction.Ignore)) continue;
                            if (!hits.TryGetValue(g.Key, out var hit)) hits[g.Key] = hit = new Hit { root = g.Key, example = ph.point };
                            hit.rays++;
                            if (!hit.meshes.Contains(info2.mf)) hit.meshes.Add(info2.mf);
                        }
                    }
                }
                info = "candidates " + candidates + ", rays " + rays + ", props walked through " + hits.Count;
                return hits.Values.OrderByDescending(h => h.rays).ToList();
            }
            finally
            {
                foreach (var p in probes) if (p != null) Object.DestroyImmediate(p);
                Physics.SyncTransforms();
            }
        }

        // ───────────────────────── 고치기 ─────────────────────────

        static readonly Dictionary<Mesh, List<Mesh>> s_hullCache = new Dictionary<Mesh, List<Mesh>>();

        static List<Mesh> HullsFor(Mesh mesh)
        {
            if (s_hullCache.TryGetValue(mesh, out var list) && list.All(m => m != null)) return list;
            var so = new SerializedObject(mesh);
            var rd = so.FindProperty("m_IsReadable");
            bool was = rd == null || rd.boolValue;
            string path = AssetDatabase.GetAssetPath(mesh);
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            bool reimport = false;
            if (!mesh.isReadable && importer != null && !importer.isReadable) { importer.isReadable = true; importer.SaveAndReimport(); reimport = true; }
            var src = reimport ? AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(m => m.name == mesh.name) ?? mesh : mesh;
            // 이름이 같은 메시가 다른 모델 파일에도 있을 수 있어(Part_A 등) 파일 번호 앞 6글자를 붙인다
            string guid = AssetDatabase.AssetPathToGUID(path);
            list = PropCollisionFix.BuildHullMeshes(src, "Walk_" + src.name.Replace("/", "_") + "_" + (guid.Length >= 6 ? guid.Substring(0, 6) : "x"));
            if (reimport) { importer.isReadable = false; importer.SaveAndReimport(); }
            s_hullCache[mesh] = list;
            return list;
        }

        /// <summary>메시 하나 아래에 조각별 볼록 충돌을 붙인다 (이미 있으면 그대로)</summary>
        static bool AddHulls(MeshFilter mf)
        {
            if (mf == null || mf.sharedMesh == null) return false;
            if (mf.transform.Find(FixChildName) != null) return false;
            var hulls = HullsFor(mf.sharedMesh);
            if (hulls.Count == 0) return false;
            var holder = new GameObject(FixChildName);
            Undo.RegisterCreatedObjectUndo(holder, "Walk fix");
            holder.transform.SetParent(mf.transform, false);
            holder.layer = mf.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(holder, GameObjectUtility.GetStaticEditorFlags(mf.gameObject));
            foreach (var h in hulls)
            {
                var mc = holder.AddComponent<MeshCollider>();
                mc.sharedMesh = h;
                mc.convex = true;
            }
            return true;
        }

        public static string Fix(List<Hit> hits)
        {
            int n = 0;
            var names = new List<string>();
            foreach (var h in hits)
            {
                int added = 0;
                foreach (var mf in h.meshes)
                    if (AddHulls(mf))
                    {
                        added++;
                        FixedLog.Add(new Logged { mesh = mf.sharedMesh.name, pos = mf.transform.position });
                    }
                if (added > 0) { n++; names.Add(OneSidedFaceFix.PathOf(h.root.transform) + " (" + h.rays + ")"); }
            }
            return "fixed " + n + (names.Count > 0 ? "\n  " + string.Join("\n  ", names) : "");
        }

        /// <summary>FixedLog의 메시를 열린 씬(원본 씬)에서 찾아 같은 충돌을 붙인다 (같은 메시 이름, 0.05m 안)</summary>
        public static string ApplyLoggedInOpenScene()
        {
            int n = 0;
            var all = new List<MeshFilter>();
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects()) all.AddRange(root.GetComponentsInChildren<MeshFilter>(true));
            foreach (var lg in FixedLog)
                foreach (var mf in all)
                {
                    if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != lg.mesh) continue;
                    if ((mf.transform.position - lg.pos).sqrMagnitude > 0.0025f) continue;
                    if (AddHulls(mf)) n++;
                    break;
                }
            if (n > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return "walk-fix colliders " + n + "/" + FixedLog.Count;
        }
    }
}
#endif
