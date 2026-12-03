using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in scene component: only the scene's assigned music is faded.
public sealed class SceneMusicFader : MonoBehaviour, ICheckpointParticipant
{
    [SerializeField] private AudioSource[] musicSources;
    [SerializeField, Min(0)] private float fadeDuration = 1.5f;
    [SerializeField] private bool fadeInOnLoad;
    private bool loading, fading;
    private float[] entryVolumes;
    private Coroutine entryFade;
    public bool CanSaveCheckpoint => !loading && !fading;
    public void OnCheckpointRestored() { }

    private void Awake()
    {
        if (!fadeInOnLoad || musicSources == null) return;
        entryVolumes = new float[musicSources.Length];
        for (int i = 0; i < musicSources.Length; i++)
        {
            var source = musicSources[i];
            if (source == null) continue;
            entryVolumes[i] = source.volume;
            source.volume = 0;
        }
    }

    private void Start()
    {
        if (entryVolumes != null && !loading) entryFade = StartCoroutine(FadeIn());
    }

    private IEnumerator FadeIn()
    {
        for (float t = 0; t < fadeDuration; t += Time.unscaledDeltaTime)
        {
            for (int i = 0; i < musicSources.Length; i++)
                if (musicSources[i] != null) musicSources[i].volume = entryVolumes[i] * (t / fadeDuration);
            yield return null;
        }
        for (int i = 0; i < musicSources.Length; i++)
            if (musicSources[i] != null) musicSources[i].volume = entryVolumes[i];
        entryFade = null;
    }

    public static void LoadScene(string path)
    {
        var fader = FindObjectOfType<SceneMusicFader>();
        if (fader == null) { SceneManager.LoadScene(path); return; }
        if (fader.loading) return;
        fader.loading = true;
        fader.StartCoroutine(fader.FadeAndLoad(path));
    }

    private IEnumerator FadeAndLoad(string path)
    {
        yield return FadeOut();
        SceneManager.LoadScene(path);
    }

    public static IEnumerator FadeOutCurrentScene()
    {
        var fader = FindObjectOfType<SceneMusicFader>();
        if (fader != null) yield return fader.FadeOut();
    }

    public IEnumerator FadeOut()
    {
        if (fading) { yield return new WaitUntil(() => !fading); yield break; }
        if (musicSources == null) yield break;
        if (entryFade != null) { StopCoroutine(entryFade); entryFade = null; }
        fading = true;
        // Finish any story crossfade before taking ownership of music volume.
        foreach (var trigger in FindObjectsOfType<MusicTrigger>()) trigger.StopCrossFade();
        var volumes = new float[musicSources.Length];
        bool playing = false;
        for (int i = 0; i < musicSources.Length; i++)
        {
            var source = musicSources[i];
            if (source == null) continue;
            LeanTween.cancel(source.gameObject);
            volumes[i] = source.volume;
            playing |= source.isPlaying;
        }
        for (float t = 0; playing && t < fadeDuration; t += Time.unscaledDeltaTime)
        {
            float remaining = 1 - t / Mathf.Max(.001f, fadeDuration);
            for (int i = 0; i < musicSources.Length; i++)
                if (musicSources[i] != null) musicSources[i].volume = volumes[i] * remaining;
            yield return null;
        }
        foreach (var source in musicSources)
            if (source != null) { source.volume = 0; source.Stop(); }
        fading = false;
    }
}
