using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityStandardAssets.Characters.FirstPerson;

public static class FacePursuitChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);

    [MenuItem("Tools/Christmas/Verify Face Pursuit and Torch Range")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Run this check in Edit mode.");
        var faceObject = new GameObject("Face pursuit test");
        var playerObject = new GameObject("Face pursuit test player");
        var wall = new GameObject("Face pursuit test wall");
        var torchObject = new GameObject("Face pursuit test torch");
        float timeScale = Time.timeScale;
        try
        {
            Time.timeScale = 1;
            var origin = new Vector3(10000, 100, 10000);
            faceObject.transform.position = origin;
            playerObject.transform.position = origin + Vector3.right * .6f;
            var player = playerObject.AddComponent<FirstPersonController>();
            playerObject.GetComponent<CharacterController>().enabled = false;
            var face = faceObject.AddComponent<FaceMonsterEncounter>();
            var navigation = new ElfMazeNavigation(face.transform, player.transform);
            Set(face, "player", player); Set(face, "navigation", navigation);
            Set(face, "active", true); Set(face, "lastPlayerTrailPosition", player.transform.position);
            wall.transform.position = origin + new Vector3(1.5f, .35f, 0);
            wall.AddComponent<BoxCollider>().size = new Vector3(.3f, 2, 40);
            Physics.SyncTransforms();
            var method = typeof(FaceMonsterEncounter).GetMethod("PursuitDirection", Private);
            var budget = typeof(ElfMazeNavigation).GetField("budgetFrame", BindingFlags.Static | BindingFlags.NonPublic);
            var args = new object[1];
            Func<Vector3, Vector3> direction = position =>
            {
                player.transform.position = position;
                budget.SetValue(null, -1); args[0] = position;
                return (Vector3)method.Invoke(face, args);
            };
            // The player runs around a 40m wall. The enemy must retain the corner
            // trail even though the final target is beyond the local A* window.
            for (int i = 0; i <= 88; i++) direction(origin + new Vector3(.6f, 0, i * .25f));
            for (int i = 0; i <= 80; i++) direction(origin + new Vector3(.6f + i * .25f, 0, 22));
            for (int i = 88; i >= 0; i--) direction(origin + new Vector3(20.6f, 0, i * .25f));
            var target = player.transform.position;
            if (Vector3.Distance(face.transform.position, target) < 20 || navigation.Clear(face.transform.position, target))
                throw new Exception("Long-range obstruction setup is invalid.");
            for (int frame = 0; frame < 1400 && Vector3.Distance(face.transform.position, target) > .2f; frame++)
            {
                var move = direction(target); move.y = 0;
                var next = face.transform.position + move.normalized * Mathf.Min(.1f, move.magnitude);
                if (!navigation.Clear(face.transform.position, next)) throw new Exception("Pursuit tried to cross the wall.");
                face.transform.position = next;
            }
            if (Vector3.Distance(face.transform.position, target) > .2f) throw new Exception("Distant pursuit stopped before reaching the player.");

            face.transform.position = origin;
            var pickup = playerObject.AddComponent<PickupController>();
            torchObject.AddComponent<BoxCollider>().enabled = false;
            var item = torchObject.AddComponent<PickupItem>(); item.heldTorchLight = torchObject.AddComponent<Light>();
            Set(item, "isHeld", true); Set(pickup, "heldItem", item); Set(face, "pickup", pickup);
            player.transform.position = origin + Vector3.right * .6f;
            face.ChargeTorch();
            if (face.ChargeProgress <= 0) throw new Exception("Nearby E press was rejected.");
            float charge = face.ChargeProgress;
            player.transform.position = origin - Vector3.right * 10;
            face.ChargeTorch();
            if (face.ChargeProgress != charge) throw new Exception("Far-away E press was accepted.");
            player.transform.position = origin + Vector3.right * 3;
            face.ChargeTorch();
            if (face.ChargeProgress != charge) throw new Exception("E press through a wall was accepted.");
            Debug.Log("Face checks passed: persistent pursuit beyond 20m around a 40m wall; nearby E accepted; distant and obstructed E rejected.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(faceObject);
            UnityEngine.Object.DestroyImmediate(playerObject);
            UnityEngine.Object.DestroyImmediate(wall);
            UnityEngine.Object.DestroyImmediate(torchObject);
            Physics.SyncTransforms(); Time.timeScale = timeScale;
        }
    }
}
