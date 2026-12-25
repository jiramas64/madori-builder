using UnityEngine;

namespace MadoriBuilder
{
    /// <summary>自動生成された家のルートを示す目印。アップロード時には取り除かれる。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public class MadoriRoot : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        public ScriptableObject plan;
    }
}
