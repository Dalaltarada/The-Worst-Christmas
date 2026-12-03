using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public sealed class SettingsBuildCheckTemp : MonoBehaviour
{
    public GameObject settings;
    private IEnumerator Start()
    {
        string report = Path.Combine(Application.dataPath, "../SettingsCheck.txt");
        File.WriteAllText(report, "Standalone settings label verification\n");
        settings.SetActive(false);
        foreach (var text in settings.GetComponentsInChildren<Text>(true))
        { text.font = Resources.Load<Font>("MenuSerif"); text.fontStyle = FontStyle.Bold; }
        MainMenu.LayoutSettings(settings);
        MainMenu.StyleTextButtons(settings);
        settings.SetActive(true);
        yield return null;
        Canvas.ForceUpdateCanvases();
        yield return new WaitForEndOfFrame();
        bool passed = true;
        foreach (string name in new[] { "Previous Resolution", "Next Resolution", "Toggle Fullscreen" })
        {
            var button = settings.transform.Find(name).GetComponent<Button>();
            var label = button.GetComponentInChildren<Text>();
            bool visible = label.rectTransform.rect.height >= 60 && label.cachedTextGenerator.vertexCount > 4;
            passed &= visible;
            File.AppendAllText(report, (visible ? "PASS: " : "FAIL: ") + name + " text=" + label.text + " rect=" + label.rectTransform.rect + " vertices=" + label.cachedTextGenerator.vertexCount + "\n");
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(Application.dataPath, "../SettingsCheck.png"));
        yield return new WaitForSecondsRealtime(.5f);
        File.AppendAllText(report, passed ? "ALL CHECKS PASSED\n" : "FAILED\n");
        Application.Quit(passed ? 0 : 1);
    }
}
