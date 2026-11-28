using System.IO;
using UnityEditor;
using UnityEngine;

// VNyan loads the asset named "vnyanitem" and expects its root to be called VNyanTemp.
public static class TouchCameraBuild
{
    public static void Build()
    {
        const string prefab = "Assets/VNyanTemp.prefab";
        GameObject go = new GameObject("VNyanTemp");
        go.AddComponent<TouchCamera.TouchCameraPlugin>();
        PrefabUtility.SaveAsPrefabAsset(go, prefab);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        AssetBundleBuild abb = new AssetBundleBuild
        {
            assetBundleName = "touchcamera",
            assetNames = new[] { prefab },
            addressableNames = new[] { "vnyanitem" }
        };
        Directory.CreateDirectory("AssetBundles");
        if (BuildPipeline.BuildAssetBundles("AssetBundles", new[] { abb }, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64) == null)
        {
            EditorApplication.Exit(2);
            return;
        }
        File.Copy("AssetBundles/touchcamera", "AssetBundles/TouchCamera.vnobj", true);
        EditorApplication.Exit(0);
    }
}
