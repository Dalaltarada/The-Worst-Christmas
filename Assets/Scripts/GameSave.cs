using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

// One checkpoint slot, shared by the menu and both gameplay scenes.
public static class GameSave
{
    public const string FirstScene = "Assets/Scenes/LogicScene main.unity";
    public const string MenuScene = "Assets/Scenes/Main Menu.unity";
    private static string LegacyKey => TestSavePath == null ? "checkpoint.v1" : "checkpoint.tests.v1";
    // Editor regression checks use a separate slot and never touch the player's save.
    internal static string TestSavePath;
    public static string SavePath => TestSavePath ?? Path.Combine(Application.persistentDataPath, "checkpoint-v2.json");
    public static bool IsRestoring { get; internal set; }
    internal static Checkpoint PendingRestore;
    internal static GameSaveRunner Runner;
    public static event Action CheckpointSaved;
    public static event Action<string> SaveFailed;

    [Serializable] public sealed class Checkpoint
    {
        public int version = 2;
        public string scenePath, stage, heldItemId;
        public long savedUtcTicks;
        public Vector3 position;
        public float yaw; // Kept for migrating the old position-only slot.
        public bool heldTorchOn;
        public SceneCheckpoint.Data world;
    }
    [Serializable] private sealed class Envelope { public string payload, sha256; }

    public static bool HasSave => ReadCheckpoint() != null;
    public static DateTime? LastSavedUtc
    {
        get
        {
            long ticks = ReadCheckpoint()?.savedUtcTicks ?? 0;
            return ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : (DateTime?)null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsRestoring = false;
        TestSavePath = null;
        PendingRestore = null;
        Runner = null;
        CheckpointSaved = null;
        SaveFailed = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        Runner = new GameObject("Checkpoint service").AddComponent<GameSaveRunner>();
        UnityEngine.Object.DontDestroyOnLoad(Runner.gameObject);
    }

    // True means accepted. Cutscenes finish before a queued request is written.
    // The saved UI/event is emitted only after the durable write succeeds.
    public static bool SaveCheckpoint(string stage = null) => Runner != null && Runner.RequestSave(stage);

    public static void StartNewGame()
    {
        Runner?.FinishWriting();
        try
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
            if (File.Exists(SavePath + ".bak")) File.Delete(SavePath + ".bak");
            PlayerPrefs.DeleteKey(LegacyKey);
            PlayerPrefs.Save();
        }
        catch (Exception e) { ReportFailure("Could not clear the previous save: " + e.Message); return; }
        PendingRestore = null;
        IsRestoring = false;
        Runner?.CancelSave();
        Time.timeScale = 1;
        SceneMusicFader.LoadScene(FirstScene);
    }

    public static bool ContinueGame()
    {
        Runner?.FinishWriting();
        var checkpoint = ReadCheckpoint();
        if (checkpoint == null) return false;
        PendingRestore = checkpoint;
        IsRestoring = true; // Set before scene Awake, including editor shortcuts.
        Runner?.CancelSave();
        SceneMusicFader.LoadScene(checkpoint.scenePath);
        return true;
    }

    internal static Task<string> WriteCheckpointAsync(Checkpoint checkpoint)
    {
        string path = SavePath; // Unity's persistentDataPath must be read on the main thread.
        return Task.Run(() => WriteFile(checkpoint, path));
    }

    // JsonUtility supports background serialization of these plain data records.
    // No scene objects or Unity APIs that require the main thread are touched here.
    private static string WriteFile(Checkpoint checkpoint, string path)
    {
        try
        {
            string payload = JsonUtility.ToJson(checkpoint);
            string contents = JsonUtility.ToJson(new Envelope { payload = payload, sha256 = Hash(payload) });
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(contents);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            // Same-volume rename/replace leaves the previous valid slot intact on failure.
            if (File.Exists(path))
            {
                // A damaged primary must not overwrite the last good backup.
                if (ValidEnvelope(path) != null) File.Replace(path + ".tmp", path, path + ".bak");
                else File.Replace(path + ".tmp", path, null);
            }
            else File.Move(path + ".tmp", path);
        }
        catch (Exception e) { return "Checkpoint was not saved: " + e.Message; }
        return null;
    }

    internal static void NotifyWritten() => CheckpointSaved?.Invoke();

    private static string Hash(string value)
    {
        using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }

    internal static Checkpoint ReadFile(string path)
    {
        try
        {
            var envelope = ValidEnvelope(path);
            if (envelope == null) return null;
            var result = JsonUtility.FromJson<Checkpoint>(envelope.payload);
            return result != null && result.version == 2 && result.world != null &&
                result.savedUtcTicks > 0 && result.savedUtcTicks <= DateTime.MaxValue.Ticks &&
                IsPlayableScene(result.scenePath) ? result : null;
        }
        catch (Exception) { return null; }
    }

    private static Envelope ValidEnvelope(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
            return envelope != null && !string.IsNullOrEmpty(envelope.payload) && Hash(envelope.payload) == envelope.sha256 ? envelope : null;
        }
        catch (Exception) { return null; }
    }

    internal static Checkpoint ReadCheckpoint()
    {
        var result = ReadFile(SavePath) ?? ReadFile(SavePath + ".bak");
        if (result != null) return result;
        try
        {
            if (!PlayerPrefs.HasKey(LegacyKey)) return null;
            result = JsonUtility.FromJson<Checkpoint>(PlayerPrefs.GetString(LegacyKey));
            if (result == null || !IsPlayableScene(result.scenePath)) return null;
            result.version = 1;
            return result;
        }
        catch (Exception) { return null; }
    }

    internal static void ReportFailure(string message) { Debug.LogError(message); SaveFailed?.Invoke(message); }
    internal static bool IsPlayableScene(string path) =>
        !string.IsNullOrEmpty(path) && path != MenuScene && SceneUtility.GetBuildIndexByScenePath(path) >= 0;
}
