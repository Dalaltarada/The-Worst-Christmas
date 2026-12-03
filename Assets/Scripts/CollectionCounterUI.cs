using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed class CollectionCounterUI : MonoBehaviour
{
    [SerializeField] private Text taskLabel;
    [SerializeField, Min(0)] private float displaySeconds = 5;
    private GhostMushroomCollectible[] mushrooms;
    private MailboxLetter[] letters;
    private Text mushroomLabel, letterLabel;
    private float mushroomUntil, letterUntil;

    private void Awake()
    {
        var roots = gameObject.scene.GetRootGameObjects();
        mushrooms = roots.SelectMany(r => r.GetComponentsInChildren<GhostMushroomCollectible>(true)).ToArray();
        letters = roots.SelectMany(r => r.GetComponentsInChildren<MailboxLetter>(true)).ToArray();
        if (taskLabel == null) return;
        mushroomLabel = CreateLabel("Ghost mushroom counter");
        letterLabel = CreateLabel("Letter counter");
    }

    public static void ShowMushrooms()
    {
        var ui = FindObjectOfType<CollectionCounterUI>();
        if (ui == null || ui.mushroomLabel == null) return;
        ui.mushroomLabel.text = $"{ui.mushrooms.Count(m => m != null && m.IsCollected)}/5 ghost mushrooms are collected";
        ui.mushroomUntil = Time.unscaledTime + ui.displaySeconds;
        ui.Refresh();
    }

    public static void ShowLetters()
    {
        var ui = FindObjectOfType<CollectionCounterUI>();
        if (ui == null || ui.letterLabel == null) return;
        ui.letterLabel.text = $"{ui.letters.Count(l => l != null && l.IsCollected)}/7 letters are collected";
        ui.letterUntil = Time.unscaledTime + ui.displaySeconds;
        ui.Refresh();
    }

    private Text CreateLabel(string labelName)
    {
        var go = new GameObject(labelName, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(taskLabel.transform.parent, false);
        var text = go.GetComponent<Text>();
        text.font = taskLabel.font;
        text.fontSize = taskLabel.fontSize;
        text.fontStyle = taskLabel.fontStyle;
        text.color = taskLabel.color;
        text.alignment = TextAnchor.MiddleRight;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        go.SetActive(false);
        return text;
    }

    private void Update() => Refresh();

    private void Refresh()
    {
        if (taskLabel == null || mushroomLabel == null || letterLabel == null) return;
        bool showMushrooms = Time.unscaledTime < mushroomUntil;
        bool showLetters = Time.unscaledTime < letterUntil;
        mushroomLabel.gameObject.SetActive(showMushrooms);
        letterLabel.gameObject.SetActive(showLetters);
        Position(mushroomLabel, 0);
        Position(letterLabel, showMushrooms ? 1 : 0);
    }

    private void Position(Text label, int row)
    {
        var task = taskLabel.rectTransform;
        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(1, task.anchorMin.y);
        rect.anchorMax = rect.anchorMin;
        rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(-28,
            task.anchoredPosition.y + task.rect.height * (1 - task.pivot.y) - row * task.rect.height);
        rect.sizeDelta = new Vector2(600, task.rect.height);
    }

    private void OnDestroy()
    {
        if (mushroomLabel != null) Destroy(mushroomLabel.gameObject);
        if (letterLabel != null) Destroy(letterLabel.gameObject);
    }
}
