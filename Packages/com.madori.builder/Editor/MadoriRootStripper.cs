using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MadoriBuilder.EditorTools
{
    /// <summary>エディタ専用の目印をビルドに含めない。</summary>
    internal class MadoriRootStripper : IProcessSceneWithReport
    {
        public int callbackOrder => -1000;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null && Application.isPlaying) return;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (MadoriRoot m in root.GetComponentsInChildren<MadoriRoot>(true))
                    Object.DestroyImmediate(m);
        }
    }
}
