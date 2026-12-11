using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Wires Jackdwh's contour-cut Acrylic_Panel and Illustration_Plane meshes from
    /// jackdwh_acrylic_standee.obj into PF_JackdwhStandee.prefab.
    /// </summary>
    [InitializeOnLoad]
    public sealed class CreateJackdwhStandeeAssets : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/Standees/Jackdwh";
        private const string ObjPath = Folder + "/jackdwh_acrylic_standee.obj";
        private const string PrefabPath = Folder + "/PF_JackdwhStandee.prefab";

        static CreateJackdwhStandeeAssets()
        {
            EditorApplication.delayCall += EnsurePrefabMeshes;
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (importedAssets == null)
            {
                return;
            }

            for (int i = 0; i < importedAssets.Length; i++)
            {
                if (string.Equals(importedAssets[i], ObjPath, System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(importedAssets[i], PrefabPath, System.StringComparison.OrdinalIgnoreCase))
                {
                    EditorApplication.delayCall += EnsurePrefabMeshes;
                    break;
                }
            }
        }

        [MenuItem("Tools/Project Art of All/Rebuild Jackdwh Standee Prefab")]
        public static void RebuildPrefab()
        {
            ApplyMeshes(forceLog: true);
        }

        private static void EnsurePrefabMeshes()
        {
            ApplyMeshes(forceLog: false);
        }

        private static void ApplyMeshes(bool forceLog)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                return;
            }

            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(ObjPath);
            Mesh acrylicMesh = FindMesh(subAssets, "Acrylic_Panel");
            Mesh printMesh = FindMesh(subAssets, "Illustration_Plane");
            if (acrylicMesh == null || printMesh == null)
            {
                if (forceLog)
                {
                    Debug.LogWarning("[JackdwhStandee] Contour OBJ meshes not found at " + ObjPath);
                }

                return;
            }

            Transform acrylicNode = prefab.transform.Find("Acrylic_Panel");
            Transform printNode = prefab.transform.Find("Illustration_Plane");
            MeshFilter acrylicFilter = acrylicNode != null ? acrylicNode.GetComponent<MeshFilter>() : null;
            MeshFilter printFilter = printNode != null ? printNode.GetComponent<MeshFilter>() : null;
            if (acrylicFilter != null && printFilter != null &&
                acrylicFilter.sharedMesh == acrylicMesh &&
                printFilter.sharedMesh == printMesh)
            {
                return;
            }

            GameObject instance = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform instAcrylic = instance.transform.Find("Acrylic_Panel");
                Transform instPrint = instance.transform.Find("Illustration_Plane");
                if (instAcrylic != null)
                {
                    MeshFilter mf = instAcrylic.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        mf.sharedMesh = acrylicMesh;
                    }
                }

                if (instPrint != null)
                {
                    MeshFilter mf = instPrint.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        mf.sharedMesh = printMesh;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[JackdwhStandee] Updated PF_JackdwhStandee.prefab with contour-cut meshes.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(instance);
            }
        }

        private static Mesh FindMesh(Object[] assets, string targetName)
        {
            if (assets == null)
            {
                return null;
            }

            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh mesh &&
                    mesh.name.IndexOf(targetName, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return mesh;
                }
            }

            return null;
        }
    }
}
