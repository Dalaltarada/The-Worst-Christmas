using System;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

// Editor regression check: real physics queries and route following around a wall.
public static class MazeNavigationChecks
{
    [MenuItem("Tools/Christmas/Verify Enemy Pathfinding")]
    public static void Navigation()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Run the navigation check in Edit mode.");
        var elf=new GameObject("Navigation test elf");var player=new GameObject("Navigation test player");var wall=new GameObject("Navigation test wall");
        var log=new List<string>();
        try
        {
            var origin=new Vector3(10000,100,10000);
            elf.transform.position=origin;player.transform.position=origin+Vector3.right*3;
            var nav=new ElfMazeNavigation(elf.transform,player.transform);
            if(nav.Direction(player.transform.position).x<2.9f)throw new Exception("Direct path failed");log.Add("Direct pursuit: passed");
            wall.transform.position=origin+new Vector3(1.5f,.35f,0);wall.AddComponent<BoxCollider>().size=new Vector3(.3f,2,2);Physics.SyncTransforms();
            if(nav.Clear(elf.transform.position,player.transform.position))throw new Exception("Wall detection failed");
            var frame=typeof(ElfMazeNavigation).GetField("budgetFrame",BindingFlags.Static|BindingFlags.NonPublic);
            var planning=typeof(ElfMazeNavigation).GetField("planning",BindingFlags.Instance|BindingFlags.NonPublic);
            int frames=0;Vector3 direction=Vector3.zero;var sw=Stopwatch.StartNew();
            do{frame.SetValue(null,-1);direction=nav.Direction(player.transform.position);frames++;}while((bool)planning.GetValue(nav)&&frames<500);
            if(direction.sqrMagnitude<.001f||!nav.Clear(elf.transform.position,elf.transform.position+direction.normalized*.1f))throw new Exception("Detour failed");
            log.Add($"Wall detour: passed ({frames} search slices; total {sw.Elapsed.TotalMilliseconds:F2}ms)");
            for(int i=0;i<300&&Vector3.Distance(elf.transform.position,player.transform.position)>.15f;i++)
            {
                frame.SetValue(null,-1);direction=nav.Direction(player.transform.position);float distance=Mathf.Min(.08f,direction.magnitude);
                var next=elf.transform.position+direction.normalized*distance;
                if(!nav.Clear(elf.transform.position,next))throw new Exception("Route crosses wall");elf.transform.position=next;
            }
            if(Vector3.Distance(elf.transform.position,player.transform.position)>.2f)throw new Exception("Did not reach target around wall");log.Add("Follow route around wall without penetration: passed");
            nav.ResetRoute();player.transform.position=elf.transform.position+Vector3.forward*2;
            if((bool)planning.GetValue(nav))throw new Exception("Reset left search active");
            if(nav.Direction(player.transform.position).z<1.9f)throw new Exception("Retarget failed");log.Add("Reset / retarget: passed");
            Debug.Log(string.Join("\n",log));
        }
        finally {UnityEngine.Object.DestroyImmediate(elf);UnityEngine.Object.DestroyImmediate(player);UnityEngine.Object.DestroyImmediate(wall);Physics.SyncTransforms();}
    }
}
