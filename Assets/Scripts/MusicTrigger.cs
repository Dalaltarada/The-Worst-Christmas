using UnityEngine;
using System.Collections;

public class MusicTrigger : MonoBehaviour
{
    public AudioSource oldMusic;
    public AudioSource newMusic;

    public float fadeDuration = 3f;

    private bool hasTriggered = false;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") && !hasTriggered)
        {
            hasTriggered = true;
            StartCoroutine(CrossFade());
        }
    }

    private IEnumerator CrossFade()
    {
        float oldVolume = oldMusic.volume;
        float newVolume = newMusic.volume;

        newMusic.volume = 0f;
        newMusic.Play();

        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDuration);

            oldMusic.volume = Mathf.Lerp(oldVolume, 0f, t);
            newMusic.volume = Mathf.Lerp(0f, newVolume, t);

            yield return null;
        }

        oldMusic.Stop();
        oldMusic.volume = oldVolume;
        newMusic.volume = newVolume;
    }
}