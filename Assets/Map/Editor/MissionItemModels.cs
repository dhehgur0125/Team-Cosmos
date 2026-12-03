// 임무 물건(배터리·카드·절단기 등)을 Blender로 만든 모델로 바꾼다.
// 모델·텍스처: Assets/Map/Props/MissionItems/<종류>/ (원본 스크립트: ArtSource/MissionItems/)
// 메뉴 Tools/VOID LAST/Items/Apply Mission Item Models — 있는 모델만 바꾸고 프리팹의 다른 설정(줍기·스캔)은 그대로.
// F2MissionItemAssets(메뉴 6)로 다시 만들 때도 모델이 있으면 이것을 쓴다.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VoidLast.Player;

namespace VoidLast.MapTools
{
    public static class MissionItemModels
    {
        public const string Dir = "Assets/Map/Props/MissionItems";

        public static readonly FarmingItemKind[] Kinds =
        {
            FarmingItemKind.Battery, FarmingItemKind.QuarantineCard, FarmingItemKind.AdminCard, FarmingItemKind.Cutter,
            FarmingItemKind.PowerModule, FarmingItemKind.FuelCoupler, FarmingItemKind.ToolKit, FarmingItemKind.PowerCell,
        };

        // 빛나는 부분 밝기 (Unity HDR 배수)
        static readonly Dictionary<FarmingItemKind, float> EmissionIntensity = new()
        {
            { FarmingItemKind.Battery, 3f }, { FarmingItemKind.PowerCell, 3.5f }, { FarmingItemKind.PowerModule, 2.5f },
            { FarmingItemKind.QuarantineCard, 2f }, { FarmingItemKind.AdminCard, 2f },
        };

        static string Folder(FarmingItemKind k) => Dir + "/" + k;
        static string Fbx(FarmingItemKind k) => Folder(k) + "/" + k + ".fbx";
        static string Tex(FarmingItemKind k, string map) => Folder(k) + "/Textures/T_" + k + "_" + map + ".png";

        public static bool Has(FarmingItemKind k) => System.IO.File.Exists(Fbx(k));

        [MenuItem("Tools/VOID LAST/Items/Apply Mission Item Models")]
        public static void ApplyAllMenu()
        {
            var log = new List<string>();
            foreach (var k in Kinds)
                if (Has(k)) log.Add(ApplyToPrefab(k));
            AssetDatabase.SaveAssets();
            Debug.Log("[MissionItemModels]\n" + string.Join("\n", log));
        }

        /// <summary>Resources/FarmingItems/<종류>.prefab의 Model 아래를 새 모델로 바꾸고 충돌 상자·아이콘을 맞춘다</summary>
        public static string ApplyToPrefab(FarmingItemKind kind)
        {
            string path = "Assets/Resources/FarmingItems/" + kind + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var model = root.transform.Find("Model");
                if (model == null) return kind + ": Model 없음";
                if (!TryBuild(kind, model, out var bounds)) return kind + ": 모델 없음";
                var box = root.GetComponent<BoxCollider>();
                if (box != null)
                {
                    var size = bounds.size;
                    size.y = Mathf.Max(size.y, 0.025f);   // 카드처럼 얇은 것도 바닥에서 잘 집히게
                    box.size = size;
                    box.center = new Vector3(bounds.center.x, size.y * 0.5f + bounds.min.y, bounds.center.z);
                }
                F2MissionItemAssets.RenderIcon(kind, model.gameObject);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                int tris = model.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.triangles.Length / 3);
                return $"{kind}: 크기 {bounds.size.x:F3}×{bounds.size.y:F3}×{bounds.size.z:F3}m, 삼각형 {tris}";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>model 아래 자식을 모두 지우고 새 모델을 넣는다 (모델 공간 기준 범위를 돌려줌)</summary>
        public static bool TryBuild(FarmingItemKind kind, Transform model, out Bounds bounds)
        {
            bounds = default;
            if (!Has(kind)) return false;
            SetupImporters(kind);
            var mesh = AssetDatabase.LoadAllAssetsAtPath(Fbx(kind)).OfType<Mesh>().FirstOrDefault();
            if (mesh == null) return false;
            var mat = Material(kind);
            for (int i = model.childCount - 1; i >= 0; i--) Object.DestroyImmediate(model.GetChild(i).gameObject);
            var go = new GameObject(kind + " Mesh");
            go.transform.SetParent(model, false);
            // Blender 앞(-Y)이 Unity +Z로 들어옴 → 180° 돌려 글자 쪽이 -Z(손에 들면 나를 봄), 카드 글자 위쪽이 +Z(먼 쪽)가 되게
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            var mb = mesh.bounds;
            bounds = new Bounds(new Vector3(-mb.center.x, mb.center.y, -mb.center.z), mb.size);
            return true;
        }

        static void SetupImporters(FarmingItemKind kind)
        {
            if (AssetImporter.GetAtPath(Fbx(kind)) is ModelImporter mi)
            {
                bool dirty = mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importTangents != ModelImporterTangents.CalculateMikk
                             || mi.importAnimation || mi.animationType != ModelImporterAnimationType.None || !Mathf.Approximately(mi.globalScale, 1f);
                if (dirty)
                {
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.importNormals = ModelImporterNormals.Import;
                    mi.importTangents = ModelImporterTangents.CalculateMikk;
                    mi.importAnimation = false;
                    mi.animationType = ModelImporterAnimationType.None;
                    mi.globalScale = 1f;
                    mi.useFileScale = true;
                    mi.meshCompression = ModelImporterMeshCompression.Off;
                    mi.SaveAndReimport();
                }
            }
            Texture(kind, "BaseColor", true, false);
            Texture(kind, "MetallicSmoothness", false, false);
            Texture(kind, "Normal", false, true);
            Texture(kind, "Emission", true, false);
        }

        static Texture2D Texture(FarmingItemKind kind, string map, bool srgb, bool normal)
        {
            string p = Tex(kind, map);
            if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) return null;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 1024)
            {
                ti.textureType = type;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = 1024;
                ti.alphaSource = map == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        public static Material Material(FarmingItemKind kind)
        {
            string p = Folder(kind) + "/M_" + kind + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, p);
            }
            mat.SetTexture("_BaseMap", Texture(kind, "BaseColor", true, false));
            mat.SetTexture("_MainTex", mat.GetTexture("_BaseMap"));
            mat.SetColor("_BaseColor", Color.white);
            var ms = Texture(kind, "MetallicSmoothness", false, false);
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetFloat("_Metallic", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            if (ms != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP"); else mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            var n = Texture(kind, "Normal", false, true);
            mat.SetTexture("_BumpMap", n);
            mat.SetFloat("_BumpScale", 1f);
            if (n != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
            var e = Texture(kind, "Emission", true, false);
            if (e != null)
            {
                float k = EmissionIntensity.TryGetValue(kind, out var v) ? v : 2f;
                mat.SetTexture("_EmissionMap", e);
                mat.SetColor("_EmissionColor", Color.white * k);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.SetTexture("_EmissionMap", null);
                mat.SetColor("_EmissionColor", Color.black);
                mat.DisableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
#endif
