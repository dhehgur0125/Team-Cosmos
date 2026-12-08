/* [ 코드 설명 ] 우주인 모델의 헬멧은 원래 가슴뼈(spine_03)에만 붙어 있어서, 고개를 숙이거나 들면 머리만 헬멧 안에서 움직이고 헬멧은 그대로였습니다(12-09).
   실행 중에 헬멧 메시를 복사해 머리뼈에 붙입니다. 맨 아래 목둘레 몇 cm만 가슴과 머리 사이로 섞어서 옷 목둘레와 떨어지지 않게 합니다.
   원본 모델·프리팹은 바꾸지 않으며, 같은 메시는 한 번만 복사해 모든 대원이 같이 씁니다. */
using System.Collections.Generic;
using UnityEngine;

namespace VoidLast.Player
{
    public static class HelmetFollowsHead
    {
        // 머리뼈 높이 기준(m): 이보다 아래는 가슴에, 위는 머리에 붙는다 (헬멧 맨 아래 ≈ −0.12)
        const float CollarBottom = -0.125f, CollarTop = -0.085f;
        static readonly Dictionary<Mesh, Mesh> Cache = new Dictionary<Mesh, Mesh>();

        /// <summary>animator 아래 이름에 "Helmet"이 든 스킨 메시를 머리뼈에 붙인다 (꺼져 있는 다른 모양도 같이)</summary>
        public static void Apply(Animator animator)
        {
            if (animator == null || !animator.isHuman) return;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            var renderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            // 머리뼈 bindpose를 아는 메시 (없으면 지금 자세로 계산)
            SkinnedMeshRenderer reference = null; int referenceIndex = -1;
            foreach (var r in renderers)
            {
                if (r.sharedMesh == null) continue;
                int i = System.Array.IndexOf(r.bones, head);
                if (i >= 0 && i < r.sharedMesh.bindposes.Length) { reference = r; referenceIndex = i; break; }
            }
            foreach (var r in renderers)
                if (r.sharedMesh != null && r.name.Contains("Helmet")) Rebind(r, head, animator.transform.up, reference, referenceIndex);
        }

        static void Rebind(SkinnedMeshRenderer renderer, Transform head, Vector3 up, SkinnedMeshRenderer reference, int referenceIndex)
        {
            var source = renderer.sharedMesh;
            if (Cache.ContainsValue(source)) return; // 이미 바꾼 것
            var bones = renderer.bones;
            int headIndex = System.Array.IndexOf(bones, head);
            if (headIndex < 0 || headIndex >= source.bindposes.Length)
            {
                headIndex = bones.Length;
                var list = new List<Transform>(bones) { head };
                bones = list.ToArray();
            }
            if (!Cache.TryGetValue(source, out var mesh))
            {
                mesh = Object.Instantiate(source);
                mesh.name = source.name + " (Head)";
                var bindposes = mesh.bindposes;
                Matrix4x4 meshToWorld = renderer.transform.localToWorldMatrix;
                if (headIndex >= bindposes.Length)
                {
                    // 다른 메시의 머리 bindpose를 이 메시 공간으로 옮긴다 (같은 모델 파일이라 메시 노드 사이 위치는 그대로)
                    Matrix4x4 headBind = reference != null
                        ? reference.sharedMesh.bindposes[referenceIndex] * reference.transform.worldToLocalMatrix * meshToWorld
                        : head.worldToLocalMatrix * meshToWorld;
                    var list = new List<Matrix4x4>(bindposes) { headBind };
                    bindposes = list.ToArray();
                    mesh.bindposes = bindposes;
                }
                Vector3 pivot = meshToWorld.MultiplyPoint(bindposes[headIndex].inverse.MultiplyPoint(Vector3.zero));
                var vertices = source.vertices;
                var weights = source.boneWeights;
                for (int v = 0; v < weights.Length; v++)
                {
                    float height = Vector3.Dot(meshToWorld.MultiplyPoint(vertices[v]) - pivot, up);
                    float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(CollarBottom, CollarTop, height));
                    weights[v] = Blend(weights[v], headIndex, t);
                }
                mesh.boneWeights = weights;
                Cache[source] = mesh;
            }
            renderer.bones = bones;
            renderer.sharedMesh = mesh;
        }

        // 원래 가중치 × (1−t) + 머리 × t, 큰 것 4개만 남기고 합이 1이 되게
        static BoneWeight Blend(BoneWeight w, int head, float t)
        {
            var pairs = new List<KeyValuePair<int, float>>(5);
            void Add(int index, float weight)
            {
                if (weight <= 0.0001f) return;
                for (int i = 0; i < pairs.Count; i++)
                    if (pairs[i].Key == index) { pairs[i] = new KeyValuePair<int, float>(index, pairs[i].Value + weight); return; }
                pairs.Add(new KeyValuePair<int, float>(index, weight));
            }
            Add(w.boneIndex0, w.weight0 * (1 - t)); Add(w.boneIndex1, w.weight1 * (1 - t));
            Add(w.boneIndex2, w.weight2 * (1 - t)); Add(w.boneIndex3, w.weight3 * (1 - t));
            Add(head, t);
            pairs.Sort((a, b) => b.Value.CompareTo(a.Value));
            float sum = 0; for (int i = 0; i < pairs.Count && i < 4; i++) sum += pairs[i].Value;
            var result = new BoneWeight();
            if (sum <= 0) { result.boneIndex0 = head; result.weight0 = 1; return result; }
            if (pairs.Count > 0) { result.boneIndex0 = pairs[0].Key; result.weight0 = pairs[0].Value / sum; }
            if (pairs.Count > 1) { result.boneIndex1 = pairs[1].Key; result.weight1 = pairs[1].Value / sum; }
            if (pairs.Count > 2) { result.boneIndex2 = pairs[2].Key; result.weight2 = pairs[2].Value / sum; }
            if (pairs.Count > 3) { result.boneIndex3 = pairs[3].Key; result.weight3 = pairs[3].Value / sum; }
            return result;
        }
    }
}
