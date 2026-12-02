using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Fungus;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityStandardAssets.Characters.FirstPerson;

[DefaultExecutionOrder(-32000)]
public sealed class GameSaveRunner : MonoBehaviour
{
    private SceneCheckpoint world;
    private FirstPersonController player;
    private bool requested, refreshed;
    private string stage;
    private float nextAttempt;
    private Task<string> writing;
    internal float LastCaptureMilliseconds { get; private set; }
    private ICheckpointParticipant[] participants = new ICheckpointParticipant[0];
    private Block[] blocks = new Block[0];

    private void OnEnable() => SceneManager.sceneLoaded += Loaded;
    private void OnDisable() => SceneManager.sceneLoaded -= Loaded;
    public void CancelSave() { requested = false; stage = null; }

    private void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive) return;
        StopAllCoroutines();
        CancelSave();
        refreshed = false;
        world = null;
        if (!GameSave.IsPlayableScene(scene.path)) { GameSave.IsRestoring = false; return; }
        var roots = scene.GetRootGameObjects();
        player = roots.SelectMany(r => r.GetComponentsInChildren<FirstPersonController>(true)).FirstOrDefault();
        if (player == null) { GameSave.ReportFailure("Cannot initialize saves: scene has no player."); return; }
        // Also supports new trigger cubes added beneath a save boxes parent later.
        foreach (var parent in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t.name.Trim().Equals("save boxes", StringComparison.OrdinalIgnoreCase)))
            foreach (var box in parent.GetComponentsInChildren<BoxCollider>(true))
            {
                box.isTrigger = true;
                if (box.GetComponent<AutosaveTrigger>() == null) box.gameObject.AddComponent<AutosaveTrigger>();
            }
        world = new SceneCheckpoint(scene);
        CacheParticipants();
        var checkpoint = GameSave.PendingRestore;
        if (checkpoint != null && checkpoint.scenePath == scene.path)
        {
            player.RestoredFromCheckpoint = true;
            Time.timeScale = 0;
            foreach (var shortcut in world.Components.OfType<MazeTestingCheckpoint>()) { shortcut.StopAllCoroutines(); shortcut.enabled = false; }
            if (checkpoint.world != null) world.PrepareRestore(checkpoint.world);
            else foreach (var start in world.Components.OfType<GameStarted>()) start.enabled = false;
            StartCoroutine(Restore(checkpoint));
        }
        else
        {
            StartCoroutine(WarmupRegistry());
            if (scene.name == "ending") RequestSave("ending-arrival");
        }
    }

    private IEnumerator WarmupRegistry()
    {
        yield return null;
        yield return null;
        yield return null;
        world.RefreshComponents(true);
        CacheParticipants();
        refreshed = true;
    }

    private void CacheParticipants()
    {
        participants = world.Components.OfType<ICheckpointParticipant>().ToArray();
        blocks = world.Components.OfType<Block>().ToArray();
    }

    public bool RequestSave(string checkpointStage)
    {
        if (GameSave.IsRestoring || world == null || player == null) return false;
        requested = true;
        if (!string.IsNullOrEmpty(checkpointStage)) stage = checkpointStage;
        TrySave();
        return true;
    }

    private void Update()
    {
        if (writing != null && writing.IsCompleted) FinishWriting();
        if (!requested || Time.unscaledTime < nextAttempt) return;
        nextAttempt = Time.unscaledTime + .25f;
        TrySave();
    }

    private bool SafeToSave()
    {
        if (GameSave.IsRestoring || player == null || !player.enabled || !player.gameObject.activeInHierarchy) return false;
        if (Time.timeScale <= 0 || SayDialog.IsConsumingPlayerInput) return false;
        foreach (var block in blocks) if (block != null && block.IsExecuting()) return false;
        foreach (var participant in participants)
        {
            var behaviour = participant as MonoBehaviour;
            if (behaviour != null && behaviour.isActiveAndEnabled && !participant.CanSaveCheckpoint) return false;
        }
        // Scripted movement without a resumable bed/Santa phase is transient.
        if (player.scriptedMovement) return false;
        return true;
    }

    private void TrySave()
    {
        if (!requested || writing != null || !SafeToSave()) return;
        try
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            world.RefreshComponents(!refreshed);
            if (!refreshed) { CacheParticipants(); refreshed = true; }
            var held = player.GetComponent<PickupController>()?.HeldItem;
            var checkpoint = new GameSave.Checkpoint { scenePath = world.Scene.path, stage = stage,
                savedUtcTicks = DateTime.UtcNow.Ticks, position = player.transform.position, yaw = player.transform.eulerAngles.y,
                heldItemId = world.Id(held), heldTorchOn = held != null && held.heldTorchLight != null && held.heldTorchLight.enabled && held.heldTorchLight.gameObject.activeSelf,
                world = world.Capture() };
            requested = false;
            LastCaptureMilliseconds = (float)timer.Elapsed.TotalMilliseconds;
            writing = GameSave.WriteCheckpointAsync(checkpoint);
        }
        catch (Exception e) { requested = false; GameSave.ReportFailure("Checkpoint capture failed: " + e); }
    }

    internal void FinishWriting()
    {
        if (writing == null) return;
        string error;
        try { error = writing.GetAwaiter().GetResult(); }
        catch (Exception e) { error = "Checkpoint was not saved: " + e.Message; }
        writing = null;
        if (error == null) GameSave.NotifyWritten();
        else GameSave.ReportFailure(error);
    }

    private void OnApplicationQuit() => FinishWriting();

    private IEnumerator Restore(GameSave.Checkpoint checkpoint)
    {
        // Awake/Start create controllers and UI. Freeze gameplay until they exist,
        // then apply saved state, so startup defaults cannot overwrite the save.
        yield return null;
        yield return null;
        yield return null;
        bool success = false;
        try
        {
            if (checkpoint.world != null)
            {
                world.Restore(checkpoint.world);
                refreshed = true;
                var held = world.Resolve<PickupItem>(checkpoint.heldItemId);
                if (held != null) player.GetComponent<PickupController>()?.RestoreHeldItem(held, checkpoint.heldTorchOn);
                CacheParticipants();
                foreach (var participant in participants)
                {
                    var component = participant as MonoBehaviour;
                    if (component != null) participant.OnCheckpointRestored();
                }
                // Restore the authoritative world pose last, independent of object
                // parenting and any initialization performed by participant hooks.
                var controller = player.GetComponent<CharacterController>();
                bool bodyEnabled = controller.enabled;
                controller.enabled = false;
                player.transform.SetPositionAndRotation(checkpoint.position, Quaternion.Euler(0, checkpoint.yaw, 0));
                controller.enabled = bodyEnabled;
                player.SynchronizeScriptedView();
            }
            else RestoreLegacy(checkpoint);
            foreach (var trigger in world.Components.OfType<AutosaveTrigger>()) trigger.SuppressUntilPlayerExits(player);
            Physics.SyncTransforms();
            success = true;
        }
        catch (Exception e) { GameSave.ReportFailure("Could not restore checkpoint: " + e); }
        finally
        {
            GameSave.PendingRestore = null;
            GameSave.IsRestoring = false;
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        if (!success) SceneManager.LoadScene(GameSave.MenuScene); // Keep the slot intact; never continue a partial restore.
    }

    private void RestoreLegacy(GameSave.Checkpoint checkpoint)
    {
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        player.transform.SetPositionAndRotation(checkpoint.position, Quaternion.Euler(0, checkpoint.yaw, 0));
        controller.enabled = true;
        var held = world.Components.OfType<PickupItem>().FirstOrDefault(i => i.CheckpointId == checkpoint.heldItemId);
        if (held != null) player.GetComponent<PickupController>()?.RestoreHeldItem(held, checkpoint.heldTorchOn);
        var santa = world.Components.OfType<SantaArrival>().FirstOrDefault();
        if (checkpoint.stage == SantaArrival.FortCheckpoint) santa?.RestoreFortCheckpoint();
        if (checkpoint.stage == MailboxLetter.CheckpointStage) santa?.RestoreMazeCheckpoint();
        // The old format never recorded which mailbox was read. Do not erase all letters.
        player.SynchronizeScriptedView();
    }
}
