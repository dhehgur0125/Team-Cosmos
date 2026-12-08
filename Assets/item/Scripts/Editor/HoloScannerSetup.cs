/* [ 코드 설명 ] 스캐너 아이템을 "손바닥 홀로그램 원반"으로 바꾸는 에디터 메뉴입니다 (12-08).
   - 본체: SF 원반 모델(TirgamesAssets ScifiMine01, 흰 패널 + 청록 발광)을 손바닥 크기(지름 약 10.6cm)로 줄여 씁니다.
   - 홀로그램: 렌즈 빛기둥, 층 지도 원반, 탐지 부채꼴, 고리 두 개. 텍스처·메시·머티리얼은 이 메뉴가 코드로 그려 Assets/item/HoloScanner에 저장합니다
     (실행 중에 셰이더를 찾지 않도록 머티리얼을 에셋으로 두고 프리팹이 참조합니다).
   - Resources/FarmingItems/Scanner 프리팹의 ScannerModel 자식을 새 모델로 바꾸고(바닥 줍기 모델과 손에 든 모델이 같은 것), 충돌 상자와 핫바 아이콘도 다시 만듭니다.
   여러 번 실행해도 같은 결과가 됩니다. */
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoidLast.Items.Editor
{
    public static class HoloScannerSetup
    {
        const string Folder = "Assets/item/HoloScanner";
        const string PickupPath = "Assets/Resources/FarmingItems/Scanner.prefab";
        const string IconPath = "Assets/Resources/FarmingItems/Icons/Scanner.png";
        const string BodyFbx = "Assets/TirgamesAssets/SciFiWorld/Shared/Weapons/Models/ScifiMine01.FBX";
        const string BodyMaterial = "Assets/TirgamesAssets/SciFiWorld/Shared/Weapons/Models/Materials/ScifiMine01A.mat";
        public const float BodyScale = 0.28f;                 // 원본 지름 0.38m → 10.6cm, 높이 2.8cm
        public const float BodyTop = 0.1f * BodyScale;        // 렌즈 윗면 높이

        [MenuItem("VOID LAST/Items/Build Holo Scanner (palm hologram)")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Exit Play Mode first.");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/item", "HoloScanner");

            var mapTex = SaveTexture("Holo_Map", MapTexture(512));
            var beamTex = SaveTexture("Holo_Beam", BeamTexture(64, 256));
            var ringTex = SaveTexture("Holo_Ring", RingTexture(256, 0.44f, 0.035f, 0f));
            var innerTex = SaveTexture("Holo_InnerRing", RingTexture(256, 0.40f, 0.02f, 24f));
            var sweepTex = SaveTexture("Holo_Sweep", SweepTexture(256));
            var glowTex = SaveTexture("Holo_Glow", GlowTexture(64));

            var quad = SaveMesh("Holo_Quad", QuadMesh());
            var cone = SaveMesh("Holo_Beam", ConeMesh(32, 0.011f, 0.056f));

            var mapMat = SaveMaterial("Holo_Map", mapTex);
            var beamMat = SaveMaterial("Holo_Beam", beamTex);
            var ringMat = SaveMaterial("Holo_Ring", ringTex);
            var innerMat = SaveMaterial("Holo_InnerRing", innerTex);
            var sweepMat = SaveMaterial("Holo_Sweep", sweepTex);
            var glowMat = SaveMaterial("Holo_Glow", glowTex);

            var root = PrefabUtility.LoadPrefabContents(PickupPath);
            try
            {
                var old = root.transform.Find("ScannerModel");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var model = new GameObject("ScannerModel").transform;
                model.SetParent(root.transform, false);

                var body = new GameObject("Body").transform; body.SetParent(model, false);
                body.localScale = Vector3.one * BodyScale;
                body.gameObject.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(BodyFbx);
                body.gameObject.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterial);

                var holo = new GameObject("Hologram").transform; holo.SetParent(model, false);
                holo.localPosition = new Vector3(0, BodyTop, 0);
                var lens = Part("Lens", holo, quad, glowMat, new Vector3(0, 0.0008f, 0), 0.034f);
                var beam = Part("Beam", holo, cone, beamMat, Vector3.zero, 1f); beam.transform.localScale = new Vector3(1, 0.075f, 1);
                var inner = Part("InnerRing", holo, quad, innerMat, new Vector3(0, 0.04f, 0), 0.08f);
                var disc = Part("MapDisc", holo, quad, mapMat, new Vector3(0, 0.075f, 0), 0.12f);
                var sweep = Part("Sweep", holo, quad, sweepMat, new Vector3(0, 0.0755f, 0), 0.12f);
                var ring = Part("Ring", holo, quad, ringMat, new Vector3(0, 0.075f, 0), 0.134f);

                var fx = holo.gameObject.AddComponent<HoloScannerFx>();
                var fields = new SerializedObject(fx);
                fields.FindProperty("beam").objectReferenceValue = beam;
                fields.FindProperty("mapDisc").objectReferenceValue = disc;
                fields.FindProperty("sweep").objectReferenceValue = sweep;
                fields.FindProperty("ring").objectReferenceValue = ring;
                fields.FindProperty("innerRing").objectReferenceValue = inner;
                fields.FindProperty("lens").objectReferenceValue = lens;
                fields.ApplyModifiedPropertiesWithoutUndo();

                // 줍기 충돌 상자: 원반 본체만
                var box = root.GetComponent<BoxCollider>();
                if (box != null) { box.center = new Vector3(0, BodyTop * 0.5f, 0); box.size = new Vector3(0.108f, BodyTop, 0.108f); }
                PrefabUtility.SaveAsPrefabAsset(root, PickupPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            RenderIcon();
            AssetDatabase.SaveAssets();
            Debug.Log("Holo scanner built: " + PickupPath);
        }

        static Renderer Part(string name, Transform parent, Mesh mesh, Material material, Vector3 position, float size)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.localPosition = position; go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }

        // ------------------------------------------------------------------ 텍스처 (흰색 + 알파 = 밝기. 색은 머티리얼/연출이 입힌다)

        static Texture2D MapTexture(int n)
        {
            var px = new float[n * n];
            System.Action<float, float, float> Add = (x, y, a) => { int i = Mathf.RoundToInt(x), j = Mathf.RoundToInt(y); if (i < 0 || j < 0 || i >= n || j >= n) return; px[j * n + i] = Mathf.Max(px[j * n + i], a); };
            System.Action<float, float, float, float, float, float> Line = (x0, y0, x1, y1, a, w) =>
            {
                float len = Mathf.Max(1, Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)));
                for (int s = 0; s <= len; s++) { float x = Mathf.Lerp(x0, x1, s / len), y = Mathf.Lerp(y0, y1, s / len); for (float ox = -w; ox <= w; ox++) for (float oy = -w; oy <= w; oy++) Add(x + ox, y + oy, a * (1 - 0.35f * (Mathf.Abs(ox) + Mathf.Abs(oy)) / Mathf.Max(1, w * 2))); }
            };
            float c = n * 0.5f, R = n * 0.47f;
            // 격자
            for (int k = 1; k < 16; k++) { float g = k * n / 16f; Line(g, 0, g, n - 1, 0.13f, 0); Line(0, g, n - 1, g, 0.13f, 0); }
            // 층 평면도 (방 + 통로) — 128칸 격자 좌표
            var rand = new System.Random(8);
            float u = n / 128f;
            int[,] rooms = { { 30, 70, 52, 96 }, { 56, 74, 78, 98 }, { 82, 66, 104, 92 }, { 24, 38, 48, 62 }, { 74, 34, 100, 58 }, { 50, 22, 70, 44 }, { 40, 100, 62, 112 } };
            for (int r = 0; r < rooms.GetLength(0); r++)
            {
                float x0 = rooms[r, 0] * u, y0 = rooms[r, 1] * u, x1 = rooms[r, 2] * u, y1 = rooms[r, 3] * u;
                for (int i = (int)x0; i <= (int)x1; i++) for (int j = (int)y0; j <= (int)y1; j++) Add(i, j, 0.16f);
                Line(x0, y0, x1, y0, 0.85f, 1); Line(x1, y0, x1, y1, 0.85f, 1); Line(x1, y1, x0, y1, 0.85f, 1); Line(x0, y1, x0, y0, 0.85f, 1);
            }
            // 통로
            int[,] halls = { { 48, 50, 74, 50 }, { 52, 84, 56, 84 }, { 78, 84, 82, 84 }, { 64, 44, 64, 74 }, { 36, 62, 36, 70 }, { 90, 58, 90, 66 }, { 52, 98, 52, 100 } };
            for (int h = 0; h < halls.GetLength(0); h++) Line(halls[h, 0] * u, halls[h, 1] * u, halls[h, 2] * u, halls[h, 3] * u, 0.55f, 2);
            // 표시점 (임무·대원)
            float[,] dots = { { 40, 82, 1 }, { 92, 78, 1 }, { 60, 32, 0.8f }, { 86, 46, 0.8f }, { 66, 86, 1 } };
            for (int d = 0; d < dots.GetLength(0); d++)
            {
                float dx = dots[d, 0] * u, dy = dots[d, 1] * u, rr = 2.4f * u;
                for (int i = (int)(dx - rr * 2); i <= dx + rr * 2; i++) for (int j = (int)(dy - rr * 2); j <= dy + rr * 2; j++) { float dd = Mathf.Sqrt((i - dx) * (i - dx) + (j - dy) * (j - dy)); Add(i, j, dots[d, 2] * Mathf.Clamp01(1.4f - dd / rr)); }
                for (int a = 0; a < 64; a++) { float th = a * Mathf.PI / 32; Add(dx + Mathf.Cos(th) * rr * 2.2f, dy + Mathf.Sin(th) * rr * 2.2f, 0.6f * dots[d, 2]); }
            }
            // 동심원·십자선
            foreach (float k in new[] { 0.33f, 0.66f })
                for (int a = 0; a < 720; a++) { float th = a * Mathf.PI / 360; Add(c + Mathf.Cos(th) * R * k, c + Mathf.Sin(th) * R * k, 0.3f); }
            Line(c - R, c, c + R, c, 0.22f, 0); Line(c, c - R, c, c + R, 0.22f, 0);
            // 바깥 테두리 + 눈금
            for (int a = 0; a < 1440; a++) { float th = a * Mathf.PI / 720; for (float w = -1.5f; w <= 1.5f; w += 0.5f) Add(c + Mathf.Cos(th) * (R + w), c + Mathf.Sin(th) * (R + w), 0.95f); }
            for (int a = 0; a < 72; a++) { float th = a * Mathf.PI / 36; float l = a % 6 == 0 ? 0.06f : 0.03f; Line(c + Mathf.Cos(th) * R * (1 - l), c + Mathf.Sin(th) * R * (1 - l), c + Mathf.Cos(th) * R * 0.995f, c + Mathf.Sin(th) * R * 0.995f, 0.8f, 0); }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var cols = new Color[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                float dx = i - c, dy = j - c, r = Mathf.Sqrt(dx * dx + dy * dy) / R;
                float a = r > 1.02f ? 0 : px[j * n + i];
                a *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(r));                 // 가장자리로 갈수록 살짝 흐리게
                a += r <= 1f ? 0.05f + 0.06f * r * r : 0;                       // 원판 바탕 빛
                if ((j & 3) == 0) a *= 0.8f;                                    // 홀로그램 주사선
                cols[j * n + i] = new Color(1, 1, 1, Mathf.Clamp01(a));
            }
            tex.SetPixels(cols); tex.Apply(); return tex;
        }

        static Texture2D BeamTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false); var cols = new Color[w * h];
            for (int j = 0; j < h; j++) for (int i = 0; i < w; i++)
            {
                float v = j / (h - 1f);
                float a = Mathf.Pow(1 - v, 1.6f) * 0.85f + 0.15f * Mathf.Exp(-Mathf.Pow((v - 0.97f) / 0.03f, 2));   // 아래(렌즈)가 밝고 위로 흐려짐, 맨 위 가장자리만 살짝
                a *= 0.75f + 0.25f * Mathf.Sin(v * 90f);                                                              // 위로 흐르는 결
                a *= 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(i / (float)w * Mathf.PI * 8));                                // 세로 줄무늬
                cols[j * w + i] = new Color(1, 1, 1, Mathf.Clamp01(a));
            }
            tex.SetPixels(cols); tex.Apply(); tex.wrapMode = TextureWrapMode.Clamp; return tex;
        }

        static Texture2D RingTexture(int n, float radius, float width, float dashes)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false); var cols = new Color[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                float x = i / (n - 1f) - 0.5f, y = j / (n - 1f) - 0.5f, r = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Exp(-Mathf.Pow((r - radius) / width, 2)) + 0.35f * Mathf.Exp(-Mathf.Pow((r - radius) / (width * 3), 2));
                if (dashes > 0) { float th = Mathf.Atan2(y, x); a *= Mathf.Sin(th * dashes) > -0.2f ? 1f : 0.1f; }
                cols[j * n + i] = new Color(1, 1, 1, Mathf.Clamp01(a));
            }
            tex.SetPixels(cols); tex.Apply(); return tex;
        }

        static Texture2D SweepTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false); var cols = new Color[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                float x = i / (n - 1f) - 0.5f, y = j / (n - 1f) - 0.5f, r = Mathf.Sqrt(x * x + y * y) / 0.47f;
                float th = Mathf.Repeat(Mathf.Atan2(y, x) * Mathf.Rad2Deg, 360f);       // 0° 앞날, 뒤로 70° 꼬리
                float a = th < 70f ? Mathf.Pow(1 - th / 70f, 2.2f) * 0.6f : 0;
                if (th < 1.5f) a = 1f;
                a *= r < 1f ? Mathf.Lerp(0.4f, 1f, r) : 0;
                cols[j * n + i] = new Color(1, 1, 1, Mathf.Clamp01(a));
            }
            tex.SetPixels(cols); tex.Apply(); return tex;
        }

        static Texture2D GlowTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false); var cols = new Color[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                float x = i / (n - 1f) - 0.5f, y = j / (n - 1f) - 0.5f, r = Mathf.Sqrt(x * x + y * y) * 2;
                cols[j * n + i] = new Color(1, 1, 1, Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1 - r), 2.5f)));
            }
            tex.SetPixels(cols); tex.Apply(); return tex;
        }

        static Texture2D SaveTexture(string name, Texture2D tex)
        {
            string path = Folder + "/" + name + ".png";
            // 색도 알파만큼 어둡게(미리 곱함): 더하기 섞기가 알파를 쓰든 안 쓰든 바깥이 비치지 않게
            var cols = tex.GetPixels();
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color(cols[i].a, cols[i].a, cols[i].a, cols[i].a);
            tex.SetPixels(cols); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default; importer.alphaIsTransparency = true; importer.sRGBTexture = true;
            importer.wrapMode = TextureWrapMode.Clamp; importer.mipmapEnabled = true; importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ 메시

        static Mesh QuadMesh()
        {
            var m = new Mesh { name = "Holo_Quad" };
            m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        // 아래 반지름 r0, 위 반지름 r1, 높이 1인 열린 원뿔대 (양면은 머티리얼에서 Cull Off)
        static Mesh ConeMesh(int seg, float r0, float r1)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                v.Add(new Vector3(cs * r0, 0, sn * r0)); uv.Add(new Vector2(i / (float)seg, 0));
                v.Add(new Vector3(cs * r1, 1, sn * r1)); uv.Add(new Vector2(i / (float)seg, 1));
            }
            for (int i = 0; i < seg; i++) { int a = i * 2; t.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 }); }
            var m = new Mesh { name = "Holo_Beam" }; m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        static Mesh SaveMesh(string name, Mesh mesh)
        {
            string path = Folder + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); return existing;
        }

        // ------------------------------------------------------------------ 머티리얼: URP 파티클 Unlit, 더하기 섞기, 양면, 깊이 안 씀

        static Material SaveMaterial(string name, Texture2D tex)
        {
            string path = Folder + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", new Color(0.25f, 0.95f, 1f, 0.8f));
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 2); mat.SetFloat("_Cull", 0); mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One); mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.DisableKeyword("_ALPHAPREMULTIPLY_ON"); mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ 핫바 아이콘 (다른 아이템 아이콘과 같은 방식: 검정/흰 배경 두 번 찍어 알파를 되살림)

        static Texture2D Capture(Camera camera, Color background, int size)
        {
            camera.backgroundColor = background;
            var rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.targetTexture = rt; camera.Render(); camera.targetTexture = null;
            var previous = RenderTexture.active; RenderTexture.active = rt;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, size, size), 0, 0); texture.Apply();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            return texture;
        }

        static void RenderIcon()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPath);
            var stage = new GameObject("ScannerIconStage");
            try
            {
                stage.transform.position = new Vector3(1000, 1000, 1000);
                var model = Object.Instantiate(prefab.transform.Find("ScannerModel").gameObject, stage.transform, false);
                // 아이콘에서는 홀로그램을 손에 든 밝기로 한 번 칠해 둔다 (에디터에서는 연출 스크립트가 돌지 않음)
                foreach (var r in model.transform.Find("Hologram").GetComponentsInChildren<Renderer>())
                {
                    var block = new MaterialPropertyBlock();
                    float k = r.name == "Beam" ? 0.5f : r.name == "Sweep" ? 0.7f : r.name == "Lens" ? 1f : 0.9f;
                    block.SetColor("_BaseColor", new Color(0.25f, 0.95f, 1f, k)); r.SetPropertyBlock(block);
                }
                var renderers = model.GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var cameraObject = new GameObject("Camera"); cameraObject.transform.SetParent(stage.transform, false);
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.orthographic = true; camera.orthographicSize = bounds.extents.magnitude * 0.82f; camera.nearClipPlane = 0.01f; camera.farClipPlane = 10;
                cameraObject.transform.position = bounds.center + new Vector3(0.55f, 0.5f, -0.8f).normalized * 2;
                cameraObject.transform.LookAt(bounds.center);
                var lightObject = new GameObject("Light"); lightObject.transform.SetParent(stage.transform, false);
                var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.4f; lightObject.transform.rotation = Quaternion.Euler(40, -30, 0);
                const int size = 256;
                var onBlack = Capture(camera, Color.black, size);
                var onWhite = Capture(camera, Color.white, size);
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var black = onBlack.GetPixels(); var white = onWhite.GetPixels(); var pixels = new Color[black.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float alpha = Mathf.Clamp01(1 - ((white[i].r - black[i].r) + (white[i].g - black[i].g) + (white[i].b - black[i].b)) / 3f);
                    // 더하기로 그린 홀로그램은 흰 배경에서 사라지므로 검정 배경의 밝기로 알파를 보탠다
                    float glow = Mathf.Max(black[i].r, black[i].g, black[i].b);
                    alpha = Mathf.Max(alpha, Mathf.Clamp01(glow * 1.2f));
                    pixels[i] = alpha > 0.001f ? new Color(Mathf.Clamp01(black[i].r / alpha), Mathf.Clamp01(black[i].g / alpha), Mathf.Clamp01(black[i].b / alpha), alpha) : new Color(0, 0, 0, 0);
                }
                texture.SetPixels(pixels); texture.Apply();
                File.WriteAllBytes(IconPath, texture.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(stage); }
            AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
    }
}
