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
                Gizmos.color = new Color(0.95f, 0.35f, 0.75f, 0.18f);
                Gizmos.DrawCube(c.center, c.size);
                Gizmos.color = new Color(0.95f, 0.35f, 0.75f, 0.9f);
                Gizmos.DrawWireCube(c.center, c.size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
