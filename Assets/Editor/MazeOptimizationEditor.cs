using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class MazeOptimizationEditor
{
    private const string ScenePath = "Assets/Scenes/LogicScene main.unity";
    private const string Folder = "Assets/Meshes/OptimizedMaze";
    private const string Report = "Temp/MazeOptimization.result";
    private static bool baking;
    private static GameObject mazeDuringBake;
    private static bool mazeWasActive;
    private static MeshRenderer[] bakeWalls;
    private static Vector3[] wallScales;
    static MazeOptimizationEditor()
    {
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += CancelBake;
        EditorApplication.quitting += CancelBake;
        EditorApplication.playModeStateChanged += state => { if(state==PlayModeStateChange.ExitingEditMode)CancelBake(); };
    }
    private static void Tick()
    {
        if (baking)
        {
            if (StaticOcclusionCulling.isRunning) return;
            baking = false;
            RestoreBakeWalls();
            mazeDuringBake.SetActive(mazeWasActive);
            EditorSceneManager.SaveScene(mazeDuringBake.scene);
            string dataPath=Path.ChangeExtension(mazeDuringBake.scene.path,null)+"/OcclusionCullingData.asset";
            File.AppendAllText(Report, "\nOcclusion bake finished: " + (File.Exists(dataPath)?new FileInfo(dataPath).Length:0) + " bytes.\n");
        }
    }
    public static GameObject Maze()
    {
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.isLoaded) throw new InvalidOperationException("Open LogicScene main before preparing its maze.");
        return scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Single(t=>t.name.Trim()=="Pillow Fort Maze").gameObject;
    }
    private static bool Eligible(MeshRenderer r, Transform root)
    {
        if (!r.enabled || (!r.name.EndsWith("Pillow", StringComparison.Ordinal) && r.name != "Wall Core")) return false;
        if (r.GetComponent<MeshFilter>()?.sharedMesh == null || r.lightmapIndex >= 0 || r.realtimeLightmapIndex >= 0) return false;
        if (r.GetComponent<MeshFilter>().sharedMesh.subMeshCount != 1 || r.sharedMaterials.Length != 1 || r.sharedMaterial == null || r.sharedMaterial.renderQueue >= 2450) return false;
        if (r.HasPropertyBlock() || r.GetComponentInParent<LODGroup>(true) != null) return false;
        for (var t = r.transform; t != root; t = t.parent)
        {
            if (t == null || !t.gameObject.activeSelf || t.GetComponent<Animator>() != null || t.GetComponent<Rigidbody>() != null || t.GetComponents<MonoBehaviour>().Length > 0) return false;
        }
        return true;
    }
    [MenuItem("Tools/Christmas/Rebuild Maze Geometry and Colliders")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play mode first.");
        if (baking || StaticOcclusionCulling.isRunning) throw new InvalidOperationException("Wait for the occlusion bake to finish.");
        var maze=Maze();
        // A second run restores original renderers before replacing generated meshes.
        foreach(var old in maze.GetComponentsInChildren<MazeBakedGeometry>(true))
        {
            if(old.sources!=null)foreach(var r in old.sources)if(r!=null)r.enabled=true;
            if(old.instancedSources!=null)for(int i=0;i<old.instancedSources.Length;i++)
            {
                var r=old.instancedSources[i]; if(r==null)continue;
                r.sharedMaterial=old.originalMaterials[i];
                GameObjectUtility.SetStaticEditorFlags(r.gameObject,(StaticEditorFlags)old.originalFlags[i]);
            }
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        if(!AssetDatabase.IsValidFolder(Folder)) { if(!AssetDatabase.IsValidFolder("Assets/Meshes"))AssetDatabase.CreateFolder("Assets","Meshes"); AssetDatabase.CreateFolder("Assets/Meshes","OptimizedMaze"); }
        var candidates=maze.GetComponentsInChildren<MeshRenderer>(true).Where(r=>Eligible(r,maze.transform)).OrderBy(r=>r.GetInstanceID()).ToArray();
        // Dense repeated meshes must stay shared: combining them would duplicate
        // hundreds of millions of triangles and exhaust low-end GPU memory.
        var rs=candidates.Where(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount<1000).ToArray();
        var root=new GameObject("Baked maze geometry"); root.transform.SetParent(maze.transform,false);
        var marker=root.AddComponent<MazeBakedGeometry>(); marker.sources=rs;
        marker.instancedSources=candidates.Except(rs).ToArray();
        marker.originalMaterials=marker.instancedSources.Select(r=>r.sharedMaterial).ToArray();
        marker.originalFlags=marker.instancedSources.Select(r=>(int)GameObjectUtility.GetStaticEditorFlags(r.gameObject)).ToArray();
        int materialIndex=0;
        foreach(var group in marker.instancedSources.GroupBy(r=>r.sharedMaterial))
        {
            string path=Folder+"/InstancedMaterial"+(materialIndex++)+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null){material=new Material(group.Key);AssetDatabase.CreateAsset(material,path);}
            else EditorUtility.CopySerialized(group.Key,material);
            material.name=Path.GetFileNameWithoutExtension(path);material.enableInstancing=true;EditorUtility.SetDirty(material);
            foreach(var r in group)
            {
                r.sharedMaterial=material;
                // Static batching takes priority over instancing and duplicates meshes.
                var flags=GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                flags=(flags&~StaticEditorFlags.BatchingStatic&~StaticEditorFlags.OccluderStatic)|StaticEditorFlags.OccludeeStatic;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject,flags);
            }
        }
        // Three-metre cells keep culling granular; preserve material and renderer settings.
        var groups=rs.GroupBy(r=>new {x=Mathf.FloorToInt(r.bounds.center.x/3), z=Mathf.FloorToInt(r.bounds.center.z/3), material=r.sharedMaterial,
            r.shadowCastingMode,r.receiveShadows,r.lightProbeUsage,r.reflectionProbeUsage,r.probeAnchor,layer=r.gameObject.layer,r.sortingLayerID,r.sortingOrder,wall=r.name=="Wall Core"});
        int index=0; long triangles=0;
        var combinedSources=new List<MeshRenderer>();
        foreach(var group in groups)
        {
            if(group.Count()<2)continue;
            var first=group.First(); var go=new GameObject("Maze chunk "+index.ToString("D3"));
            go.transform.SetParent(root.transform,false); go.layer=group.Key.layer;
            go.transform.position=new Vector3(group.Key.x*3,0,group.Key.z*3); go.transform.rotation=Quaternion.identity; go.transform.localScale=Vector3.one;
            var combinations=group.Select(r=>new CombineInstance {mesh=r.GetComponent<MeshFilter>().sharedMesh,subMeshIndex=0,transform=go.transform.worldToLocalMatrix*r.localToWorldMatrix}).ToArray();
            var mesh=new Mesh {name=go.name,indexFormat=IndexFormat.UInt32}; mesh.CombineMeshes(combinations,true,true,false);
            triangles+=(long)mesh.GetIndexCount(0)/3;
            string path=Folder+"/Chunk"+index.ToString("D3")+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing!=null){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;EditorUtility.SetDirty(mesh);}else AssetDatabase.CreateAsset(mesh,path);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>(); EditorUtility.CopySerialized(first,renderer);
            renderer.enabled=true;
            var flags=StaticEditorFlags.BatchingStatic|StaticEditorFlags.OccludeeStatic;
            // Only solid wall cores act as occluders; pillow gaps stay visible.
            if(group.Key.wall)flags|=StaticEditorFlags.OccluderStatic;
            GameObjectUtility.SetStaticEditorFlags(go,flags);
            foreach(var r in group)r.enabled=false;
            combinedSources.AddRange(group);
            index++;
        }
        marker.sources=combinedSources.ToArray();
        long sourceTriangles=marker.sources.Sum(r=>(long)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3);
        if(triangles!=sourceTriangles)throw new InvalidOperationException("Combined triangle count differs from source geometry.");
        int repaired=0;
        foreach(var repair in maze.GetComponentsInChildren<MazeDecorCollisions>(true))
        {
            repaired+=repair.PrepareColliders(); repair.MarkPreparedInEditor(); EditorUtility.SetDirty(repair);
        }
        foreach(var component in maze.GetComponentsInChildren<Component>(true))
            if(component is MeshRenderer || component is MeshCollider || component is MeshFilter)
                if(PrefabUtility.IsPartOfPrefabInstance(component))PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        foreach(var r in candidates)if(PrefabUtility.IsPartOfPrefabInstance(r.gameObject))PrefabUtility.RecordPrefabInstancePropertyModifications(r.gameObject);
        // Baked maze occluders only apply during the maze, never during the house sequence.
        var camera=Camera.main; if(camera!=null){camera.useOcclusionCulling=false;EditorUtility.SetDirty(camera);}
        EditorSceneManager.MarkSceneDirty(maze.scene); AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(maze.scene);
        File.WriteAllText(Report,$"Combined {marker.sources.Length} lightweight renderers into {index} chunks. Triangles preserved: {triangles}.\nEnabled shared-mesh instancing on {marker.instancedSources.Length} dense pillow renderers with {materialIndex} maze-only materials.\nPrepared {repaired} decoration colliders.\n");
        foreach(var repair in maze.GetComponentsInChildren<MazeDecorCollisions>(true))
        {
            var colliders=repair.GetComponentsInChildren<MeshCollider>(true);
            File.AppendAllText(Report,$"Decoration mesh colliders: {colliders.Length}; assigned meshes: {colliders.Count(c=>c.sharedMesh!=null)}; empty: {colliders.Count(c=>c.sharedMesh==null)}.\n");
        }
    }
    [MenuItem("Tools/Christmas/Bake Maze Occlusion")]
    public static void BakeOcclusion()
    {
        if(EditorApplication.isPlaying || baking || StaticOcclusionCulling.isRunning)throw new InvalidOperationException("Bake occlusion in Edit mode when no other bake is running.");
        mazeDuringBake=Maze();mazeWasActive=mazeDuringBake.activeSelf;
        if(mazeDuringBake.GetComponentInChildren<MazeBakedGeometry>(true)==null)throw new InvalidOperationException("Build maze geometry before baking occlusion.");
        // Save the authored scene before temporary bake-only changes, so an
        // interrupted editor cannot leave smaller gameplay colliders on disk.
        EditorSceneManager.SaveScene(mazeDuringBake.scene);
        mazeDuringBake.SetActive(true);
        // Existing solid wall cores sit inside the pillow walls. They are bake-only
        // occluders, never visible render geometry or additional physics colliders.
        bakeWalls=mazeDuringBake.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name=="Wall Core"&&!r.enabled).ToArray();
        wallScales=bakeWalls.Select(r=>r.transform.localScale).ToArray();
        for(int i=0;i<bakeWalls.Length;i++)
        {
            var wall=bakeWalls[i]; wall.enabled=true;
            // Inset the bake geometry so narrow gaps between rounded pillows
            // never get treated as a fully sealed box. Restore physics transforms afterwards.
            wall.transform.localScale=Vector3.Scale(wallScales[i],new Vector3(.6f,.7f,.6f));
            GameObjectUtility.SetStaticEditorFlags(wall.gameObject,StaticEditorFlags.OccluderStatic);
        }
        // The maze walls are small; use tighter bake thresholds than Unity's defaults.
        var occlusion=typeof(StaticOcclusionCulling);
        occlusion.GetProperty("smallestOccluder",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)?.SetValue(null,.5f);
        occlusion.GetProperty("smallestHole",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)?.SetValue(null,.1f);
        occlusion.GetProperty("backfaceThreshold",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)?.SetValue(null,100f);
        try { baking=StaticOcclusionCulling.GenerateInBackground(); }
        catch { RestoreBakeWalls();mazeDuringBake.SetActive(mazeWasActive);throw; }
        if(!baking){RestoreBakeWalls();mazeDuringBake.SetActive(mazeWasActive);EditorSceneManager.SaveScene(mazeDuringBake.scene);throw new InvalidOperationException("Could not start occlusion bake.");}
        File.AppendAllText(Report,"Occlusion bake started.\n");
    }
    private static void CancelBake()
    {
        if(!baking)return;
        StaticOcclusionCulling.Cancel();baking=false;
        RestoreBakeWalls();
        if(mazeDuringBake!=null){mazeDuringBake.SetActive(mazeWasActive);EditorSceneManager.SaveScene(mazeDuringBake.scene);}
    }
    private static void RestoreBakeWalls()
    {
        if(bakeWalls==null)return;
        for(int i=0;i<bakeWalls.Length;i++)if(bakeWalls[i]!=null)
        {
            bakeWalls[i].enabled=false;
            bakeWalls[i].transform.localScale=wallScales[i];
        }
    }
}
