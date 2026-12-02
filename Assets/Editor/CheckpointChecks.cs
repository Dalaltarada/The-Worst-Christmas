#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Fungus;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityStandardAssets.Characters.FirstPerson;
using Object = UnityEngine.Object;

// These checks run against the real scenes using an isolated checkpoint slot.
[InitializeOnLoad]
public static class CheckpointChecks
{
    private static IEnumerator run;
    private static double deadline;
    private static readonly List<string> results = new List<string>();
    private const string Request = "Temp/CheckpointChecks.request";
    private const string Report = "Temp/CheckpointChecks.txt";
    static CheckpointChecks() { EditorApplication.update += Tick; }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (run != null)
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Checkpoint test timed out.");
                if (!run.MoveNext()) { run = null; Write("PASS: all checkpoint checks completed"); EditorApplication.isPlaying = false; }
                return;
            }
            if (EditorApplication.isPlaying && SessionState.GetBool("CheckpointChecks.Run", false))
            {
                SessionState.SetBool("CheckpointChecks.Run", false);
                results.Clear(); deadline = EditorApplication.timeSinceStartup + 180;
                run = Check();
                return;
            }
            if (!File.Exists(Request) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string command = File.ReadAllText(Request).Trim(); File.Delete(Request);
            if (command == "inspect") Inspect();
            else if (command == "run") Run();
            else if (command == "repair-lighting") RepairLighting();
        }
        catch (Exception e)
        {
            run = null; Write("FAIL: " + e);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        }
    }

    [MenuItem("Tools/Checkpoints/Run Save and Continue Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        // Preserve authored edits before opening either build scene.
        EditorSceneManager.SaveOpenScenes();
        if (SceneManager.GetActiveScene().path != GameSave.FirstScene) EditorSceneManager.OpenScene(GameSave.FirstScene);
        File.WriteAllText(Report, "Starting checkpoint checks...\n");
        SessionState.SetBool("CheckpointChecks.Run", true);
        EditorApplication.isPlaying = true;
    }

    private static void RepairLighting()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != GameSave.FirstScene) throw new Exception("Open LogicScene main before repairing lighting.");
        var source = Lightmapping.lightingDataAsset;
        if (source == null) throw new Exception("No lighting asset assigned.");
        const string destination = "Assets/Scenes/LogicScene main/LightingData.asset";
        if (AssetDatabase.LoadAssetAtPath<LightingDataAsset>(destination) == null && !AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), destination))
            throw new Exception("Could not make a scene-specific lighting asset.");
        var ownLighting = AssetDatabase.LoadAssetAtPath<LightingDataAsset>(destination);
        var serialized = new SerializedObject(ownLighting);
        serialized.FindProperty("m_Scene").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ownLighting);
        AssetDatabase.SaveAssets();
        Lightmapping.lightingDataAsset = ownLighting;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Inspect();
    }

    private static void Inspect()
    {
        var scene = SceneManager.GetActiveScene();
        var objects = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        var lines = new List<string> { scene.path + " dirty=" + scene.isDirty, "Objects: " + objects.Length };
        var lighting = Lightmapping.lightingDataAsset;
        lines.Add("Lighting asset: " + AssetDatabase.GetAssetPath(lighting));
        if (lighting != null)
        {
            var so = new SerializedObject(lighting); var it = so.GetIterator();
            while (it.NextVisible(true)) if (it.depth < 2)
                lines.Add(it.propertyPath + " type=" + it.propertyType + (it.propertyType == SerializedPropertyType.ObjectReference ? " value=" + AssetDatabase.GetAssetPath(it.objectReferenceValue) : ""));
            foreach (var p in lighting.GetType().GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (p.Name.Contains("alid") || p.Name.Contains("cene")) try { lines.Add(p.Name + "=" + p.GetValue(lighting)); } catch { }
        }
        lines.Add("Save path=" + GameSave.SavePath);
        foreach (var t in objects.Where(t => t.name.Trim().Equals("save boxes", StringComparison.OrdinalIgnoreCase)))
            foreach (var c in t.GetComponentsInChildren<BoxCollider>(true)) lines.Add("Save box " + c.name + " enabled=" + c.enabled + " active=" + c.gameObject.activeSelf + " trigger=" + c.isTrigger + " center=" + c.bounds.center);
        foreach (var t in objects)
        {
            foreach (var v in t.GetComponents<Variable>()) lines.Add("Variable " + v.GetType().Name + ": " + v.Key);
            var test = t.GetComponent<MazeTestingCheckpoint>();
            if (test != null) lines.Add("Maze test enabled=" + test.enabled + " shortcut=" + Field(test, "startAtMaze"));
        }
        File.WriteAllLines(Report, lines);
    }

    private static object Field(object target, string name)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new Exception("Missing test field " + target.GetType().Name + "." + name);
        return f.GetValue(target);
    }
    private static void Set(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new Exception("Missing test field " + name);
        f.SetValue(target, value);
    }
    private static T[] All<T>() where T : Component => SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); Write("PASS: " + message); }
    private static void Write(string value) { results.Add(value); File.WriteAllLines(Report, results); Debug.Log("[CheckpointChecks] " + value); }
    private static void StaticSet(string name, object value) => typeof(GameSave).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);
    private static int ReadInt(object target, string name) => (int)Field(target, name);

    private static IEnumerator Check()
    {
        StaticSet("TestSavePath", Path.GetFullPath("Temp/checkpoint-test.json"));
        foreach (string suffix in new[] { "", ".bak", ".tmp" }) if (File.Exists(GameSave.SavePath + suffix)) File.Delete(GameSave.SavePath + suffix);
        for (int i = 0; i < 10; i++) yield return null;
        // Enter the existing maze path; do not change authored testing settings.
        foreach (var block in All<Block>()) if (block.IsExecuting()) block.Stop();
        foreach (var intro in All<Intro>()) { intro.StopAllCoroutines(); intro.enabled = false; }
        foreach (var parents in All<ParentsArrival>()) { parents.StopAllCoroutines(); parents.enabled = false; }
        foreach (var bedtime in All<GoToBedTask>()) { bedtime.StopAllCoroutines(); bedtime.RestoreAfterBedtime(); }
        var santa = All<SantaArrival>().First();
        var beforeMazeSky = RenderSettings.ambientSkyColor;
        float beforeMazeReflection = RenderSettings.reflectionIntensity;
        var spots = All<Light>().Where(l => l.type == LightType.Spot).ToArray();
        var spotBrightness = spots.Select(l => l.intensity).ToArray();
        Assert(beforeMazeSky.maxColorComponent < .1f && beforeMazeReflection <= .28f, "new game starts with the dark environment baseline");
        Object.FindObjectOfType<GameSaveRunner>().StartCoroutine(santa.StartMazeTestingCheckpoint());
        while (ReadInt(santa, "checkpointPhase") != 10) yield return null;
        for (int i = 0; i < 5; i++) yield return null;
        Assert(Mathf.Abs(RenderSettings.ambientSkyColor.r - beforeMazeSky.r * .75f) < .0001f &&
            Mathf.Abs(RenderSettings.reflectionIntensity - beforeMazeReflection * .75f) < .0001f, "maze darkens the starting environment by a further 25 percent");
        Assert(spots.Select((light, i) => Mathf.Abs(light.intensity - spotBrightness[i]) < .0001f).All(v => v), "maze transition preserves every spotlight intensity");
        var player = All<FirstPersonController>().First();
        player.enabled = true; player.disableMovement = false; player.scriptedMovement = false;
        var torch = All<PickupItem>().First(p => p.heldTorchLight != null);
        var pickup = player.GetComponent<PickupController>();
        pickup.RestoreHeldItem(torch, true);
        torch.DisableTorch();
        var mailboxes = All<MailboxLetter>();
        Assert(mailboxes.Length > 1, "scene has multiple independent mailboxes");
        mailboxes[0].RestoreReadCheckpoint();
        var train = All<TrainJumpscareTrigger>().First(); Set(train, "triggered", true);
        var trigger = All<FungusDialogueTrigger>().First(); Set(trigger, "triggered", true); trigger.GetComponent<Collider>().enabled = false;
        var penguin = All<PenguinJumpscareTrigger>().First(); Set(penguin, "triggered", true); ((GameObject)Field(penguin, "penguin")).SetActive(false);
        var face = All<FaceMonsterEncounter>().First(); Set(face, "defeated", true); face.gameObject.SetActive(false);
        var stop = All<StopTorchTrigger>().First(); Set(stop, "triggered", true); stop.GetComponent<Collider>().enabled = false;
        var light = All<Light>().First(l => l != torch.heldTorchLight && l.type == LightType.Spot);
        light.intensity = 2.731f; light.range = 7.123f; light.color = new Color(.3f, .6f, .9f);
        RenderSettings.fogDensity = .04321f;
        player.CrouchImmediately();
        Camera.main.transform.localRotation = Quaternion.Euler(17, 0, 0);
        player.SynchronizeScriptedView();
        Vector3 position = player.transform.position;
        Quaternion view = Camera.main.transform.localRotation;
        string lightName = light.name;
        int saved = 0; GameSave.CheckpointSaved += () => saved++;
        Assert(All<AutosaveTrigger>().Length > 0, "save boxes are wired automatically");
        // Exercise a real physics entry into an authored save cube.
        foreach (var enemy in All<FaceMonsterEncounter>()) enemy.enabled = false;
        foreach (var enemy in All<ElfEncounter>()) enemy.enabled = false;
        var jack = All<JackInTheBoxInteraction>().First();
        var phaseField = jack.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
        phaseField.SetValue(jack, Enum.Parse(phaseField.FieldType, "Used"));
        Set(jack, "completed", true); Set(jack, "animationTime", 2.1f);
        var music = FungusManager.Instance.MusicManager;
        var musicClip = Resources.FindObjectsOfTypeAll<AudioClip>().First(c => c.length > 2);
        music.PlayMusic(musicClip, true, 0, .2f);
        var musicAudio = (AudioSource)Field(music, "audioSourceMusic");
        string musicName = musicClip.name;
        musicAudio.volume = .371f;
        var box = All<AutosaveTrigger>().First();
        var body = player.GetComponent<CharacterController>();
        body.enabled = false;
        player.transform.position = box.GetComponent<BoxCollider>().bounds.center + Vector3.up * .05f;
        body.enabled = true;
        Physics.SyncTransforms();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (saved == 0) yield return null;
        Assert(GameSave.HasSave, "physical entry into an authored save box writes a readable checkpoint");
        Write("INFO: checkpoint file bytes=" + new FileInfo(GameSave.SavePath).Length);
        var savedCheckpoint = (GameSave.Checkpoint)typeof(GameSave).GetMethod("ReadCheckpoint", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        position = savedCheckpoint.position;
        int count = saved;
        box.SendMessage("OnTriggerEnter", player.GetComponent<CharacterController>());
        Assert(saved == count, "overlapping player colliders do not duplicate a checkpoint");
        musicAudio.Stop();
        SceneManager.LoadScene(GameSave.MenuScene);
        for (int i = 0; i < 3; i++) yield return null;
        Assert(GameSave.ContinueGame(), "Main Menu Continue accepts the saved gameplay scene");
        while (GameSave.IsRestoring) yield return null;
        player = All<FirstPersonController>().First();
        float settleUntil = Time.realtimeSinceStartup + 2.5f;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;
        Assert(Vector3.ProjectOnPlane(player.transform.position - position, Vector3.up).magnitude < .03f, "maze position remains correct AFTER startup coroutines finish");
        Assert(Quaternion.Angle(Camera.main.transform.localRotation, view) < .1f, "camera pitch survives a scene reload");
        Assert(player.IsCrouching, "crouch state survives a scene reload");
        torch = player.GetComponent<PickupController>().HeldItem;
        Assert(torch != null && torch.TorchDisabled && !torch.heldTorchLight.enabled, "held torch and permanent shutoff survive Continue");
        Assert((bool)Field(All<TrainJumpscareTrigger>().First(), "triggered"), "train scare remains consumed");
        Assert((bool)Field(All<PenguinJumpscareTrigger>().First(), "triggered"), "penguin scare remains consumed");
        Assert((bool)Field(All<FungusDialogueTrigger>().First(), "triggered"), "dialogue trigger remains consumed");
        Assert(All<FaceMonsterEncounter>().First().IsDefeated && !All<FaceMonsterEncounter>().First().gameObject.activeSelf, "defeated monster stays gone");
        mailboxes = All<MailboxLetter>();
        Assert((bool)Field(mailboxes[0], "collected") && !(bool)Field(mailboxes[1], "collected"), "only the read mailbox is consumed");
        light = All<Light>().First(l => l.name == lightName && Mathf.Abs(l.range - 7.123f) < .001f);
        Assert(Mathf.Abs(light.intensity - 2.731f) < .001f && Mathf.Abs(RenderSettings.fogDensity - .04321f) < .00001f, "spotlight and maze fog restore exactly");
        Assert((bool)Field(All<JackInTheBoxInteraction>().First(), "completed"), "opened jack-in-the-box remains consumed");
        musicAudio = (AudioSource)Field(FungusManager.Instance.MusicManager, "audioSourceMusic");
        Assert(musicAudio.clip != null && musicAudio.clip.name == musicName && musicAudio.isPlaying && Mathf.Abs(musicAudio.volume - .371f) < .001f, "Fungus music and volume resume through the main menu");
        // Save a live, partly charged pursuit separately from the permanently dead torch.
        torch.GetType().GetField("<TorchDisabled>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(torch, false);
        torch.heldTorchLight.enabled = true;
        face = All<FaceMonsterEncounter>().Last();
        Set(face, "active", true); Set(face, "presses", 3);
        Set(face, "chargedLight", torch.heldTorchLight); Set(face, "normalIntensity", 1.5f); Set(face, "normalRange", 5f);
        Set(face, "lastPlayerTrailPosition", player.transform.position);
        ((Queue<Vector3>)Field(face, "pursuitTrail")).Enqueue(player.transform.position + Vector3.forward * 2);
        face.transform.position = player.transform.position + Vector3.right * 30;
        watch.Restart(); count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        Write("INFO: async save completion ms=" + watch.ElapsedMilliseconds + " main-thread snapshot ms=" + typeof(GameSaveRunner).GetProperty("LastCaptureMilliseconds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Object.FindObjectOfType<GameSaveRunner>()));
        Assert(GameSave.ContinueGame(), "live pursuit checkpoint loads");
        while (GameSave.IsRestoring) yield return null;
        face = All<FaceMonsterEncounter>().Last();
        player = All<FirstPersonController>().First();
        torch = player.GetComponent<PickupController>().HeldItem;
        Assert((bool)Field(face, "active") && ReadInt(face, "presses") == 3 && ((Queue<Vector3>)Field(face, "pursuitTrail")).Count > 0,
            "detected monster retains charge progress and its distant pursuit trail");
        Assert(torch != null && !torch.TorchDisabled && torch.heldTorchLight.enabled, "lit working torch restores independently of permanent shutoff");
        face.ChargeTorch();
        Assert(ReadInt(face, "presses") == 3, "restored distant monster still rejects E charging");
        // Backup recovery exercises a real truncated primary file.
        count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        while (!File.Exists(GameSave.SavePath + ".bak")) yield return null;
        string good = File.ReadAllText(GameSave.SavePath);
        File.WriteAllText(GameSave.SavePath, "{truncated");
        Assert(GameSave.HasSave, "corrupt primary falls back to the previous complete save");
        File.WriteAllText(GameSave.SavePath, good);
        // Check the house before maze activation, including ambient sky-probe lighting.
        santa = All<SantaArrival>().First(); santa.StopAllCoroutines();
        Set(santa, "checkpointPhase", 0); Set(santa, "started", false); Set(santa, "nightStarted", false);
        ((GameObject)Field(santa, "mainArea")).SetActive(true);
        ((GameObject)Field(santa, "pillowFortMaze")).SetActive(false);
        for (int i = 0; i < 8; i++) yield return null;
        foreach (var b in All<Block>()) if (b.IsExecuting()) b.Stop();
        foreach (var dialog in All<SayDialog>()) dialog.gameObject.SetActive(false);
        player.disableMovement = true;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.21f, .32f, .43f);
        RenderSettings.ambientEquatorColor = new Color(.15f, .12f, .09f);
        RenderSettings.ambientGroundColor = new Color(.04f, .03f, .02f);
        RenderSettings.ambientIntensity = .63f;
        RenderSettings.reflectionIntensity = .47f;
        RenderSettings.fog = false;
        var ambientProbe = RenderSettings.ambientProbe;
        ambientProbe[0, 0] = .4567f; RenderSettings.ambientProbe = ambientProbe;
        var houseLight = All<Light>().First(l => l.isActiveAndEnabled && l.type == LightType.Point && l != torch.heldTorchLight);
        houseLight.intensity = 3.217f;
        string houseLightName = houseLight.name;
        // Trilight regenerates its SH coefficients from the three ambient colors.
        // Compare the settled lighting, not a coefficient Unity itself immediately replaces.
        settleUntil = Time.realtimeSinceStartup + .5f;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;
        float expectedProbe = RenderSettings.ambientProbe[0, 0];
        count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        Assert(GameSave.ContinueGame(), "pre-maze house checkpoint loads");
        while (GameSave.IsRestoring) yield return null;
        settleUntil = Time.realtimeSinceStartup + 2.5f;
        while (Time.realtimeSinceStartup < settleUntil) yield return null;
        santa = All<SantaArrival>().First();
        Assert(((GameObject)Field(santa, "mainArea")).activeSelf && !((GameObject)Field(santa, "pillowFortMaze")).activeSelf, "house and maze activation restore independently");
        Assert(RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Trilight &&
            Mathf.Abs(RenderSettings.ambientIntensity - .63f) < .001f && Mathf.Abs(RenderSettings.reflectionIntensity - .47f) < .001f &&
            Vector4.Distance(RenderSettings.ambientSkyColor, new Color(.21f, .32f, .43f)) < .001f && !RenderSettings.fog,
            "house ambient colors, intensity, reflections and fog survive delayed startup");
        Assert(Mathf.Abs(RenderSettings.ambientProbe[0, 0] - expectedProbe) < .001f, "ambient sky-probe lighting is restored");
        Assert(All<Light>().Any(l => l.name == houseLightName && Mathf.Abs(l.intensity - 3.217f) < .001f), "pre-maze point-light intensity restores");
        Assert(Lightmapping.lightingDataAsset != null && (bool)typeof(LightingDataAsset).GetProperty("isValid", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(Lightmapping.lightingDataAsset), "main scene has a valid scene-bound lighting asset");
        SceneManager.LoadScene("Assets/Scenes/ending.unity");
        for (int i = 0; i < 12; i++) yield return null;
        // Drive only the stable ending checkpoints; skip dialogue with its own completion callback.
        var ending = All<EndingSequence>().First();
        foreach (var b in All<Block>()) if (b.IsExecuting()) b.Stop();
        ending.StopAllCoroutines();
        Set(ending, "stage", 1); Set(ending, "wakingInBed", true); Set(ending, "watchingMom", false);
        ending.OnCheckpointRestored();
        player = All<FirstPersonController>().First();
        player.enabled = true; player.disableMovement = false;
        foreach (var d in All<DoorInteractable>()) { d.StopAllCoroutines(); Set(d, "isAnimating", false); }
        count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        Assert(GameSave.ContinueGame(), "Continue accepts an ending bed checkpoint");
        while (GameSave.IsRestoring) yield return null;
        ending = All<EndingSequence>().First();
        Assert(ReadInt(ending, "stage") == 1 && !All<FirstPersonController>().First().GetComponent<CharacterController>().enabled &&
            ((UnityEngine.UI.Text)Field(ending, "prompt")).text == "Press E to get up", "ending bed pose and E-to-get-up prompt restore");
        Set(ending, "stage", 4); Set(ending, "wakingInBed", false); ending.OnCheckpointRestored();
        var endingDoor = (DoorInteractable)Field(ending, "door");
        endingDoor.OpenFromScript();
        while (endingDoor.IsAnimating) yield return null;
        Quaternion doorRotation = endingDoor.transform.rotation;
        count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        Assert(GameSave.ContinueGame(), "Continue accepts an ending present checkpoint");
        while (GameSave.IsRestoring) yield return null;
        ending = All<EndingSequence>().First();
        Assert(ReadInt(ending, "stage") == 4 && All<EndingPresent>().Any(p => p.enabled), "ending resumes at the present without replaying morning dialogue");
        endingDoor = (DoorInteractable)Field(ending, "door");
        Assert(endingDoor.IsOpen && Quaternion.Angle(endingDoor.transform.rotation, doorRotation) < .01f, "open door restores its hinge and exact rotation");
        endingDoor.CloseFromScript();
        while (endingDoor.IsAnimating) yield return null;
        Assert(endingDoor.IsFullyClosed, "restored door can close normally");
        // Final reveal must recreate its runtime presentation without the Santa scare.
        Set(ending, "stage", 6); ending.OnCheckpointRestored();
        count = saved; GameSave.SaveCheckpoint();
        while (saved == count) yield return null;
        Assert(GameSave.ContinueGame(), "final reveal checkpoint loads");
        while (GameSave.IsRestoring) yield return null;
        ending = All<EndingSequence>().First();
        var heldBall = (GameObject)Field(ending, "ball");
        Assert(ReadInt(ending, "stage") == 6 && heldBall.activeInHierarchy && heldBall.transform.IsChildOf(Camera.main.transform), "final crystal ball is rebuilt in hand without replaying the peek");
        GameSave.StartNewGame();
        for (int i = 0; i < 2; i++) yield return null;
        Assert(!GameSave.HasSave && SceneManager.GetActiveScene().path == GameSave.FirstScene, "New Game clears only the test slot and loads LogicScene main");
    }
}
#endif
