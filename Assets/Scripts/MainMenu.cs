using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    [SerializeField] private GameObject home;
    [SerializeField] private GameObject settings;
    [SerializeField] private GameObject credits;
    [SerializeField] private Button start;
    [SerializeField] private Button resume;
    [SerializeField] private Button openSettings;
    [SerializeField] private Button openCredits;
    [SerializeField] private Button quit;
    [SerializeField] private Button settingsBack;
    [SerializeField] private Button creditsBack;
    [SerializeField] private SettingsPanel settingsControls;
    [SerializeField] private GameObject sceneTitleCanvas;
    [Header("TV presentation")]
    [SerializeField] private Transform televisionScreen;
    [SerializeField] private Font televisionFont;
    private Material interferenceMaterial;

    private void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;
        ConfigureTelevision();
        resume.interactable = GameSave.HasSave;
        start.onClick.AddListener(GameSave.StartNewGame);
        resume.onClick.AddListener(() => { if (!GameSave.ContinueGame()) resume.interactable = false; });
        openSettings.onClick.AddListener(() => Show(settings, settingsControls.FirstControl));
        openCredits.onClick.AddListener(() => Show(credits, creditsBack));
        settingsBack.onClick.AddListener(() => Show(home, openSettings));
        creditsBack.onClick.AddListener(() => Show(home, openCredits));
        quit.onClick.AddListener(Quit);
    }

    private void Start() => Show(home, start);

    [ContextMenu("Apply TV menu layout")]
    public void ConfigureTelevision()
    {
        if (televisionScreen == null) return;
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        var rect = (RectTransform)transform;
        rect.SetParent(null, true);
        float scale = televisionScreen.lossyScale.x / 720f;
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(720, televisionScreen.lossyScale.z / scale);
        rect.SetPositionAndRotation(televisionScreen.position + televisionScreen.up *
            (televisionScreen.lossyScale.y * .5f + .001f),
            Quaternion.LookRotation(-televisionScreen.up, -televisionScreen.forward));
        rect.localScale = Vector3.one * scale;
        rect.SetParent(televisionScreen, true);
        GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;
        // This cube is the old luminous screen. The UI supplies its replacement.
        televisionScreen.GetComponent<Renderer>().enabled = false;
        // The title belongs in the open room space beside the TV, not on its
        // screen with the menu buttons.
        foreach (var label in home.GetComponentsInChildren<Text>(true))
        {
            if (label.GetComponentInParent<Button>() != null) continue;
            label.gameObject.SetActive(false);
        }
        var homeButtons = new[] { start, resume, openSettings, openCredits, quit };
        settings.transform.localScale = Vector3.one * 1.12f;
        foreach (var caption in settings.GetComponentsInChildren<Text>(true))
        {
            caption.fontSize = caption.name == "Heading" ? 52 : 40;
            var captionRect = caption.rectTransform;
            captionRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(50, captionRect.rect.height));
        }
        for (int i = 0; i < homeButtons.Length; i++)
        {
            var buttonRect = (RectTransform)homeButtons[i].transform;
            buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(.5f, .5f);
            buttonRect.pivot = new Vector2(.5f, .5f);
            buttonRect.anchoredPosition = new Vector2(0, 180 - i * 90);
            buttonRect.sizeDelta = new Vector2(620, 86);
            var caption = homeButtons[i].GetComponentInChildren<Text>(true);
            caption.rectTransform.anchorMin = Vector2.zero;
            caption.rectTransform.anchorMax = Vector2.one;
            caption.rectTransform.offsetMin = caption.rectTransform.offsetMax = Vector2.zero;
            caption.fontSize = 72;
        }
        foreach (var label in GetComponentsInChildren<Text>(true))
        {
            if (televisionFont != null) label.font = televisionFont;
            label.fontStyle = FontStyle.Bold;
            label.color = new Color(1f, .55f, .55f, 1);
            if (label.fontSize < 36) label.fontSize = 36;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = label.fontSize;
            var glow = label.GetComponent<Outline>() ?? label.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(1f, .02f, .03f, .25f);
            glow.effectDistance = new Vector2(1, 1);
            var halo = System.Array.Find(label.GetComponents<Shadow>(), s => s.GetType() == typeof(Shadow))
                ?? label.gameObject.AddComponent<Shadow>();
            halo.effectColor = new Color(1f, .02f, .03f, .25f);
            halo.effectDistance = new Vector2(1, 1);
        }
        foreach (var graphic in GetComponentsInChildren<Image>(true))
        {
            graphic.color = graphic.name.Contains("Handle") || graphic.name.Contains("Fill")
                ? new Color(.55f, .08f, .1f, 1) : new Color(.025f, .005f, .008f, graphic.color.a);
        }
        foreach (var control in GetComponentsInChildren<Selectable>(true))
        {
            if (control is Button)
            {
                var caption = control.GetComponentInChildren<Text>(true);
                if (caption != null) control.targetGraphic = caption;
            }
            var colors = control.colors;
            colors.normalColor = new Color(.85f, .85f, .85f);
            colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f);
            colors.selectedColor = new Color(1.2f, 1.2f, 1.2f);
            colors.pressedColor = new Color(.65f, .12f, .12f);
            colors.disabledColor = new Color(.3f, .3f, .3f, .5f);
            control.colors = colors;
        }
        LayoutSettings(settings);
        LayoutCredits();
        StyleTextButtons(gameObject);
        if (!Application.isPlaying || interferenceMaterial != null) return;
        var overlay = new GameObject("TV scanlines and interference", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        overlay.transform.SetParent(transform, false);
        var area = (RectTransform)overlay.transform;
        area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
        area.offsetMin = area.offsetMax = Vector2.zero;
        var image = overlay.GetComponent<Image>();
        image.raycastTarget = false;
        interferenceMaterial = new Material(Resources.Load<Shader>("MenuTVInterference"));
        image.material = interferenceMaterial;
    }

    public static void LayoutSettings(GameObject settings)
    {
        settings.transform.localScale = Vector3.one;
        PlaceSetting(settings, "Heading", 0, 205, 580, 60);
        PlaceSetting(settings, "Master Volume", -195, 115, 210, 54);
        PlaceSetting(settings, "Mouse Sensitivity", -195, 30, 210, 54);
        PlaceSetting(settings, "Resolution", -195, -55, 210, 54);
        PlaceSetting(settings, "Fullscreen", -195, -140, 210, 54);
        PlaceSetting(settings, "Volume", 80, 115, 220, 54);
        PlaceSetting(settings, "Sensitivity", 80, 30, 220, 54);
        PlaceSetting(settings, "Volume Value", 255, 115, 110, 54);
        PlaceSetting(settings, "Sensitivity Value", 255, 30, 110, 54);
        PlaceSetting(settings, "Previous Resolution", -30, -55, 60, 60);
        PlaceSetting(settings, "Resolution Value", 125, -55, 230, 54);
        PlaceSetting(settings, "Next Resolution", 280, -55, 60, 60);
        PlaceSetting(settings, "Toggle Fullscreen", 125, -140, 280, 60);
        PlaceSetting(settings, "Back", 0, -220, 280, 60);
        foreach (var label in settings.GetComponentsInChildren<Text>(true))
        {
            if (label.name == "Master Volume") label.text = "Volume";
            if (label.name == "Mouse Sensitivity") label.text = "Sensitivity";
            label.fontSize = label.name == "Heading" ? 48 : 36;
            label.resizeTextForBestFit = false;
            label.color = new Color(1, .55f, .55f);
            label.alignment = label.transform.parent == settings.transform &&
                (label.name == "Master Volume" || label.name == "Mouse Sensitivity" ||
                 label.name == "Resolution" || label.name == "Fullscreen")
                ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            foreach (var glow in label.GetComponents<Shadow>())
            {
                glow.effectColor = new Color(1, .02f, .03f, .25f);
                glow.effectDistance = new Vector2(1, 1);
            }
            // Settings start inactive in a fresh player build. Include inactive
            // parents so button captions still stretch to the resized controls.
            if (label.GetComponentInParent<Button>(true) != null)
            {
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            }
        }
    }

    private void LayoutCredits()
    {
        credits.transform.localScale = Vector3.one;
        foreach (var label in credits.GetComponentsInChildren<Text>(true))
        {
            bool heading = label.name == "Heading";
            label.fontSize = heading ? 48 : 36;
            label.resizeTextForBestFit = false;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(1, .55f, .55f);
            foreach (var glow in label.GetComponents<Shadow>())
            {
                glow.effectColor = new Color(1, .02f, .03f, .25f);
                glow.effectDistance = new Vector2(1, 1);
            }
            var area = label.rectTransform;
            if (label.GetComponentInParent<Button>() != null)
            {
                area.anchorMin = Vector2.zero;
                area.anchorMax = Vector2.one;
                area.offsetMin = area.offsetMax = Vector2.zero;
            }
            else
            {
                area.anchorMin = area.anchorMax = area.pivot = new Vector2(.5f, .5f);
                area.anchoredPosition = new Vector2(0, heading ? 205 : label.name == "Game Title" ? 65 : -20);
                area.sizeDelta = new Vector2(620, 70);
            }
        }
        var backRect = (RectTransform)creditsBack.transform;
        backRect.anchorMin = backRect.anchorMax = backRect.pivot = new Vector2(.5f, .5f);
        backRect.anchoredPosition = new Vector2(0, -220);
        backRect.sizeDelta = new Vector2(280, 60);
    }

    private static void PlaceSetting(GameObject settings, string childName, float x, float y, float width, float height)
    {
        var child = settings.transform.Find(childName) as RectTransform;
        if (child == null) return;
        child.anchorMin = child.anchorMax = child.pivot = new Vector2(.5f, .5f);
        child.anchoredPosition = new Vector2(x, y);
        child.sizeDelta = new Vector2(width, height);
    }

    public static void StyleTextButtons(GameObject root)
    {
        foreach (var button in root.GetComponentsInChildren<Button>(true))
        {
            foreach (var background in button.GetComponentsInChildren<Image>(true))
                background.color = Color.clear; // Retain the invisible click area.
            var label = button.GetComponentInChildren<Text>(true);
            if (label == null) continue;
            label.color = Color.white;
            button.targetGraphic = label;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = new Color(1, .55f, .55f);
            colors.highlightedColor = colors.selectedColor = new Color(1, .82f, .8f);
            colors.pressedColor = new Color(.75f, .25f, .28f);
            colors.disabledColor = new Color(.38f, .18f, .2f);
            colors.colorMultiplier = 1;
            colors.fadeDuration = .1f;
            button.colors = colors;
            foreach (var glow in label.GetComponents<Shadow>())
            {
                glow.effectColor = new Color(1, .02f, .03f, .25f);
                glow.effectDistance = new Vector2(1, 1);
            }
        }
    }

    private void OnDestroy()
    {
        if (interferenceMaterial != null) Destroy(interferenceMaterial);
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (settings.activeSelf) Show(home, openSettings);
        else if (credits.activeSelf) Show(home, openCredits);
    }

    private void Show(GameObject panel, Selectable focus)
    {
        home.SetActive(panel == home);
        settings.SetActive(panel == settings);
        credits.SetActive(panel == credits);
        if (sceneTitleCanvas != null) sceneTitleCanvas.SetActive(panel == home);
        EventSystem.current.SetSelectedGameObject(focus.gameObject);
    }

    public static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
