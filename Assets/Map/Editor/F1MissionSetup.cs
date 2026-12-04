// 1층(보조 우주선 격납고) "탈출 질주" 장치·격납고 문·격벽·탈출선 해치·몬스터 배치 (개편 11-나, 2026-12-04)
// 메뉴: Tools/VOID LAST/Multiplayer/6d Build F1 Mission (1층 씬에만 적용. 다시 실행하면 지우고 다시 만든다)
// 층 씬을 메뉴 9로 다시 나눌 때도 1층에 함께 실행된다 (FloorSceneBuilder).
// 장치를 놓는 도우미는 F3MissionSetup의 것을 같이 쓴다.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using VoidLast.Monster;
using VoidLast.Player;
using Object = UnityEngine.Object;

namespace VoidLast.MapTools
{
    public static class F1MissionSetup
    {
        const float Floor = 0f;
        const string RootName = "F1 Mission";

        [MenuItem("Tools/VOID LAST/Multiplayer/6d Build F1 Mission")]
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "play 중에는 실행할 수 없음";
            var scene = EditorSceneManager.OpenScene(FloorSceneBuilder.ScenePath(1), OpenSceneMode.Single);
            string s = scene.name + ": " + BuildInOpenScene();
            StairDoorSetup.SaveWithNetworkHashes(scene);
            Debug.Log("[F1MissionSetup] " + s);
            return s;
        }

        /// <summary>지금 열려 있는 1층 씬에 임무를 (다시) 만든다. 저장은 하지 않음</summary>
        public static string BuildInOpenScene()
        {
            F3MissionSetup.UseFloor(1, "F1_Hangar");
            var multi = GameObject.Find(MultiplayerSetup.MultiRootName);
            if (multi == null) throw new InvalidOperationException("먼저 Multiplayer 설정을 실행하세요");
            var old = multi.transform.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(multi.transform, false);
            var lamp = F2MissionSetup.LampMaterial();
            var log = new List<string>();
            Physics.SyncTransforms();

            // 1) 연료 접속실 (x 2~22, z 21~37): 연료 라인 밸브
            var fuel = F3MissionSetup.Wrap(root, "Fuel Line Valve", "P_Pipe_Valve_01", 5.9f, 24.9f, new Vector3(12f, Floor, 29f), lamp,
                MissionInteractable.Kind.FuelLine, "연료 라인 연결", 4f, 0);

            // 2) 고정 장치 제어반 2개: 화물 적재실 (x -53~-37, z 18~38), 지상 정비 구역 (x -28~-8, z 21~37)
            var clamps = new[]
            {
                F3MissionSetup.Place(root, "Hold Clamp Console SW", "P_Technic_Console_01", new Vector3(-45f, Floor, 31f), 0f, new Vector3(-45f, Floor, 26f), lamp,
                    MissionInteractable.Kind.HoldClamp, "고정 장치 풀기", 2f),
                F3MissionSetup.Place(root, "Hold Clamp Console S", "P_Technic_Console_01", new Vector3(-18f, Floor, 32f), 0f, new Vector3(-18f, Floor, 27f), lamp,
                    MissionInteractable.Kind.HoldClamp, "고정 장치 풀기", 2f),
            };
            clamps[1].index = 1;

            // 3) 발사 관제실 (x 30~46, z -38~-18): 발사 시퀀스 콘솔(방에 있던 콘솔) + 북쪽 베이 복도를 막는 격납고 문
            var hangar = F3MissionSetup.Wrap(root, "Launch Sequence Console", "P_Technic_Console_01_D", 32.7f, -37.7f, new Vector3(38f, Floor, -28f), lamp,
                MissionInteractable.Kind.HangarConsole, "발사 시퀀스 시작", 3f, 0);
            var hangarDoor = F3MissionSetup.Door(root, "Hangar Door", new Vector3(38f, Floor, -38f), true, MissionInteractable.Kind.HangarDoor, 0);

            // 4) 격벽 1: 베이 복도(x 35.5~40.5, z -38~-83) 중간. 레버는 문 양쪽에 하나씩 (관제실 쪽 = 동쪽 벽, 계단 쪽 = 서쪽 벽)
            var bulkhead = F3MissionSetup.Door(root, "Bulkhead 1", new Vector3(38f, Floor, BulkheadZ), true, MissionInteractable.Kind.Bulkhead, 0);
            var levers = new[]
            {
                F3MissionSetup.Place(root, "Bulkhead Lever (Control Side)", "P_Technic_Console_01", new Vector3(39.75f, Floor, BulkheadZ + 3.4f), 90f, new Vector3(37f, Floor, BulkheadZ + 3.4f), lamp,
                    MissionInteractable.Kind.BulkheadLever, "격벽 1 열기", 0.2f),
                F3MissionSetup.Place(root, "Bulkhead Lever (Stairs Side)", "P_Technic_Console_01", new Vector3(36.25f, Floor, BulkheadZ - 3.4f), -90f, new Vector3(39f, Floor, BulkheadZ - 3.4f), lamp,
                    MissionInteractable.Kind.BulkheadLever, "격벽 1 열기", 0.2f),
            };
            levers[1].index = 1;
            // 문짝 무늬가 관제실 쪽(+z, 대원이 다가오는 쪽)을 보게 돌린다 (기본은 뒷판이 +z)
            foreach (var d in new[] { hangarDoor, bulkhead }) d.leaf.parent.Rotate(0f, 180f, 0f, Space.World);

            // 5) 격벽 3: 탈출선 탑승문(해치). 전원이 끊겨 배터리 1개를 꽂아야 열린다
            var hatch = Hatch(root, lamp, out var leafL, out var leafR, out var leafLOpen, out var leafROpen);
            log.Add(hatch != null ? "hatch ok" : "hatch: 탈출선 탑승문(Boarding_Door)을 찾지 못함");

            // 6) 진행자 (모든 대원 공통 진행 상태)
            var dirGo = new GameObject("F1 Mission Director");
            dirGo.transform.SetParent(root, false);
            dirGo.AddComponent<NetworkObject>();
            var dir = dirGo.AddComponent<F1MissionDirector>();
            dir.fuelLine = fuel; dir.clamps = clamps; dir.hangarConsole = hangar; dir.bulkheadLevers = levers; dir.shipHatch = hatch;
            dir.hangarDoors = new[] { hangarDoor };
            dir.bulkheadDoors = new[] { bulkhead };
            dir.hatchLeafL = leafL; dir.hatchLeafR = leafR; dir.hatchLeafLOpen = leafLOpen; dir.hatchLeafROpen = leafROpen;
            // 탈출선 탑승 구역: 탑승문 안쪽 선내 (문짝 면 x 4.45보다 안)
            dir.boardZone = new Bounds(new Vector3(0.5f, -20.5f, -141.4f), new Vector3(7.4f, 7f, 10f));
            dir.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MultiplayerSetup.FontAssetPath);

            // 7) 몬스터
            log.Add(PlaceMonsters(root, dir));

            foreach (var d in new[] { fuel, clamps[0], clamps[1], hangar, levers[0], levers[1] }) log.Add(d.name + " @" + d.transform.position.ToString("F1"));
            return "F1 mission: " + string.Join(" | ", log);
        }

        const float BulkheadZ = -62f;

        /// <summary>탈출선 탑승문에 배터리 꽂는 자리(조준 판정 + 표시등)를 달고, 문짝이 움직일 수 있게 정적 표시를 끈다</summary>
        static MissionInteractable Hatch(Transform root, Material lamp, out Transform leafL, out Transform leafR, out Transform leafLOpen, out Transform leafROpen)
        {
            leafL = leafR = leafLOpen = leafROpen = null;
            var door = GameObject.Find("VOID_LAST_Hull/LaunchHangar/Props/EscapeShip_Discovery/Boarding_Door");
            if (door == null) return null;
            leafL = door.transform.Find("Door_Leaf_L"); leafR = door.transform.Find("Door_Leaf_R");
            leafLOpen = door.transform.Find("Door_Leaf_L_Open"); leafROpen = door.transform.Find("Door_Leaf_R_Open");
            if (leafL == null || leafR == null || leafLOpen == null || leafROpen == null) return null;
            foreach (var leaf in new[] { leafL, leafR })
                foreach (var t in leaf.GetComponentsInChildren<Transform>(true))
                {
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                    EditorUtility.SetDirty(t.gameObject);
                }

            var b = new Bounds(leafL.position, Vector3.zero);
            foreach (var r in leafL.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            foreach (var r in leafR.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            foreach (var c in leafL.GetComponentsInChildren<Collider>()) b.Encapsulate(c.bounds);
            foreach (var c in leafR.GetComponentsInChildren<Collider>()) b.Encapsulate(c.bounds);

            var go = new GameObject("Ship Hatch (Battery)");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(b.max.x, b.min.y, b.center.z);
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = go.transform.InverseTransformPoint(b.center) + new Vector3(0.35f, 0f, 0f);
            trigger.size = new Vector3(b.size.x + 0.7f, b.size.y, b.size.z);

            var lampGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lampGo.name = "Status Lamp";
            Object.DestroyImmediate(lampGo.GetComponent<Collider>());
            lampGo.transform.SetParent(go.transform, false);
            lampGo.transform.position = new Vector3(b.max.x + 0.06f, b.max.y + 0.25f, b.center.z);
            lampGo.transform.localScale = Vector3.one * 0.18f;
            var lr = lampGo.GetComponent<MeshRenderer>();
            lr.sharedMaterial = lamp; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lightGo = new GameObject("Status Light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.position = lampGo.transform.position + Vector3.right * 0.5f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.range = 5f; light.intensity = 1.6f; light.shadows = LightShadows.None;
            light.color = new Color(1f, 0.62f, 0.12f);

            var d = go.AddComponent<MissionInteractable>();
            d.kind = MissionInteractable.Kind.ShipHatch; d.actionLabel = "배터리를 꽂아 해치 열기"; d.holdSeconds = 2f; d.maxDistance = 2.8f;
            d.statusLight = light; d.statusRenderer = lr;
            return d;
        }

        /// <summary>그 위치 근처 NavMesh 지점 (높이가 다른 격납 베이용: 층 높이로 거르지 않음)</summary>
        static List<Transform> Points3D(Transform parent, string label, Vector3[] positions)
        {
            var group = new GameObject(label).transform;
            group.SetParent(parent, false);
            var points = new List<Transform>();
            foreach (var p in positions)
            {
                if (!NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - p.y) > 1f) continue;
                var point = new GameObject(label + " " + (points.Count + 1)).transform;
                point.SetParent(group, false);
                point.position = hit.position;
                points.Add(point);
            }
            return points;
        }

        /// <summary>
        /// 1층 배치표: 촉수형 2 · 개구리 2 · 눈 있는 대형 1 · 눈 없는 대형 1 (4인이면 촉수형 1 더 = BalanceMonstersSetup)
        ///  · 눈 있는 대형: 중앙 격납고 순찰 (경보 때 관제실로 옴)
        ///  · 개구리 1: 정비 작업실로 가는 북서 복도 천장
        ///  · 촉수형 1: 남쪽 방들 (연료 라인·고정 장치 근처)
        ///  · 눈 없는 대형: 보조 우주선 방에서 잠들어 있다가 경보에 깨어나 뒤에서 쫓아옴
        ///  · 격벽 2 = 계단 중간 매복 구간: 개구리 2가 계단참에 늘 매복.
        ///    촉수형 2는 발사 전까지 잠들어 있다가, 학습 AI가 고른 자리(계단 중간 / 탈출선 해치 앞)로 옮겨 간다.
        /// </summary>
        static string PlaceMonsters(Transform root, F1MissionDirector dir)
        {
            var monsters = new GameObject("Monsters").transform;
            monsters.SetParent(root, false);
            var log = new List<string>();

            // ---- 눈 있는 대형: 맵에 표시된 순찰 지점 (중앙 격납고 주변)
            var marks = new List<Vector2>();
            var marker = GameObject.Find("VOID_LAST_Ship/F1_Hangar/Markers/F1_Monster_LargeVisual");
            if (marker != null) foreach (Transform c in marker.transform) marks.Add(new Vector2(c.position.x, c.position.z));
            if (marks.Count == 0) marks.Add(new Vector2(2, -1));
            var patrol = F3MissionSetup.Points(monsters, "Eyed Patrol", marks.ToArray());
            var grid = new List<Vector2>();
            for (int x = -66; x <= 72; x += 6) for (int z = -66; z <= 44; z += 6) grid.Add(new Vector2(x, z));
            var search = F3MissionSetup.Points(monsters, "Eyed Search", grid.ToArray());
            if (patrol.Count > 0)
            {
                var eyed = F3MissionSetup.Spawn(monsters, "VOID_LAST_EyedLargeMonster", patrol[0].position, 180f);
                F3MissionSetup.SetArray(eyed.GetComponent<EyedMonsterAI>(), "patrolPoints", patrol);
                F3MissionSetup.SetArray(eyed.GetComponent<EyedMonsterAI>(), "searchPoints", search);
                log.Add("eyed patrol=" + patrol.Count + " search=" + search.Count);
            }
            else log.Add("eyed: NavMesh 위치를 찾지 못함");

            // ---- 개구리 1: 정비 작업실로 가는 북서 복도 천장 (맵 표시 F1_Monster_CeilingAmbush_W-NW)
            log.Add(F3MissionSetup.Frog(monsters, "Frog 1", new[] { new Vector2(-30, -63), new Vector2(-41, -48), new Vector2(-19, -63) }));

            // ---- 촉수형 1: 남쪽 방들 (연료 접속실 · 지상 정비 구역 · 화물 적재실)
            var wander = F3MissionSetup.Points(monsters, "Tentacle 1 Wander", new[] { new Vector2(12, 29), new Vector2(-18, 29), new Vector2(-45, 28), new Vector2(2, 2) });
            if (wander.Count > 0)
            {
                var blind = F3MissionSetup.Spawn(monsters, "VOID_LAST_BlindMonster", wander[0].position, 180f);
                blind.name = "VOID_LAST_BlindMonster (Tentacle 1)";
                F3MissionSetup.SetArray(blind.GetComponent<BlindMonsterAI>(), "wanderPoints", wander);
                log.Add("tentacle1 wander=" + wander.Count);
            }
            else log.Add("tentacle1: NavMesh 위치를 찾지 못함");

            // ---- 눈 없는 대형: 보조 우주선 방(x 31~51, z 18~42)에서 잠듦 → 경보에 깨어나 소리를 따라 뒤에서 온다
            var largePatrol = F3MissionSetup.Points(monsters, "Blind Large Patrol", new[] { new Vector2(37, 30), new Vector2(45, 24), new Vector2(69, 10), new Vector2(38, -28), new Vector2(2, -1) });
            GameObject large = null;
            if (largePatrol.Count > 0)
            {
                large = F3MissionSetup.Spawn(monsters, "VOID_LAST_BlindLargeMonster", largePatrol[0].position, 270f);
                F3MissionSetup.SetArray(large.GetComponent<BlindLargeMonsterAI>(), "patrolPoints", largePatrol);
                log.Add("blind large patrol=" + largePatrol.Count);
            }
            else log.Add("blind large: NavMesh 위치를 찾지 못함");
            dir.sleepUntilAlarm = large != null ? new[] { large } : new GameObject[0];

            // ---- 격벽 2 매복 구간: 계단(x 38) 중간 계단참 / 탈출선 해치 앞(발판 아래 바닥 · 발판 중간 쉼터)
            var stairs = Points3D(monsters, "Ambush Stairs", new[] { new Vector3(38f, -23.9f, -132f), new Vector3(38f, -27.8f, -140f), new Vector3(38f, -15.4f, -116f) });
            var hatchSide = Points3D(monsters, "Ambush Hatch", new[] { new Vector3(30f, -35.7f, -141f), new Vector3(22.7f, -31.8f, -141.4f), new Vector3(34f, -35.7f, -150f) });
            dir.stairsAmbushPoints = stairs.ToArray();
            dir.hatchAmbushPoints = hatchSide.ToArray();
            log.Add("ambush stairs=" + stairs.Count + " hatch=" + hatchSide.Count);
            var home = hatchSide.Count > 0 ? hatchSide[0] : stairs.Count > 0 ? stairs[0] : null;
            if (home != null)
            {
                var ambusher = F3MissionSetup.Spawn(monsters, "VOID_LAST_BlindMonster", home.position, 90f);
                ambusher.name = "VOID_LAST_BlindMonster (Tentacle 2 Ambush)";
                F3MissionSetup.SetArray(ambusher.GetComponent<BlindMonsterAI>(), "wanderPoints", hatchSide.Count > 0 ? hatchSide : stairs);
                dir.ambusher = ambusher.GetComponent<BlindMonsterAI>();
            }

            // ---- 개구리 2: 계단 중간 계단참 바닥에 매복 (앉아서 지나가면 못 봄)
            log.Add(StairFrog(monsters, "Frog 2 (Stairs)", new[] { new Vector3(38f, -4f, -96f), new Vector3(38f, -19.9f, -124f) }));
            return "monsters: " + string.Join(", ", log);
        }

        /// <summary>계단참 바닥(위쪽 = 하늘)에 매복하는 개구리</summary>
        static string StairFrog(Transform parent, string name, Vector3[] spots)
        {
            var ambushRoot = new GameObject(name + " Ambush Points").transform;
            ambushRoot.SetParent(parent, false);
            var ambush = new List<Transform>();
            foreach (var p in spots)
            {
                if (!Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                var point = new GameObject(name + " Ambush " + (ambush.Count + 1)).transform;
                point.SetParent(ambushRoot, false);
                point.SetPositionAndRotation(hit.point, Quaternion.FromToRotation(Vector3.up, hit.normal));
                ambush.Add(point);
            }
            if (ambush.Count == 0) return name + ": 계단참을 찾지 못함";
            if (!NavMesh.SamplePosition(ambush[ambush.Count - 1].position, out var spawn, 2f, NavMesh.AllAreas)) return name + ": 바닥을 찾지 못함";
            var frog = F3MissionSetup.Spawn(parent, "VOID_LAST_FrogMonster", spawn.position, 0f);
            frog.name = "VOID_LAST_FrogMonster (" + name + ")";
            F3MissionSetup.SetArray(frog.GetComponent<FrogMonsterAI>(), "ambushPoints", ambush);
            return name + " ambush=" + ambush.Count;
        }
    }
}
#endif
