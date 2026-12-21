using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Network > Build Network Prefabs: makes the online co-op prefabs in <c>Assets/Resources/Net/</c>:
/// <c>NetPlayer</c> (NetworkObject + owner-authoritative NetworkTransform + <see cref="NetPlayer"/> + the astronaut
/// model with the player's Animator controller, shown for other players) and <c>NetworkManager</c>
/// (NetworkManager + UnityTransport, player prefab = NetPlayer, scene management off, prefab list
/// <c>NetPrefabs</c>). <see cref="NetSession"/> instantiates the NetworkManager prefab at runtime.
/// </summary>
public static class NetworkBuilder
{
    const string Folder = "Assets/Resources/Net";
    const string PlayerPath = Folder + "/NetPlayer.prefab";
    const string ManagerPath = Folder + "/NetworkManager.prefab";
    const string ListPath = Folder + "/NetPrefabs.asset";
    const string ModelPath = "Assets/MeshyImports/Astronaut_Remeshed_35k_20261130_145443/Meshy_AI_Astronaut_Remeshed_35k_20261130_animated_mixamo_Sabit.fbx";
    const string ControllerPath = "Assets/Animations/Astronaut.controller";

    [MenuItem("Tools/Network/Build Network Prefabs")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder);
        var player = BuildPlayer();
        BuildManager(player);
        AssetDatabase.SaveAssets();
        Debug.Log("[NetworkBuilder] Network prefabs built in " + Folder);
    }

    static GameObject BuildPlayer()
    {
        var root = new GameObject("NetPlayer");
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
        nt.Interpolate = true;
        nt.InLocalSpace = false;
        var np = root.AddComponent<NetPlayer>();

        // the same astronaut as Main Char (same scale), animated by NetPlayer from the mirrored values
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        GameObject model = modelAsset != null ? (GameObject)PrefabUtility.InstantiatePrefab(modelAsset) : new GameObject("Model");
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        var mainChar = GameObject.Find("Main Char");
        model.transform.localScale = mainChar != null ? mainChar.transform.localScale : Vector3.one * 0.23f;
        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

        var so = new SerializedObject(np);
        so.FindProperty("animator").objectReferenceValue = animator;
        so.FindProperty("model").objectReferenceValue = model;
        so.ApplyModifiedPropertiesWithoutUndo();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static void BuildManager(GameObject player)
    {
        var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(ListPath);
        if (list == null)
        {
            list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(list, ListPath);
        }
        if (!list.Contains(player)) list.Add(new NetworkPrefab { Prefab = player });
        EditorUtility.SetDirty(list);

        var go = new GameObject("NetworkManager");
        var nm = go.AddComponent<NetworkManager>();
        var transport = go.AddComponent<UnityTransport>();
        nm.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            PlayerPrefab = player,
            EnableSceneManagement = false,
            ConnectionApproval = false,
        };
        nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
        nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);
        nm.RunInBackground = true;
        PrefabUtility.SaveAsPrefabAsset(go, ManagerPath);
        Object.DestroyImmediate(go);
    }
}
