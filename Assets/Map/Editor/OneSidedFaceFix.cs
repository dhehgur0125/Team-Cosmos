// 한쪽 면만 있는 물체 지우기 (층 씬 곳곳에서 어떤 물체가 한쪽에서 보면 뚫려 보이던 문제, 2026-12-06)
// 1) 찾기: 층마다 대원이 걸을 수 있는 곳(NavMesh) 위 눈높이에서 사방(6방향)을 찍는다.
//    모든 면을 양쪽 다 그리되, 화면에서 가장 앞에 있는 면이 '뒷면'인 칸을 센다.
//    = 게임에서는 그 자리가 뚫려 보이는 곳 (닫힌 물체는 뒷면이 앞면에 가려 0).
// 2) 지우기: 많이 뚫려 보이는 물체(Bad)를 지운다 (LOD 묶음·그 물체만 든 프리팹은 통째로).
//    층 벽 전체를 합친 메시(Baked)·계단실 조각은 지우면 벽이 통째로 사라지므로 그 메시 파일만 양면으로 고친다.
//    층 씬에서 지운 물체는 원본 씬(Stage2_Ship)에서도 같은 자리의 물체를 지운다 → 메뉴 9로 다시 나눠도 안 생김.
// 메뉴: Tools/VOID LAST/Optimize/Remove One-Sided Objects (Floors) — 층 씬 5개 검사 + 지우기 + 원본 씬에도 적용.
//       Tools/VOID LAST/Optimize/Scan One-Sided Objects (Open Scene) — 열린 층 씬 검사만 (콘솔에 목록).
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace VoidLast.MapTools
{
    public static class OneSidedFaceFix
    {
        const string SourceScene = "Assets/Map/Scenes/Stage2_Ship.unity";

        const int Res = 128;            // 한 방향 화면 크기 (칸)
        const float Range = 50f;        // 이 거리 안의 물체만 그림
        public static int MinTotal = 1000;      // 모든 화면에서 뚫린 칸이 이만큼 이상이거나
        public static int MinBest = 150;        // 한 화면에서 이만큼 이상(화면의 약 1%) 뚫려 보여야 고침 (벽 사이 가는 틈은 무시)
        public static int MinViews = 2;         // 서로 다른 화면 2개 이상에서 보여야 고침
        // 2026-12-07: 5층은 기준을 낮춰(합 30칸·2화면, 800곳) 다시 지움 — 플레이테스트에서 작은 물체도 뒷면이 보였음

        public class Hit
        {
            public Renderer renderer;
            public Mesh mesh;
            public int back, front, views;
            public Vector3 bestPos; public Quaternion bestRot; public int bestBack;
            public bool exterior;   // 선체 밖 우주 정거장 (조종실·격납고 틈으로만 보임 → 고치지 않음)
            public bool Bad => !exterior && (back >= MinTotal || bestBack >= MinBest) && views >= MinViews;
        }

        // ───────────────────────── 메뉴 ─────────────────────────

        [MenuItem("Tools/VOID LAST/Optimize/Remove One-Sided Objects (Floors)")]
        public static void RunAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[OneSided] play 중에는 실행할 수 없음"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = new List<string>();
            RemovedLog.Clear();
            for (int f = 5; f >= 1; f--) log.Add(RunFloor(f));
            var src = EditorSceneManager.OpenScene(SourceScene, OpenSceneMode.Single);
            log.Add(src.name + ": " + RemoveLoggedInOpenScene());
            EditorSceneManager.SaveScene(src);
            Debug.Log("[OneSided] " + string.Join("\n", log));
        }

        /// <summary>층 씬 하나: 열기 → 찾기·지우기(뚫린 물체가 없어질 때까지 최대 3번) → 저장</summary>
        public static string RunFloor(int f, int points = 400)
        {
            var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(f), OpenSceneMode.Single);
            var log = new List<string>();
            for (int pass = 0; pass < 3; pass++)
            {
                var hits = Scan(f, points, out string info);
                if (!hits.Any(h => h.Bad)) { log.Add("pass " + pass + " (" + info + "): clean"); break; }
                log.Add("pass " + pass + " (" + info + "): " + Fix(hits));
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return scene.name + "\n" + string.Join("\n", log);
        }

        [MenuItem("Tools/VOID LAST/Optimize/Scan One-Sided Objects (Open Scene)")]
        public static void ScanOpenSceneMenu()
        {
            int floor = FloorOfOpenScene();
            if (floor < 1) { Debug.LogWarning("[OneSided] 층 씬(Stage2_Ship_○f)을 열고 실행"); return; }
            var hits = Scan(floor, 400, out string info);
            Debug.Log("[OneSided] " + info + "\n" + Report(hits, 80));
        }

        public static int FloorOfOpenScene()
        {
            string n = EditorSceneManager.GetActiveScene().name;
            for (int f = 1; f <= 5; f++) if (n == FloorSceneBuilder.SceneName(f)) return f;
            return 0;
        }

        public static string Report(List<Hit> hits, int max)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var h in hits.Take(max))
                sb.AppendLine((h.Bad ? "* " : "  ") + h.back + "b/" + h.front + "f v" + h.views + " " + h.mesh.name + " | " + PathOf(h.renderer.transform)
                              + " | " + AssetDatabase.GetAssetPath(h.mesh) + " | best " + h.bestBack + " @" + h.bestPos.ToString("F1") + " " + (h.bestRot * Vector3.forward).ToString("F0"));
            return sb.ToString();
        }

        public static string PathOf(Transform t)
        {
            string p = t.name;
            for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
            return p;
        }

        // ───────────────────────── 1) 찾기 ─────────────────────────

        // 물체 번호와 눈에서의 거리를 색으로 그리는 셰이더. 0번 패스 = 앞면, 1번 패스 = 뒷면.
        // 좌우가 뒤집힌 물체(음수 크기)는 _CullA/_CullB를 바꾼 재질로 그린다.
        const string ProbeShaderSource =
@"Shader ""Hidden/VL_BackfaceProbe"" {
Properties { _IdF (""Id"", Float) = 0 _CullA (""CullA"", Float) = 2 _CullB (""CullB"", Float) = 1 }
CGINCLUDE
#include ""UnityCG.cginc""
float _IdF;
struct v2f { float4 pos : SV_POSITION; float depth : TEXCOORD0; };
v2f vert(float4 v:POSITION) { v2f o; o.pos = UnityObjectToClipPos(v); o.depth = -UnityObjectToViewPos(v).z; return o; }
float4 frag(v2f i):SV_Target { return float4(_IdF, i.depth, 0, 1); }
ENDCG
SubShader {
Pass { Cull [_CullA] ZWrite On ZTest LEqual
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
ENDCG }
Pass { Cull [_CullB] ZWrite On ZTest LEqual
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
ENDCG } } }";

        /// <summary>뒷면 바로 뒤(이 거리 안)에 다른 앞면이 있으면 게임에서도 그 면이 보여 어색하지 않음 → 구멍으로 안 셈</summary>
        const float Gap = 0.6f;

        /// <summary>검사에 쓰는 렌더러·재질·그림판 묶음</summary>
        class Probe : System.IDisposable
        {
            public readonly List<MeshRenderer> rs = new List<MeshRenderer>();
            public readonly List<Mesh> meshes = new List<Mesh>();
            public readonly List<int> group = new List<int>();   // 0 보통, 1 외부 선체, 2 격납고, 3 조종실
            public MaterialPropertyBlock[] blocks;
            public bool[][] forced;                               // 이미 양면으로 그리는 재질 (뒷면도 앞면으로 침)
            public Material[] drawMat;
            public ShipHullVisibility hull;
            readonly Shader shader; readonly Material mat, matFlip;
            readonly RenderTexture rt; readonly Texture2D tex; readonly int res;
            readonly CommandBuffer cb = new CommandBuffer();
            public float[] frontId, frontDepth, backId, backDepth;

            public Probe(int res)
            {
                this.res = res;
                shader = ShaderUtil.CreateShaderAsset(ProbeShaderSource, true);
                mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                matFlip = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetFloat("_CullA", (float)CullMode.Back); mat.SetFloat("_CullB", (float)CullMode.Front);
                matFlip.SetFloat("_CullA", (float)CullMode.Front); matFlip.SetFloat("_CullB", (float)CullMode.Back);
                rt = new RenderTexture(res, res, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { hideFlags = HideFlags.HideAndDontSave };
                rt.Create();
                tex = new Texture2D(res, res, TextureFormat.RGBAFloat, false, true) { hideFlags = HideFlags.HideAndDontSave };
                frontId = new float[res * res]; frontDepth = new float[res * res]; backId = new float[res * res]; backDepth = new float[res * res];
                hull = Object.FindFirstObjectByType<ShipHullVisibility>();
                Collect();
            }

            void Collect()
            {
                // 켜져 있는 것, LOD는 가장 가까운 단계만, 대원·몬스터 제외
                var lodOther = new HashSet<Renderer>(); var lod0 = new HashSet<Renderer>();
                foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var lods = g.GetLODs();
                    for (int i = 0; i < lods.Length; i++)
                        foreach (var r in lods[i].renderers) if (r != null) (i == 0 ? lod0 : lodOther).Add(r);
                }
                var hangarR = new HashSet<Renderer>(); var cockpitR = new HashSet<Renderer>();
                if (hull != null)
                {
                    if (hull.hangarToggles != null) foreach (var g in hull.hangarToggles) if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>(true)) hangarR.Add(r);
                    if (hull.hangarPropRenderers != null) foreach (var r in hull.hangarPropRenderers) if (r != null) hangarR.Add(r);
                    if (hull.cockpitToggles != null) foreach (var g in hull.cockpitToggles) if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>(true)) cockpitR.Add(r);
                    if (hull.cockpitPropRenderers != null) foreach (var r in hull.cockpitPropRenderers) if (r != null) cockpitR.Add(r);
                }
                foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!mr.enabled || mr.forceRenderingOff || mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                    if (lodOther.Contains(mr) && !lod0.Contains(mr)) continue;
                    if (mr.GetComponentInParent<VoidLast.Player.FpsHealth>(true) != null || mr.GetComponentInParent<VoidLast.Monster.MonsterHealth>(true) != null) continue;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    int grp = 0;
                    if (hull != null && hull.exterior != null && mr.transform.IsChildOf(hull.exterior.transform)) grp = 1;
                    else if (hangarR.Contains(mr)) grp = 2;
                    else if (cockpitR.Contains(mr)) grp = 3;
                    rs.Add(mr); meshes.Add(mf.sharedMesh); group.Add(grp);
                }
                blocks = new MaterialPropertyBlock[rs.Count];
                forced = new bool[rs.Count][];
                drawMat = new Material[rs.Count];
                for (int r = 0; r < rs.Count; r++)
                {
                    blocks[r] = new MaterialPropertyBlock();
                    blocks[r].SetFloat("_IdF", r + 1);
                    drawMat[r] = rs[r].localToWorldMatrix.determinant < 0f ? matFlip : mat;
                    var mats = rs[r].sharedMaterials;
                    forced[r] = new bool[meshes[r].subMeshCount];
                    for (int s = 0; s < forced[r].Length; s++) forced[r][s] = IsTwoSidedMaterial(s < mats.Length ? mats[s] : null);
                }
            }

            /// <summary>이 자리 근처(Range 안)에서 그려지는 렌더러 번호</summary>
            public List<int> Near(Vector3 p)
            {
                Visible(hull, p, out bool extOn, out bool hangarOn, out bool cockpitOn);
                var near = new List<int>();
                for (int r = 0; r < rs.Count; r++)
                {
                    int g = group[r];
                    if ((g == 1 && !extOn) || (g == 2 && !hangarOn) || (g == 3 && !cockpitOn)) continue;
                    if (rs[r].bounds.SqrDistance(p) > Range * Range) continue;
                    near.Add(r);
                }
                return near;
            }

            /// <summary>한 방향을 두 번 그림: 앞면만(이미 양면인 재질은 뒷면도) → frontId/Depth, 고칠 대상 뒷면만 → backId/Depth</summary>
            public void Render(Vector3 p, Quaternion q, List<int> near)
            {
                var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(p, q, Vector3.one).inverse;
                var proj = Matrix4x4.Perspective(90f, 1f, 0.05f, Range + 10f);
                for (int k = 0; k < 2; k++)
                {
                    cb.Clear();
                    cb.SetRenderTarget(rt);
                    cb.ClearRenderTarget(true, true, new Color(0, 0, 0, 0));
                    cb.SetViewProjectionMatrices(view, proj);
                    foreach (int r in near)
                        for (int s = 0; s < forced[r].Length; s++)
                        {
                            if (k == 0)
                            {
                                cb.DrawMesh(meshes[r], rs[r].localToWorldMatrix, drawMat[r], s, 0, blocks[r]);
                                if (forced[r][s]) cb.DrawMesh(meshes[r], rs[r].localToWorldMatrix, drawMat[r], s, 1, blocks[r]);
                            }
                            else if (!forced[r][s]) cb.DrawMesh(meshes[r], rs[r].localToWorldMatrix, drawMat[r], s, 1, blocks[r]);
                        }
                    Graphics.ExecuteCommandBuffer(cb);
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
                    RenderTexture.active = null;
                    var px = tex.GetRawTextureData<Color>();
                    var id = k == 0 ? frontId : backId; var d = k == 0 ? frontDepth : backDepth;
                    for (int i = 0; i < id.Length; i++) { id[i] = px[i].r; d[i] = px[i].g; }
                }
            }

            /// <summary>i번 칸이 '뚫려 보이는 뒷면'이면 그 렌더러 번호, 아니면 -1</summary>
            public int HoleAt(int i)
            {
                int b = Mathf.RoundToInt(backId[i]);
                if (b <= 0) return -1;
                int f = Mathf.RoundToInt(frontId[i]);
                if (f > 0 && frontDepth[i] - backDepth[i] <= Gap) return -1;
                return b - 1;
            }

            public void Dispose()
            {
                cb.Release();
                RenderTexture.active = null;
                rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
                Object.DestroyImmediate(mat); Object.DestroyImmediate(matFlip); Object.DestroyImmediate(shader, true);
            }
        }

        static readonly Quaternion[] Dirs = {
            Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back),
            Quaternion.LookRotation(Vector3.left), Quaternion.LookRotation(Vector3.right),
            Quaternion.LookRotation(Vector3.up, Vector3.back), Quaternion.LookRotation(Vector3.down, Vector3.forward) };

        /// <summary>열린 층 씬에서 '뚫려 보이는 뒷면'이 있는 렌더러를 찾는다 (뚫린 칸 수가 많은 순)</summary>
        public static List<Hit> Scan(int floor, int pointCount, out string info)
        {
            var hits = new Dictionary<int, Hit>();
            int pointsUsed;
            using (var probe = new Probe(Res))
            {
                var pts = SamplePoints(floor, probe.hull, pointCount);
                pointsUsed = pts.Count;
                var here = new Dictionary<int, int>();
                try
                {
                    for (int pi = 0; pi < pts.Count; pi++)
                    {
                        var p = pts[pi];
                        if (pi % 20 == 0) EditorUtility.DisplayProgressBar("One-sided scan", "floor " + floor + " point " + pi + "/" + pts.Count, pi / (float)pts.Count);
                        var near = probe.Near(p);
                        foreach (var q in Dirs)
                        {
                            probe.Render(p, q, near);
                            here.Clear();
                            for (int i = 0; i < probe.backId.Length; i++)
                            {
                                int r = probe.HoleAt(i);
                                if (r < 0) continue;
                                here.TryGetValue(r, out int n); here[r] = n + 1;
                            }
                            foreach (var kv in here)
                            {
                                if (!hits.TryGetValue(kv.Key, out var h)) hits[kv.Key] = h = new Hit { renderer = probe.rs[kv.Key], mesh = probe.meshes[kv.Key], exterior = probe.group[kv.Key] == 1 };
                                h.back += kv.Value; h.views++;
                                if (kv.Value > h.bestBack) { h.bestBack = kv.Value; h.bestPos = p; h.bestRot = q; }
                            }
                        }
                    }
                }
                finally { EditorUtility.ClearProgressBar(); }
                info = "renderers " + probe.rs.Count;
            }
            var list = hits.Values.OrderByDescending(h => h.back).ToList();
            info += ", points " + pointsUsed + ", holes seen " + list.Count + ", to fix " + list.Count(h => h.Bad);
            return list;
        }

        /// <summary>확인용: 한 자리에서 본 화면을 그림으로 저장 (뚫려 보이는 뒷면 = 빨강, 바로 뒤에 다른 면이 있는 뒷면 = 주황, 앞면 = 물체마다 다른 회색). 90° 시야</summary>
        public static string DebugView(Vector3 pos, Quaternion rot, string pngPath, int res = 512)
        {
            var count = new Dictionary<int, int>();
            List<MeshRenderer> rs;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
            using (var probe = new Probe(res))
            {
                rs = probe.rs;
                probe.Render(pos, rot, probe.Near(pos));
                var px = new Color32[res * res];
                for (int i = 0; i < px.Length; i++)
                {
                    int hole = probe.HoleAt(i);
                    int f = Mathf.RoundToInt(probe.frontId[i]), b = Mathf.RoundToInt(probe.backId[i]);
                    bool backNearer = b > 0 && (f == 0 || probe.backDepth[i] < probe.frontDepth[i]);
                    if (hole >= 0) { px[i] = new Color32(255, 0, 0, 255); count.TryGetValue(hole, out int n); count[hole] = n + 1; }
                    else if (backNearer) px[i] = new Color32(255, 160, 0, 255);
                    else if (f == 0) px[i] = new Color32(0, 0, 40, 255);
                    else { byte g = (byte)(60 + (f * 97) % 160); px[i] = new Color32(g, g, g, 255); }
                }
                tex.SetPixels32(px); tex.Apply();
            }
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return string.Join("\n", count.OrderByDescending(k => k.Value).Take(8).Select(k => k.Value + " " + PathOf(rs[k.Key].transform)));
        }

        /// <summary>ShipHullVisibility와 같은 규칙으로, 이 자리에서 외부 선체·격납고·조종실이 그려지는지</summary>
        static void Visible(ShipHullVisibility hull, Vector3 p, out bool ext, out bool hangar, out bool cockpit)
        {
            ext = hangar = cockpit = true;
            if (hull == null) return;
            bool inHangar = hull.hangarBounds.Contains(p);
            bool inCockpit = !inHangar && hull.cockpitBounds.size.sqrMagnitude > 0f && hull.cockpitBounds.Contains(p);
            bool inTunnel = !inHangar && !inCockpit && hull.tunnelBounds.size.sqrMagnitude > 0f && hull.tunnelBounds.Contains(p);
            bool inInterior = !inHangar && !inCockpit && !inTunnel && hull.interiorBounds.Contains(p);
            ext = !inInterior && !inTunnel;
            hangar = !inCockpit && !inTunnel && (!inInterior || p.y < hull.hangarVisibleMaxY);
            cockpit = inCockpit || inTunnel || (!inInterior && !inHangar) || (p.y > hull.cockpitVisibleY.x && p.y < hull.cockpitVisibleY.y);
        }

        /// <summary>눈 위치: 이 층의 시작 지점(1인 테스트 대원·도착 지점)에서 NavMesh로 걸어갈 수 있는 곳만 (천장 위·막힌 섬 제외)</summary>
        static List<Vector3> SamplePoints(int floor, ShipHullVisibility hull, int count)
        {
            var tri = NavMesh.CalculateTriangulation();
            float y0 = (floor - 1) * 8f;
            var starts = StartPoints();
            var path = new NavMeshPath();
            var reach = new Dictionary<int, bool>();
            var cands = new List<int>(); var acc = new List<float>(); float total = 0f;
            for (int i = 0; i + 2 < tri.indices.Length; i += 3)
            {
                Vector3 a = tri.vertices[tri.indices[i]], b = tri.vertices[tri.indices[i + 1]], c = tri.vertices[tri.indices[i + 2]];
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                if (area <= 0f) continue;
                var m = (a + b + c) / 3f;
                // 이 층 높이만 (계단 반쯤의 투명 벽 너머 = 다른 층 계단은 실행 중에만 막혀 NavMesh로는 이어져 있음)
                if (m.y < y0 - 1f || m.y > y0 + 3f) continue;
                // 소품 밑(머리 위 1.9m 안이 막힘)은 뺀다
                if (Physics.Raycast(m + Vector3.up * 0.3f, Vector3.up, 1.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                total += area; cands.Add(i); acc.Add(total);
            }
            var pts = new List<Vector3>();
            if (cands.Count == 0 || starts.Count == 0) return pts;
            var rnd = new System.Random(1234 + floor);
            int guardLeft = count * 20;
            while (pts.Count < count && guardLeft-- > 0)
            {
                float x = (float)rnd.NextDouble() * total;
                int lo = 0, hi = acc.Count - 1;
                while (lo < hi) { int mid = (lo + hi) / 2; if (acc[mid] < x) lo = mid + 1; else hi = mid; }
                int i = cands[lo];
                Vector3 a = tri.vertices[tri.indices[i]], b = tri.vertices[tri.indices[i + 1]], c = tri.vertices[tri.indices[i + 2]];
                if (!reach.TryGetValue(i, out bool ok))
                {
                    var m = (a + b + c) / 3f;
                    ok = false;
                    foreach (var s in starts)
                        if (NavMesh.CalculatePath(s, m, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete) { ok = true; break; }
                    reach[i] = ok;
                }
                if (!ok) continue;
                float u = (float)rnd.NextDouble(), v = (float)rnd.NextDouble();
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                float eye = (pts.Count % 3 == 2) ? 0.95f : 1.6f;   // 셋에 하나는 앉은 눈높이
                var p = a + (b - a) * u + (c - a) * v + Vector3.up * eye;
                if (Physics.CheckSphere(p, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;   // 눈이 물체 속
                pts.Add(p);
            }
            return pts;
        }

        /// <summary>대원이 서 있는 곳: 1인 테스트 대원, 층 이동 도착 지점, 시작 지점 (NavMesh 위로 맞춤)</summary>
        static List<Vector3> StartPoints()
        {
            var list = new List<Vector3>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string n = t.name;
                if (n != "VOID_LAST_FPS" && !n.StartsWith("Arrival_") && !(t.parent != null && t.parent.name == "Player Spawns")) continue;
                if (NavMesh.SamplePosition(t.position, out var hit, 3f, NavMesh.AllAreas)) list.Add(hit.position);
            }
            return list;
        }


        static readonly Dictionary<Shader, bool> s_shaderTwoSided = new Dictionary<Shader, bool>();

        /// <summary>재질이 이미 양면으로 그리는지 (Cull Off / Render Face Both)</summary>
        static bool IsTwoSidedMaterial(Material m)
        {
            if (m == null) return false;
            if (m.HasProperty("_Cull")) return m.GetFloat("_Cull") < 0.5f;
            if (m.HasProperty("_CullMode")) return m.GetFloat("_CullMode") < 0.5f;
            if (s_shaderTwoSided.TryGetValue(m.shader, out bool two)) return two;
            two = false;
            string path = AssetDatabase.GetAssetPath(m.shader);
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                string text = File.ReadAllText(path);
                if (path.EndsWith(".shadergraph")) two = text.Contains("\"m_RenderFace\": 0") || text.Contains("\"m_TwoSided\": true");
                else two = System.Text.RegularExpressions.Regex.IsMatch(text, @"Cull\s+Off", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            s_shaderTwoSided[m.shader] = two;
            return two;
        }

        // ───────────────────────── 2) 지우기 ─────────────────────────

        /// <summary>지운 물체 기록 (원본 씬에서 같은 물체를 찾는 데 씀): 메시 이름 + 위치</summary>
        public class Removed { public string mesh; public Vector3 pos; public string path; }
        public static readonly List<Removed> RemovedLog = new List<Removed>();

        /// <summary>층 벽을 합친 메시(Baked)·계단실 조각은 지우면 벽에 큰 구멍이 나므로 손대지 않음</summary>
        public static bool IsStructural(Mesh m)
        {
            string p = m != null ? AssetDatabase.GetAssetPath(m) : "";
            return p.Contains("/Stage2_Ship/Baked/") || p.Contains("/FloorStairwell/");
        }

        /// <summary>지울 물체: LOD 묶음이면 묶음 전체, 그 물체만 든 프리팹이면 프리팹째</summary>
        public static GameObject DeleteRoot(Renderer r)
        {
            GameObject go = r.gameObject;
            var lg = r.GetComponentInParent<LODGroup>();
            if (lg != null) go = lg.gameObject;
            var pr = PrefabUtility.GetNearestPrefabInstanceRoot(go);
            if (pr != null && pr != go && pr.transform.IsChildOf(go.transform) == false)
            {
                bool only = pr.GetComponentsInChildren<Renderer>(true).All(x => x.transform.IsChildOf(go.transform));
                if (only) go = pr;
            }
            return go;
        }

        /// <summary>읽기 막힌 메시 파일도 잠깐 열어 양면으로 고친다</summary>
        static bool DoubleWall(Mesh m)
        {
            var so = new SerializedObject(m);
            var rd = so.FindProperty("m_IsReadable");
            bool was = rd != null && rd.boolValue;
            if (rd != null && !was) { rd.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
            bool done = PropCollisionFix.MakeTwoSided(m);
            if (rd != null && !was) { so.Update(); rd.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(m);
            return done;
        }

        /// <summary>찾은 것 중 뚫려 보이는 물체(Bad)를 지운다. 결과 요약을 돌려준다</summary>
        public static string Fix(List<Hit> hits)
        {
            int deleted = 0, kept = 0;
            var names = new List<string>();
            var gone = new HashSet<GameObject>();
            foreach (var h in hits)
            {
                if (!h.Bad || h.renderer == null) continue;
                if (IsStructural(h.mesh))
                {
                    // 층 벽 전체를 합친 메시 → 지우면 벽이 통째로 없어지므로 이 메시 파일만 양면으로 (복사본 없음)
                    if (DoubleWall(h.mesh)) { AssetDatabase.SaveAssets(); kept++; names.Add("two-sided (wall) " + h.mesh.name); }
                    continue;
                }
                var go = DeleteRoot(h.renderer);
                if (go == null || !gone.Add(go)) continue;
                RemovedLog.Add(new Removed { mesh = h.mesh.name, pos = h.renderer.transform.position, path = PathOf(go.transform) });
                names.Add(PathOf(go.transform));
                Undo.DestroyObjectImmediate(go);
                deleted++;
            }
            return "deleted " + deleted + ", two-sided walls " + kept + (names.Count > 0 ? "\n  " + string.Join("\n  ", names) : "");
        }

        /// <summary>RemovedLog의 물체를 열린 씬(원본 씬)에서 찾아 지운다 (같은 메시 이름, 0.05m 안)</summary>
        public static string RemoveLoggedInOpenScene()
        {
            int n = 0;
            var scene = EditorSceneManager.GetActiveScene();
            var all = new List<MeshFilter>();
            foreach (var root in scene.GetRootGameObjects()) all.AddRange(root.GetComponentsInChildren<MeshFilter>(true));
            var names = new List<string>();
            foreach (var rm in RemovedLog)
            {
                foreach (var mf in all)
                {
                    if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != rm.mesh) continue;
                    if ((mf.transform.position - rm.pos).sqrMagnitude > 0.0025f) continue;
                    var r = mf.GetComponent<Renderer>();
                    if (r == null) continue;
                    var go = DeleteRoot(r);
                    names.Add(PathOf(go.transform));
                    Undo.DestroyObjectImmediate(go);
                    n++;
                    break;
                }
            }
            if (n > 0) EditorSceneManager.MarkSceneDirty(scene);
            return "deleted " + n + "/" + RemovedLog.Count + (names.Count > 0 ? "\n  " + string.Join("\n  ", names) : "");
        }
    }
}
#endif
