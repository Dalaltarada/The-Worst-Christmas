using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-100)]
public sealed class PauseMenu : MonoBehaviour
{
    [SerializeField] private GameObject overlay;
    [SerializeField] private GameObject home;
    [SerializeField] private SettingsPanel settings;
    [SerializeField] private GameObject confirm;
    [SerializeField] private Button resume;
    [SerializeField] private Button openSettings;
    [SerializeField] private Button quit;
    [SerializeField] private Button backToMainMenu;
    [SerializeField] private Text confirmationHeading;
    [SerializeField] private Text confirmationMessage;
    [SerializeField] private Button settingsBack;
    [SerializeField] private Button cancelQuit;
    [SerializeField] private Button confirmQuit;
    [SerializeField] private Text lastSave;
    [SerializeField] private GameObject saveNotice;
    [SerializeField] private RectTransform snowflake;
    [SerializeField] private bool testAutosave = true;

    private bool paused;
    private bool resumeRequested;
    private float previousTimeScale;
    private bool previousAudioPause;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisibility;
    private Coroutine noticeAnimation;
    private CanvasGroup noticeFade;
    private bool returningToMainMenu;
    private Button[] homeButtons;

    private void Awake()
    {
        StyleMenu();
        resume.onClick.AddListener(() => resumeRequested = true);
        openSettings.onClick.AddListener(() => Show(settings.gameObject, settings.FirstControl));
        quit.onClick.AddListener(() => ShowExitConfirmation(false));
        backToMainMenu.onClick.AddListener(() => ShowExitConfirmation(true));
        settingsBack.onClick.AddListener(() => Show(home, openSettings));
        cancelQuit.onClick.AddListener(CancelExit);
        confirmQuit.onClick.AddListener(ConfirmExit);
        overlay.SetActive(false);
        noticeFade = saveNotice.GetComponent<CanvasGroup>();
        if (noticeFade == null) noticeFade = saveNotice.AddComponent<CanvasGroup>();
        noticeFade.blocksRaycasts = false;
        saveNotice.SetActive(false);
    }

    private void OnEnable() => GameSave.CheckpointSaved += ShowSaveNotice;

    private void OnDisable()
    {
        GameSave.CheckpointSaved -= ShowSaveNotice;
        if (paused) Resume();
    }

    private IEnumerator Start()
    {
        if (!testAutosave) yield break;
        yield return new WaitForSeconds(5f);
        GameSave.SaveCheckpoint();
    }

#if UNITY_EDITOR
    internal void SuppressTestAutosave() => testAutosave = false;
#endif

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (!paused) Pause();
        else if (settings.gameObject.activeSelf) Show(home, openSettings);
        else if (confirm.activeSelf) CancelExit();
        else resumeRequested = true;
    }

    private void LateUpdate()
    {
        // Keep the resume click from also interacting with a gameplay object.
        if (resumeRequested) Resume();
    }

    private void StyleMenu()
    {
        StyleNotificationPanel(saveNotice);
        // Render through the gameplay camera so its existing Darkbringer pass
        // processes the UI along with the scene (overlay canvases bypass it).
        var uiCanvas = overlay.GetComponentInParent<Canvas>(true);
        if (uiCanvas != null && Camera.main != null)
        {
            uiCanvas = uiCanvas.rootCanvas;
            uiCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            uiCanvas.worldCamera = Camera.main;
            uiCanvas.planeDistance = Camera.main.nearClipPlane + .01f;
        }
        var font = Resources.Load<Font>("MenuSerif");
        foreach (var image in overlay.GetComponentsInChildren<Image>(true))
        {
            bool sliderPart = image.GetComponentInParent<Slider>(true) != null;
            image.color = image.gameObject == overlay ? new Color(.005f, 0, 0, .92f)
                : sliderPart ? (image.name.Contains("Handle") ? new Color(1, .45f, .45f)
                : image.name.Contains("Fill") ? new Color(.85f, .12f, .15f)
                : new Color(.32f, .07f, .08f)) : Color.clear;
        }
        foreach (var text in overlay.GetComponentsInChildren<Text>(true))
        {
            text.font = font;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(1, .22f, .24f);
            var glow = text.GetComponent<Outline>() ?? text.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(.9f, 0, .015f, .25f);
            glow.effectDistance = new Vector2(1.5f, 1.5f);
        }
        foreach (var control in overlay.GetComponentsInChildren<Selectable>(true))
        {
            var colors = control.colors;
            colors.normalColor = new Color(.15f, 0, .01f, .05f);
            colors.highlightedColor = colors.selectedColor = new Color(.35f, .015f, .025f, .7f);
            colors.pressedColor = new Color(.55f, .025f, .04f, .8f);
            if (control is Slider)
            {
                colors.normalColor = new Color(1, .45f, .45f, 1);
                colors.highlightedColor = colors.selectedColor = new Color(1, .75f, .75f, 1);
                colors.pressedColor = Color.white;
            }
            control.colors = colors;
            if (control.targetGraphic != null) control.targetGraphic.color = Color.white;
        }
        // Keep the existing settings and confirmation actions, but replace the
        // home page's teal card and subtitle with the approved centered layout.
        foreach (var text in home.GetComponentsInChildren<Text>(true))
        {
            if (text.GetComponentInParent<Button>(true) != null) continue;
            bool heading = text.text.Trim().Equals("PAUSED", StringComparison.OrdinalIgnoreCase);
            text.gameObject.SetActive(heading);
            if (heading) { Place(text.rectTransform, 0, 175, 650, 90); text.fontSize = 72; text.alignment = TextAnchor.MiddleCenter; }
        }
        homeButtons = new[] { resume, openSettings, backToMainMenu, quit };
        for (int i = 0; i < homeButtons.Length; i++)
        {
            var button = homeButtons[i];
            Place((RectTransform)button.transform, 0, 75 - i * 72, 430, 64);
            var caption = button.GetComponentInChildren<Text>(true);
            caption.gameObject.SetActive(true);
            caption.text = new[] { "Resume", "Settings", "Main Menu", "Quit" }[i];
            caption.fontSize = 48;
            caption.resizeTextForBestFit = false;
            caption.alignment = TextAnchor.MiddleCenter;
            caption.rectTransform.anchorMin = Vector2.zero;
            caption.rectTransform.anchorMax = Vector2.one;
            caption.rectTransform.offsetMin = caption.rectTransform.offsetMax = Vector2.zero;
            var trigger = button.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => EventSystem.current.SetSelectedGameObject(button.gameObject));
            trigger.triggers.Add(enter);
        }
        MainMenu.LayoutSettings(settings.gameObject);
        MainMenu.StyleTextButtons(overlay);
        var panel = new GameObject("Translucent red panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(overlay.transform, false);
        panel.transform.SetAsFirstSibling();
        var panelRect = (RectTransform)panel.transform;
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
        var panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(.38f, .015f, .025f, .15f);
        panelImage.raycastTarget = false;
    }

    public static void StyleNotificationPanel(GameObject panel)
    {
        if (panel == null) return;
        var background = panel.GetComponent<Image>();
        if (background != null) background.color = new Color(.38f, .015f, .025f, .15f);
        var canvas = panel.GetComponentInParent<Canvas>(true);
        if (canvas == null) return;
        canvas = canvas.rootCanvas;
        // Keep notifications outside the pause canvas, which renders through
        // the camera. Overlay rendering bypasses its Darkbringer effect.
        var root = new GameObject(panel.name + " Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.layer = panel.layer;
        var notificationCanvas = root.GetComponent<Canvas>();
        notificationCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        notificationCanvas.sortingOrder = canvas.sortingOrder;
        notificationCanvas.targetDisplay = canvas.targetDisplay;
        var sourceScaler = canvas.GetComponent<CanvasScaler>();
        var scaler = root.GetComponent<CanvasScaler>();
        if (sourceScaler != null)
        {
            scaler.uiScaleMode = sourceScaler.uiScaleMode;
            scaler.scaleFactor = sourceScaler.scaleFactor;
            scaler.referenceResolution = sourceScaler.referenceResolution;
            scaler.screenMatchMode = sourceScaler.screenMatchMode;
            scaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;
            scaler.referencePixelsPerUnit = sourceScaler.referencePixelsPerUnit;
            scaler.physicalUnit = sourceScaler.physicalUnit;
            scaler.fallbackScreenDPI = sourceScaler.fallbackScreenDPI;
            scaler.defaultSpriteDPI = sourceScaler.defaultSpriteDPI;
        }
        panel.transform.SetParent(root.transform, false);
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private void Pause()
    {
        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        previousCursorLock = Cursor.lockState;
        previousCursorVisibility = Cursor.visible;
        paused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        overlay.SetActive(true);
        Show(home, resume);
    }

    private void Resume()
    {
        resumeRequested = false;
        paused = false;
        overlay.SetActive(false);
        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisibility;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    private void Show(GameObject panel, Selectable focus)
    {
        home.SetActive(panel == home);
        settings.gameObject.SetActive(panel == settings.gameObject);
        confirm.SetActive(panel == confirm);
        EventSystem.current.SetSelectedGameObject(focus.gameObject);
    }

    private void ShowExitConfirmation(bool toMainMenu)
    {
        returningToMainMenu = toMainMenu;
        confirmationHeading.text = toMainMenu ? "MAIN MENU?" : "QUIT GAME?";
        confirmationMessage.text = toMainMenu
            ? "Are you sure you want to return to the main menu?"
            : "Are you sure you want to quit?";
        confirmQuit.GetComponentInChildren<Text>(true).text = toMainMenu ? "Main Menu" : "Quit Game";
        DateTime? saved = GameSave.LastSavedUtc;
        lastSave.text = saved.HasValue
            ? "Last save: " + saved.Value.ToLocalTime().ToString("g")
            : GameSave.HasSave ? "Last save: time unavailable" : "No save yet.";
        Show(confirm, cancelQuit);
    }

    private void CancelExit() => Show(home, returningToMainMenu ? backToMainMenu : quit);

    private void ConfirmExit()
    {
        if (!returningToMainMenu)
        {
            MainMenu.Quit();
            return;
        }
        Resume();
        SceneManager.LoadScene(GameSave.MenuScene);
    }

    private void ShowSaveNotice()
    {
        if (noticeAnimation != null) StopCoroutine(noticeAnimation);
        noticeAnimation = StartCoroutine(AnimateSaveNotice());
    }

    private IEnumerator AnimateSaveNotice()
    {
        noticeFade.alpha = 0f;
        saveNotice.SetActive(true);
        const float duration = 2.4f;
        const float secondsPerTurn = 0.9f;
        const float fadeIn = 0.25f;
        const float fadeOut = 0.4f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float opacity = Mathf.Clamp01(Mathf.Min(elapsed / fadeIn, (duration - elapsed) / fadeOut));
            noticeFade.alpha = Mathf.SmoothStep(0f, 1f, opacity);
            snowflake.localRotation = Quaternion.Euler(0f, 0f, -360f * elapsed / secondsPerTurn);
            yield return null;
        }
        noticeFade.alpha = 0f;
        saveNotice.SetActive(false);
        noticeAnimation = null;
    }
}
