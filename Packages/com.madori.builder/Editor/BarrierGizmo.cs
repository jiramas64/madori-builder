using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>見えない壁を、Sceneビューでだけ見えるようにする。</summary>
    internal static class BarrierGizmo
    {
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        private static void Draw(MadoriRoot root, GizmoType type)
        {
            Transform parent = root.transform.Find(WorldGenerator.BarrierRoot);
            if (parent == null) return;
            foreach (Transform t in parent)
            {
                if (!t.TryGetComponent(out BoxCollider c)) continue;
                Gizmos.matrix = t.localToWorldMatrix;
                (Vector3 center, Vector3 size) = (c.center, c.size);
                bool boundary = size.y > 100f;
                if (boundary)
                {
                    // 敷地境界は高すぎるので、地面から40mまでだけ描く
                    size.y = 40f;
                    center.y = 20f - t.localPosition.y;
                }
                Color color = boundary ? new Color(0.95f, 0.55f, 0.15f) : new Color(0.95f, 0.35f, 0.75f);
                color.a = boundary ? 0.08f : 0.18f;
                Gizmos.color = color;
                Gizmos.DrawCube(center, size);
                color.a = 0.9f;
                Gizmos.color = color;
                Gizmos.DrawWireCube(center, size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
