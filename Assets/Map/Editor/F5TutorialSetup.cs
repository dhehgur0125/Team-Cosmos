/* [ 코드 설명 ] 5층 "배우는 층"(개편 10단계) 배치 메뉴입니다.
   메뉴: Tools/VOID LAST/Multiplayer/6g Build F5 Tutorial — 메뉴 9(층 씬 다시 나누기)도 5층에 자동 실행.
     - 5층 씬에 남은 몬스터를 지움 (5층에는 몬스터가 나오지 않음. 실행 중에도 Floor5Intro가 한 번 더 지움)
     - 숨는 캐비닛 (HideCabinetSetup과 같은 규칙) → 복도에서 처음 캐비닛 앞을 지나면 혼잣말 자막
     - 몬스터 정보 종이 4장 (연구원 메모, 방마다 1장, 책상·상자 위). 프리팹은 처음 실행 때 만든다:
       Assets/Map/Props/MonsterNote/VOID_LAST_MonsterNote.prefab (클립보드 + 종이 + 집게 + 은은한 빛, 읽기 판정용 트리거 상자)
   "F5 Tutorial" 묶음을 (다시) 만든다. 같은 씬이면 다시 돌려도 같은 자리. */
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VoidLast.Monster;
using Object = UnityEngine.Object;

namespace VoidLast.MapTools
{
    public static class F5TutorialSetup
    {
        public const string RootName = "F5 Tutorial";
        const string Dir = "Assets/Map/Props/MonsterNote";
        const string PrefabPath = Dir + "/VOID_LAST_MonsterNote.prefab";
        const string TexturePath = Dir + "/T_MonsterNote_Paper.png";
        const float FloorY = 32f;

        // 종이 자리: 시작 방(북서 침실)에서 B 계단(동쪽)으로 가는 길의 방마다 하나. (번호, 방, x, z, 놓는 각도)
        static readonly (int index, string room, float x, float z, float yaw)[] Spots =
        {
            (0, "공동 생활실 · 탁자",        -22.05f, -35.75f,  8f),   // 촉수형
            (1, "공용 식당 · 탁자",          -11.95f,  2.0f,  -8f),   // 눈 없는 대형
            (2, "승무원 로비 · 책상",          27.2f, -19.75f, 95f),   // 개구리형
            (3, "생활 물자 보관실 · 상자 위",  33.2f,  30.8f, -10f),   // 눈 있는 대형
        };

        [MenuItem("Tools/VOID LAST/Multiplayer/6g Build F5 Tutorial")]
        public static void BuildMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[F5TutorialSetup] play 중에는 실행할 수 없음"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(5), OpenSceneMode.Single);
            // 메뉴 9에서는 파밍 아이템을 먼저 놓으므로 여기서만 다시 놓는다 (보급실 배터리가 첫 번째가 되게)
            string farming = FarmingItemsSetup.BuildInOpenScene(5);
            string s = BuildInOpenScene() + " | " + farming;
            StairDoorSetup.SaveWithNetworkHashes(scene);
            Debug.Log("[F5TutorialSetup] " + scene.name + ": " + s);
        }

        /// <summary>지금 열려 있는 5층 씬에 배우는 층 물건을 (다시) 놓는다. 저장은 하지 않음</summary>
        public static string BuildInOpenScene()
        {
            // 1) 몬스터 지우기
            int monsters = 0;
            foreach (var m in Object.FindObjectsByType<MonsterHealth>(FindObjectsInactive.Include))
            {
                if (m == null) continue;
                Object.DestroyImmediate(m.gameObject);
                monsters++;
            }

            // 2) 캐비닛 (종이보다 먼저: 캐비닛 규칙은 아이템 자리만 피함)
            string cabinets = HideCabinetSetup.BuildInOpenScene(5);

            // 3) 몬스터 정보 종이
            var prefab = EnsurePrefab();
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            Physics.SyncTransforms();
            var root = new GameObject(RootName);
            int placed = 0;
            foreach (var s in Spots)
            {
                if (!Physics.Raycast(new Vector3(s.x, FloorY + 2.4f, s.z), Vector3.down, out var hit, 3.2f, ~0, QueryTriggerInteraction.Ignore))
                {
                    Debug.LogWarning("[F5TutorialSetup] " + s.room + ": 놓을 면을 찾지 못함");
                    continue;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                go.name = "Monster Note " + (s.index + 1) + " (" + MonsterNotes.All[s.index].monster + ")";
                go.transform.SetPositionAndRotation(hit.point + Vector3.up * 0.002f, Quaternion.Euler(0f, s.yaw, 0f));
                go.GetComponent<MonsterNotePaper>().index = s.index;
                placed++;
            }
            int fills = AddStartRoomFill();
            return "몬스터 " + monsters + "마리 지움, 캐비닛: " + cabinets + ", 정보 종이 " + placed + "장, 시작 방 천장 보조 조명 " + fills + "개";
        }

        // ------------------------------------------------------------------ 시작 방 천장 보조 조명
        public const string FillRootName = "F5 Start Room Ceiling Fill";

        /// <summary>
        /// 시작 방(승무원 침실, x −58~−42 · z −38~−18)의 천장 등은 발광 무늬만 있고 실제 빛이 없어서,
        /// 어두운 방에서 하얀 줄만 허공에 떠 보였다. 천장 바로 아래에 약한 빛(그림자 없음)을 두어 등 둘레가 희미하게 보이게 한다.
        /// </summary>
        public static int AddStartRoomFill()
        {
            var old = GameObject.Find(FillRootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(FillRootName);
            int n = 0;
            foreach (float z in new[] { -34f, -28f, -22f })
                foreach (float x in new[] { -54f, -46f })
                {
                    var go = new GameObject("Ceiling Fill " + (++n));
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = new Vector3(x, FloorY + 3.55f, z);
                    var light = go.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.range = 4.5f;
                    light.intensity = 0.35f;
                    light.color = new Color(0.78f, 0.86f, 1f);
                    light.shadows = LightShadows.None;
                    light.lightmapBakeType = LightmapBakeType.Realtime;
                }
            return n;
        }

        // ------------------------------------------------------------------ 종이 프리팹
        static GameObject EnsurePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            Directory.CreateDirectory(Dir);

            var tex = EnsureTexture();
            var board = MakeMaterial("M_MonsterNote_Board", new Color(0.16f, 0.17f, 0.19f), 0.35f, 0.25f, null, Color.black);
            var paper = MakeMaterial("M_MonsterNote_Paper", Color.white, 0f, 0.15f, tex, new Color(0.10f, 0.10f, 0.09f));
            var clip = MakeMaterial("M_MonsterNote_Clip", new Color(0.62f, 0.64f, 0.66f), 0.9f, 0.6f, null, Color.black);

            var root = new GameObject("VOID_LAST_MonsterNote");
            root.AddComponent<MonsterNotePaper>();
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.06f, 0f);
            trigger.size = new Vector3(0.42f, 0.16f, 0.52f);   // 종이보다 넉넉하게: 조준하기 쉽게

            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            Cube(model, "Board", board, new Vector3(0f, 0.006f, 0f), new Vector3(0.25f, 0.012f, 0.34f));
            Cube(model, "Paper", paper, new Vector3(0f, 0.0135f, -0.008f), new Vector3(0.215f, 0.002f, 0.29f));
            Cube(model, "Clip", clip, new Vector3(0f, 0.02f, 0.155f), new Vector3(0.09f, 0.014f, 0.035f));
            Cube(model, "Clip Lever", clip, new Vector3(0f, 0.03f, 0.165f), new Vector3(0.05f, 0.006f, 0.02f));

            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.32f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 1.3f;
            light.intensity = 0.7f;
            light.color = new Color(1f, 0.86f, 0.62f);   // 오래된 종이 위 따뜻한 빛
            light.shadows = LightShadows.None;
            root.GetComponent<MonsterNotePaper>().glow = light;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void Cube(Transform parent, string name, Material mat, Vector3 pos, Vector3 size)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = name;
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(parent, false);
            c.transform.localPosition = pos;
            c.transform.localScale = size;
            var r = c.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Material MakeMaterial(string name, Color color, float metal, float smooth, Texture2D tex, Color emission)
        {
            string path = Dir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_Smoothness", smooth);
            if (tex != null) { mat.SetTexture("_BaseMap", tex); mat.SetTexture("_EmissionMap", tex); }
            if (emission.maxColorComponent > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                mat.SetColor("_EmissionColor", emission);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>줄 친 종이 + 손글씨처럼 보이는 줄 + 빨간 도장 (코드로 그림)</summary>
        static Texture2D EnsureTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (existing != null) return existing;
            const int W = 256, H = 352;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var px = new Color[W * H];
            var rng = new System.Random(7);
            var paper = new Color(0.86f, 0.84f, 0.77f);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float n = (float)rng.NextDouble() * 0.035f;
                    // 가장자리 누렇게
                    float edge = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y)) / 22f;
                    float age = Mathf.Lerp(0.88f, 1f, Mathf.Clamp01(edge));
                    px[y * W + x] = new Color((paper.r - n) * age, (paper.g - n) * age, (paper.b - n) * age * 0.97f);
                }
            // 줄
            for (int y = 30; y < H - 40; y += 14)
                for (int x = 14; x < W - 14; x++) px[y * W + x] = Color.Lerp(px[y * W + x], new Color(0.45f, 0.58f, 0.72f), 0.45f);
            // 왼쪽 여백 빨간 선
            for (int y = 0; y < H; y++) px[y * W + 30] = Color.Lerp(px[y * W + 30], new Color(0.75f, 0.3f, 0.28f), 0.55f);
            // 손글씨 (줄마다 길이가 다른 흐릿한 잉크 획)
            var ink = new Color(0.16f, 0.17f, 0.24f);
            int lines = 0;
            for (int y = H - 54; y > 40; y -= 14)
            {
                int start = 38 + rng.Next(0, 6);
                int len = lines == 0 ? 120 : 90 + rng.Next(0, 120);
                lines++;
                if (rng.NextDouble() < 0.12) continue;   // 빈 줄
                for (int x = start; x < Mathf.Min(W - 18, start + len); x++)
                {
                    if (rng.NextDouble() < 0.08) { x += 3 + rng.Next(0, 4); continue; }   // 낱말 사이
                    int yy = y + 3 + (int)(Mathf.Sin(x * 0.9f + lines) * 2.2f + (float)rng.NextDouble() * 2f);
                    for (int k = 0; k < 2; k++)
                    {
                        int i = Mathf.Clamp(yy + k, 0, H - 1) * W + x;
                        px[i] = Color.Lerp(px[i], ink, 0.75f);
                    }
                }
            }
            // 도장 (오른쪽 위, 빨간 네모)
            var stamp = new Color(0.66f, 0.15f, 0.12f);
            for (int y = H - 44; y < H - 14; y++)
                for (int x = W - 84; x < W - 20; x++)
                {
                    bool border = y < H - 41 || y > H - 18 || x < W - 81 || x > W - 23;
                    bool mid = Mathf.Abs(y - (H - 29)) < 2 && x > W - 74 && x < W - 30;
                    if ((border || mid) && rng.NextDouble() > 0.2) px[y * W + x] = Color.Lerp(px[y * W + x], stamp, 0.8f);
                }
            t.SetPixels(px);
            t.Apply();
            File.WriteAllBytes(TexturePath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(TexturePath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            imp.maxTextureSize = 512;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }
    }
}
#endif
