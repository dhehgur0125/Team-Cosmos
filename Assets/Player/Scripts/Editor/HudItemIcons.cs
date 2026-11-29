// 핫바 1~3번 칸(권총·맨손·고유 아이템)과 주사기에 쓸 아이템 그림을 대원 프리팹의 실제 모델로 찍어
// Assets/Resources/Hud/Items/*.png 에 저장한다. 메뉴: Tools/VOID LAST/Player/Render Hotbar Item Icons
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace VoidLast.Player.EditorTools
{
    public static class HudItemIcons
    {
        const string PrefabPath = "Assets/Player/Prefabs/Player/VOID_LAST_FPS.prefab";
        const string Dir = "Assets/Resources/Hud/Items";
        const int Size = 256;

        // 이름, 프리팹 안 경로(끝 이름), 찍는 각도
        // top = 모델 위쪽 몇 %만 찍을지 (1 = 전체. 장갑은 손 부분만)
        static readonly (string file, string child, Vector3 euler, float top)[] Items =
        {
            ("Pistol", "PackPistol (3P)", new Vector3(0, 90, 0), 1f),
            ("Melee", "FPS Right Glove", new Vector3(0, 0, 0), 0.4f),
            ("Medkit", "SciFiMedKit01", new Vector3(-12, -28, 0), 1f),
            ("Stun", "VOID_LAST_FlashEmitter", new Vector3(0, 0, -40), 1f),
            ("Syringe", "SciFiMedInjector01_2", new Vector3(-40, 90, 0), 1f),
        };

        [MenuItem("Tools/VOID LAST/Player/Render Hotbar Item Icons")]
        public static void RenderAll()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[HudItemIcons] 대원 프리팹을 찾지 못함: " + PrefabPath); return; }
            Directory.CreateDirectory(Dir);
            foreach (var item in Items)
            {
                var src = Find(prefab.transform, item.child);
                if (src == null) { Debug.LogWarning("[HudItemIcons] 모델 없음: " + item.child); continue; }
                Render(item.file, src.gameObject, Quaternion.Euler(item.euler), item.top);
            }
            AssetDatabase.Refresh();
            Debug.Log("[HudItemIcons] 핫바 아이템 그림을 만들었습니다: " + Dir);
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name && t.GetComponentInChildren<MeshRenderer>(true) != null) return t;
            return null;
        }

        /// <summary>모델을 투명 배경으로 찍는다. rotation = 모델이 놓이는 방향 (카메라는 +Z를 본다)</summary>
        public static void Render(string file, GameObject model, Quaternion rotation, float top = 1f)
        {
            string path = Dir + "/" + file + ".png";
            var origin = new Vector3(0, 6000, 0);
            var temp = new List<Object>();
            Texture2D tex = null;
            try
            {
                var m = Object.Instantiate(model);
                temp.Add(m);
                m.transform.SetParent(null, false);
                m.transform.localScale = model.transform.lossyScale;
                m.transform.SetPositionAndRotation(origin, rotation);
                m.SetActive(true);
                foreach (var t in m.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
                foreach (var ps in m.GetComponentsInChildren<ParticleSystemRenderer>(true)) ps.enabled = false;
                foreach (var l in m.GetComponentsInChildren<Light>(true)) l.enabled = false;
                var renderers = new List<Renderer>();
                foreach (var r in m.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) { r.enabled = true; renderers.Add(r); }
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                if (top < 1f)
                {
                    float h = b.size.y * top;
                    b = new Bounds(new Vector3(b.center.x, b.max.y - h * 0.5f, b.center.z), new Vector3(b.size.x, h, b.size.z));
                }

                var camGo = new GameObject("HudIconCamera"); temp.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0, 0, 0, 0);
                cam.orthographic = true;
                cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y) * 1.12f;
                float depth = b.extents.magnitude * 3f + 1f;
                cam.nearClipPlane = 0.01f; cam.farClipPlane = depth * 2f;
                cam.transform.position = b.center + new Vector3(0, 0, -depth);
                cam.transform.rotation = Quaternion.identity;
                var data = camGo.AddComponent<UniversalAdditionalCameraData>();
                data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; data.renderShadows = false;
                float reach = b.extents.magnitude * 4f + 2f;
                AddLight(temp, b.center + new Vector3(-1.2f, 1.4f, -2f) * (b.extents.magnitude + 0.3f), reach, 7f, new Color(1f, 0.97f, 0.92f));
                AddLight(temp, b.center + new Vector3(1.6f, -0.4f, -1.6f) * (b.extents.magnitude + 0.3f), reach, 3.5f, new Color(0.75f, 0.85f, 1f));

                var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                temp.Add(rt);
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                cam.targetTexture = null;
            }
            finally { foreach (var o in temp) if (o != null) Object.DestroyImmediate(o); }

            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        static void AddLight(List<Object> temp, Vector3 pos, float range, float intensity, Color color)
        {
            var go = new GameObject("HudIconLight"); temp.Add(go);
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = color;
            go.transform.position = pos;
        }
    }
}
#endif
