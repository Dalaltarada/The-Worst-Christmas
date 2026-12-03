using UnityEngine;
using System.Collections;
using UnityStandardAssets.Characters.FirstPerson;

[CheckpointState("hasTriggered")]
public class MusicTrigger : MonoBehaviour, ICheckpointParticipant
{
    public AudioSource oldMusic;
    public AudioSource newMusic;

    public float fadeDuration = 3f;

    private bool hasTriggered = false;
    private bool fading;

    private void OnTriggerEnter(Collider other)
    {
        if (!hasTriggered && other.GetComponentInParent<FirstPersonController>() != null)
        {
            if (newMusic == null || newMusic.clip == null || !newMusic.isActiveAndEnabled) return;
            hasTriggered = true;
            StartCoroutine(CrossFade());
        }
    }

    private IEnumerator CrossFade()
    {
        fading = true;
        float oldVolume = oldMusic != null ? oldMusic.volume : 0;
        float newVolume = newMusic.volume;

        if (oldMusic == newMusic) { if (!newMusic.isPlaying) newMusic.Play(); fading = false; yield break; }

        newMusic.volume = 0f;
        newMusic.Play();

        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDuration);

            if (oldMusic != null) oldMusic.volume = Mathf.Lerp(oldVolume, 0f, t);
            newMusic.volume = Mathf.Lerp(0f, newVolume, t);

            yield return null;
        }

        if (oldMusic != null) { oldMusic.Stop(); oldMusic.volume = oldVolume; }
        newMusic.volume = newVolume;
        fading = false;
    }

    public bool CanSaveCheckpoint => !fading;
    public void StopCrossFade() { StopAllCoroutines(); fading = false; }
    public void OnCheckpointRestored() { }
}
