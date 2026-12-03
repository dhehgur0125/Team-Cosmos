// 머리 손전등 (카메라에 스포트라이트 + 원형 쿠키). 2026-12-03부터 총에 붙은 손전등 모델은 지움 (메뉴 이름은 예전 그대로)
// 메뉴: Tools/VOID LAST/Player/Attach Pistol Flashlight
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VoidLast.Player;
using Object = UnityEngine.Object;

namespace VoidLast.MapTools
{
    public static class FlashlightSetup
    {
        const string PlayerPath = "Assets/Player/Prefabs/Player/VOID_LAST_FPS.prefab";
        const string Dir = "Assets/Player/Prefabs/Item/Flashlight";
        const string CookiePath = Dir + "/FlashlightCookie.png";

        [MenuItem("Tools/VOID LAST/Player/Attach Pistol Flashlight")]
        public static string Build()
        {
            // 2026-12-03: 손전등은 머리에 달린 것 → 총에 붙은 손전등 모델(1P·3P)은 지우고, 빛만 카메라(이마 쪽)에 둔다
            Folder(Dir);
            var cookie = AssetDatabase.LoadAssetAtPath<Texture2D>(CookiePath);
            if (cookie == null) cookie = BuildCookie();

            var root = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                var cam = root.GetComponentInChildren<Camera>(true);
                var fl = root.GetComponent<FpsWeaponFlashlight>() ?? root.AddComponent<FpsWeaponFlashlight>();
                var fso = new SerializedObject(fl);
                // 예전 빛이 있으면 살려서 옮기고(다른 설정 유지), 없으면 새로 만든다
                var beam = fso.FindProperty("beam").objectReferenceValue as Light;
                if (beam == null) beam = new GameObject("Flashlight Beam").AddComponent<Light>();
                beam.name = "Flashlight Beam";
                beam.transform.SetParent(cam.transform, false);
                beam.transform.localPosition = HeadMount;
                beam.transform.localRotation = Quaternion.identity;
                beam.gameObject.layer = cam.gameObject.layer;
                foreach (var old in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Flashlight (")).ToList())
                    if (old != null) Object.DestroyImmediate(old.gameObject);

                beam.type = LightType.Spot;
                beam.range = 26f;
                beam.spotAngle = 56f;
                beam.innerSpotAngle = 46f;
                beam.intensity = 75f;
                beam.color = new Color(1f, 0.95f, 0.86f);
                beam.cookie = cookie;
                beam.shadows = LightShadows.Soft;
                beam.shadowStrength = 0.92f;
                beam.shadowNearPlane = 0.25f;
                beam.bounceIntensity = 0f;
                beam.renderMode = LightRenderMode.ForcePixel;
                beam.enabled = false;

                fso.FindProperty("beam").objectReferenceValue = beam;
                fso.FindProperty("intensity").floatValue = 75f;          // 사진처럼 밝은 원이 보이는 밝기
                fso.FindProperty("vignetteStrength").floatValue = 0.88f;  // 켜져 있는 동안 화면 가장자리 어둡게
                fso.FindProperty("vignetteStart").floatValue = 0.3f;
                SetArray(fso.FindProperty("firstPersonLens"), new Renderer[0]);
                SetArray(fso.FindProperty("worldLens"), new Renderer[0]);
                SetArray(fso.FindProperty("firstPersonModel"), new Renderer[0]);
                SetArray(fso.FindProperty("worldModel"), new Renderer[0]);
                fso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
                return "head flashlight: " + beam.transform.parent.name + " " + beam.transform.localPosition.ToString("F2");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>머리 손전등 위치 (카메라 기준, 이마 쪽)</summary>
        public static readonly Vector3 HeadMount = new Vector3(0.06f, 0.05f, 0.05f);

        static void SetArray(SerializedProperty p, Renderer[] items)
        {
            p.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        // ------------------------------------------------------------------ 쿠키: 밝은 원판 + 또렷한 테두리 + 약한 바깥 번짐
        static Texture2D BuildCookie()
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // 원판: 가운데가 가장 밝고 바깥으로 갈수록 조금씩 어두워짐
                    float disc = Mathf.Lerp(1f, 0.72f, Mathf.SmoothStep(0, 1, r / 0.8f));
                    // 반사판 링 (살짝 밝은 띠)
                    disc += 0.07f * Mathf.Exp(-Mathf.Pow((r - 0.62f) / 0.05f, 2));
                    // 또렷한 테두리 (0.78 ~ 0.86)
                    float edge = 1f - Mathf.SmoothStep(0.78f, 0.86f, r);
                    // 테두리 밖으로 아주 약하게 번지는 빛
                    float spill = 0.07f * (1f - Mathf.SmoothStep(0.84f, 0.99f, r));
                    float v = Mathf.Clamp01(disc * edge + spill);
                    if (r >= 0.995f) v = 0;
                    byte b = (byte)(v * 255);
                    px[y * size + x] = new Color32(b, b, b, b);
                }
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(CookiePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(CookiePath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(CookiePath);
            imp.textureType = TextureImporterType.Cookie;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.alphaSource = TextureImporterAlphaSource.FromGrayScale;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.sRGBTexture = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(CookiePath);
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int i = path.LastIndexOf('/');
            Folder(path.Substring(0, i));
            AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
        }
    }
}
#endif
