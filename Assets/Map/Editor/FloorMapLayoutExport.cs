// [ 코드 설명 ] TAB 층 지도(FloorMapView)가 쓰는 방·통로 모양을 맵 배치 파일에서 뽑아 Resources에 저장한다 (2026-12-07).
// 원본: Assets/Map/Stage2_Ship/ship_layout_v2.json (3층 보안실 감시 화면도 같은 파일에서 방 모양을 가져옴, F3MissionSetup).
// 결과: Assets/Resources/Map/FloorMapLayout.json (층마다 방 이름·사각형, 통로 사각형만. 문·벽·아이템 자리는 넣지 않음)
// 맵 배치 파일을 바꿨으면 메뉴 Tools/VOID LAST/Map/Export Floor Map Layout 을 다시 실행한다.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoidLast.MapTools
{
    public static class FloorMapLayoutExport
    {
        const string SourcePath = "Assets/Map/Stage2_Ship/ship_layout_v2.json";
        const string OutputPath = "Assets/Resources/Map/FloorMapLayout.json";

        [Serializable] class Layout { public LayoutFloor[] floors; }
        [Serializable] class LayoutFloor { public int n; public LayoutRoom[] rooms; public LayoutCorridor[] cors; }
        [Serializable] class LayoutRoom { public string name; public float x0, z0, x1, z1; }
        [Serializable] class LayoutCorridor { public LayoutRect[] rects; }
        [Serializable] class LayoutRect { public float x0, z0, x1, z1; }

        [MenuItem("Tools/VOID LAST/Map/Export Floor Map Layout")]
        public static void ExportMenu() => Debug.Log("[FloorMap] " + Export());

        public static string Export()
        {
            if (!File.Exists(SourcePath)) return "맵 배치 파일 없음: " + SourcePath;
            var src = JsonUtility.FromJson<Layout>(File.ReadAllText(SourcePath));
            var dst = new FloorMapView.LayoutFile { floors = new List<FloorMapView.LayoutFloor>() };
            int rooms = 0, rects = 0;
            foreach (var f in src.floors)
            {
                var floor = new FloorMapView.LayoutFloor { n = f.n, rooms = new List<FloorMapView.LayoutRoom>(), corridors = new List<FloorMapView.LayoutRect>() };
                if (f.rooms != null)
                    foreach (var r in f.rooms) { floor.rooms.Add(new FloorMapView.LayoutRoom { name = r.name, x0 = r.x0, z0 = r.z0, x1 = r.x1, z1 = r.z1 }); rooms++; }
                if (f.cors != null)
                    foreach (var c in f.cors)
                        if (c.rects != null)
                            foreach (var r in c.rects) { floor.corridors.Add(new FloorMapView.LayoutRect { x0 = r.x0, z0 = r.z0, x1 = r.x1, z1 = r.z1 }); rects++; }
                dst.floors.Add(floor);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            File.WriteAllText(OutputPath, JsonUtility.ToJson(dst, true));
            AssetDatabase.ImportAsset(OutputPath);
            return "층 " + dst.floors.Count + "개, 방 " + rooms + "개, 통로 조각 " + rects + "개 → " + OutputPath;
        }
    }
}
