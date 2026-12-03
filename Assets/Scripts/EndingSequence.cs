using System.Collections;
using System.Linq;
using Fungus;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityStandardAssets.Characters.FirstPerson;

[CheckpointState("stage", "wakingInBed", "watchingMom", "sleepingEyePosition", "standPosition", "standRotation", "standingCameraRotation", "standingCameraPosition")]
public sealed class EndingSequence : MonoBehaviour, ICheckpointParticipant
{
    public AudioClip pickupSound, unwrapSound;
    public RuntimeAnimatorController momController, dadController;
    public float eyeOpeningDuration = 5f;
    [SerializeField] private Text promptTemplate;
    [SerializeField] private AudioClip getUpSound;
    public AnimationClip seatedAnimation;
    public AnimationClip dadIdleAnimation;
    [Header("Final pillow fort peek")]
    [SerializeField] private Transform peekingSanta;
    [SerializeField] private Transform peekFocus;
    [SerializeField] private AudioClip peekScareSound;
    [SerializeField, Min(.01f)] private float peekTurnDuration = .7f;
    [SerializeField, Min(0f)] private float peekHoldDuration = 1.6f;
    [SerializeField, Min(.01f)] private float peekRetreatDuration = .4f;
    [Tooltip("Offset in Santa's tilted local axes: slide back behind the entrance pillow.")]
    [SerializeField] private Vector3 peekRetreatOffset = new Vector3(0, -.65f, 0);
    [Header("Ending credits")]
    [SerializeField, TextArea(8, 24)] private string creditsText = "THANK YOU FOR PLAYING!\n\nTHE WORST CHRISTMAS\n\nA GAME BY\nGhost Mushroom Studio";
    [SerializeField, Min(.1f)] private float creditsDuration = 30f;
    [SerializeField, Min(10)] private int creditsFontSize = 56;
    [SerializeField, Min(0)] private float creditsDelay = 3f;
    [SerializeField, Min(0)] private float backgroundFadeDuration = 1.25f;
    [SerializeField] private AudioSource creditsMusic;
    [SerializeField, Min(0)] private float creditsMusicFadeDuration = 1.5f;
    private PlayableGraph sittingGraph;
    private PlayableGraph dadGraph;
    private FirstPersonController player;
    private Transform[] objects;
    private Animator mom, seatedMom;
    private DoorInteractable door;
    private Collider greeting;
    private GameObject present, ball;
    private EyeOpeningGraphic eyes;
    private Text prompt;
    private Image fade;
    private AudioSource audioSource;
    private AudioSource pickupAudioSource;
    private Vector3 standPosition;
    private Quaternion standRotation;
    private Quaternion standingCameraRotation;
    private Vector3 standingCameraPosition;
    private int stage;
    private bool wakingInBed = true;
    private bool watchingMom = true;
    private bool eyesOpening;
    private bool eyesOpened;
    private Vector3 sleepingEyePosition;

    private void Awake()
    {
        CreateUI();
        if (peekingSanta == null) return;
        // Keep the scene-authored sideways pose seen in the reference. The normal
        // standing/walking controller would change the silhouette at the entrance.
        foreach (var animator in peekingSanta.GetComponentsInChildren<Animator>(true))
            animator.enabled = false;
        peekingSanta.gameObject.SetActive(false);
    }

#if UNITY_EDITOR
    public void ConfigureSittingAnimation()
    {
        seatedAnimation = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/assets/NPCs/mom/Sitting.fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
        dadIdleAnimation = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/assets/NPCs/dad/Idle (3).fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
    }
    private void OnValidate() => ConfigureSittingAnimation();
#endif

    // The gift and its children are destroyed after the reveal. Unity keeps their
    // managed wrappers in this snapshot, so skip destroyed objects before access.
    private System.Collections.Generic.IEnumerable<Transform> LiveObjects => objects.Where(t => t != null);
    private Transform Named(string value) => LiveObjects.FirstOrDefault(t => t.name.Trim() == value);
    private Flowchart Dialogue(string value)
    {
        var target = Named(value);
        return target != null ? target.GetComponent<Flowchart>() : null;
    }

    private IEnumerator Start()
    {
#if UNITY_EDITOR
        ConfigureSittingAnimation();
#endif
        objects = gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        foreach (var dialog in LiveObjects.Select(t => t.GetComponent<SayDialog>()).Where(d => d != null))
        {
            if (dialog.name.Contains("Black Screen")) { dialog.gameObject.SetActive(false); continue; }
            var dialogCanvas = dialog.GetComponent<Canvas>() ?? dialog.gameObject.AddComponent<Canvas>();
            dialogCanvas.overrideSorting = true;
            dialogCanvas.sortingOrder = 110;
        }
        SayDialog.ActiveSayDialog = Named("SayDialog Kid").GetComponent<SayDialog>();
        player = LiveObjects.Select(t => t.GetComponent<FirstPersonController>()).First(p => p != null);
        player.disableMovement = true;
        yield return null; // Allow the controller and dialogue UI to initialize.
        standPosition = player.transform.position;
        standRotation = player.transform.rotation;
        standingCameraRotation = Camera.main.transform.localRotation;
        standingCameraPosition = Camera.main.transform.localPosition;
        var bed = Named("bed").GetComponent<Collider>().bounds;
        var controller = player.GetComponent<CharacterController>();
        controller.enabled = false;
        sleepingEyePosition = new Vector3(bed.center.x, bed.max.y + 0.25f, bed.center.z);
        player.transform.position += sleepingEyePosition - Camera.main.transform.position;
        // Keep the standing capsule out of physics while the viewpoint rests on the bed.
        // It is restored at the saved standing position when E is pressed.
        mom = LiveObjects.Where(t => t.name.Trim() == "mom").Select(t => t.GetComponentInChildren<Animator>(true)).First(a => a != null);
        var sittingObject = Named("mom Sitting").gameObject;
        seatedMom = sittingObject.GetComponentInChildren<Animator>(true);
        if (seatedMom == null) seatedMom = sittingObject.AddComponent<Animator>();
        sittingObject.SetActive(false);
        mom.gameObject.SetActive(true);
        mom.runtimeAnimatorController = momController;
        mom.applyRootMotion = false;
        mom.Play("Idle");
        Vector3 facePlayer = Vector3.ProjectOnPlane(Camera.main.transform.position - mom.transform.position, Vector3.up);
        if (facePlayer.sqrMagnitude > .001f) mom.transform.rotation = Quaternion.LookRotation(facePlayer);
        var standingMomLook = mom.gameObject.AddComponent<EndingHeadLook>();
        standingMomLook.target = Camera.main.transform;
        // Ignore the Fungus Character named "dad" and select the actual model.
        var dadModel = LiveObjects.FirstOrDefault(t => t.name.Trim() == "dad" &&
            t.GetComponentInChildren<SkinnedMeshRenderer>(true) != null);
        if (dadModel != null)
        {
            var dad = dadModel.GetComponentInChildren<Animator>(true);
            if (dad == null) dad = dadModel.gameObject.AddComponent<Animator>();
            dad.enabled = true;
            dad.applyRootMotion = false;
            dad.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (dadIdleAnimation != null)
            {
                // This model is a Generic rig; play its native clip instead of
                // assigning the other dad model's Humanoid controller.
                dad.runtimeAnimatorController = null;
                dadGraph = PlayableGraph.Create("Ending Dad Idle");
                var output = AnimationPlayableOutput.Create(dadGraph, "Idle", dad);
                output.SetSourcePlayable(AnimationClipPlayable.Create(dadGraph, dadIdleAnimation));
                dadGraph.Play();
            }
            var dadLook = dadModel.GetComponent<EndingHeadLook>() ?? dadModel.gameObject.AddComponent<EndingHeadLook>();
            dadLook.target = Camera.main.transform;
        }
        else Debug.LogError("Ending: dad's skinned model was not found.", this);
        door = LiveObjects.Select(t => t.GetComponent<DoorInteractable>()).Where(d => d != null)
            .OrderBy(d => (d.transform.position - bed.center).sqrMagnitude).FirstOrDefault();
        if (door == null)
            door = LiveObjects.Where(t => t.name == "Door Panel").OrderBy(t => (t.position - bed.center).sqrMagnitude).First().gameObject.AddComponent<DoorInteractable>();
        door.allowPlayerInteraction = false;
        if (!GameSave.IsRestoring) door.OpenFromScript();
        var towardBed = Vector3.ProjectOnPlane(bed.center - door.transform.position, Vector3.up).normalized;
        // The scene-authored pose is the greeting destination, including its floor height.
        Camera.main.transform.LookAt(mom.transform.position + Vector3.up * 1.4f);
        greeting = Named("player greet").GetComponent<Collider>();
        present = Named("present").gameObject;
        ball = Named("crystal ball").gameObject;
        ball.SetActive(false);
        foreach (var pickup in present.GetComponentsInChildren<PickupItem>(true)) pickup.canPickup = false;
        var interaction = present.AddComponent<EndingPresent>();
        interaction.sequence = this;
        interaction.enabled = false;
        if (present.GetComponentInChildren<Collider>() == null) present.AddComponent<BoxCollider>();
        foreach (var tree in LiveObjects.Where(t => t.name == "SM_ChristmasTree_LOD0"))
            foreach (var foliage in tree.GetComponents<Collider>())
                foliage.gameObject.AddComponent<InteractionRayPassthrough>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        pickupAudioSource = gameObject.AddComponent<AudioSource>();
        pickupAudioSource.playOnAwake = false;
        pickupAudioSource.spatialBlend = 0f;
        pickupAudioSource.volume = 1f;
        pickupAudioSource.priority = 32;
        pickupAudioSource.loop = false;
        if (pickupSound != null) pickupSound.LoadAudioData();
        if (GameSave.IsRestoring) yield break;
        var flow = Dialogue("mom morning greet");
        var block = flow.FindBlock("New Block");
        var open = flow.gameObject.AddComponent<EndingOpenEyes>();
        open.sequence = this;
        open.ParentBlock = block;
        block.CommandList.Insert(1, open);
        yield return Play(flow);
        watchingMom = false;
        standingMomLook.enabled = false;
        mom.SetBool("Walking", true);
        Vector3 from = mom.transform.position;
        Vector3 destination = from - towardBed * 2.5f;
        Quaternion initialFacing = mom.transform.rotation;
        Quaternion exitFacing = Quaternion.LookRotation(-towardBed);
        for (float t = 0; t < 2f; t += Time.deltaTime)
        {
            mom.transform.rotation = Quaternion.Slerp(initialFacing, exitFacing, Mathf.SmoothStep(0, 1, t / .45f));
            mom.transform.position = Vector3.Lerp(from, destination, Mathf.SmoothStep(0, 1, t / 2f));
            yield return null;
        }
        mom.transform.position = destination;
        mom.SetBool("Walking", false);
        yield return new WaitUntil(() => !door.IsAnimating);
        door.CloseFromScript();
        yield return new WaitUntil(() => !door.IsAnimating);
        mom.gameObject.SetActive(false);
        sittingObject.SetActive(true);
        seatedMom.Rebind();
        seatedMom.Update(0);
        if (seatedAnimation != null)
        {
            sittingGraph = PlayableGraph.Create("Ending Mom Sitting");
            var output = AnimationPlayableOutput.Create(sittingGraph, "Sitting", seatedMom);
            var clip = AnimationClipPlayable.Create(sittingGraph, seatedAnimation);
            output.SetSourcePlayable(clip);
            sittingGraph.Play();
        }
        var headLook = sittingObject.GetComponent<EndingHeadLook>() ?? sittingObject.AddComponent<EndingHeadLook>();
        headLook.target = Camera.main.transform;
        prompt.text = "Press E to get up";
        stage = 1;
    }

    private void CreateUI()
    {
        var canvas = new GameObject("Ending UI", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.transform.SetParent(transform);
        // Render through the gameplay camera so the pause menu can layer above
        // the eyelids using canvas sorting order.
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = Camera.main;
        canvas.planeDistance = Camera.main != null ? Camera.main.nearClipPlane + .02f : 1f;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 100; // Dialogue canvases render at 110; pause menu renders above both.
        var promptCanvas = new GameObject("Ending Task Overlay", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        promptCanvas.transform.SetParent(transform);
        promptCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        promptCanvas.sortingOrder = 101;
        eyes = new GameObject("Ending Eyelids", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<EyeOpeningGraphic>();
        eyes.transform.SetParent(canvas.transform, false);
        eyes.rectTransform.anchorMin = Vector2.zero; eyes.rectTransform.anchorMax = Vector2.one;
        eyes.rectTransform.offsetMin = eyes.rectTransform.offsetMax = Vector2.zero;
        eyes.color = Color.black; eyes.raycastTarget = false; eyes.Openness = 0;
        if (promptTemplate != null)
        {
            // Use the same authored task text, layout, and scaling as the main
            // scene, while keeping it on the ending's overlay above the eyelids.
            // Keep task text outside the camera image effect; only the eyelids
            // and scene fades belong on the camera-rendered canvas.
            prompt = Instantiate(promptTemplate, promptCanvas.transform, false);
            var sourceScaler = promptTemplate.GetComponentInParent<CanvasScaler>();
            if (sourceScaler != null)
            {
                var scaler = promptCanvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = sourceScaler.uiScaleMode;
                scaler.referenceResolution = sourceScaler.referenceResolution;
                scaler.screenMatchMode = sourceScaler.screenMatchMode;
                scaler.matchWidthOrHeight = sourceScaler.matchWidthOrHeight;
                scaler.referencePixelsPerUnit = sourceScaler.referencePixelsPerUnit;
                scaler.scaleFactor = sourceScaler.scaleFactor;
            }
        }
        else
        {
            prompt = new GameObject("Ending Prompt", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<Text>();
            prompt.transform.SetParent(promptCanvas.transform, false);
            prompt.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            prompt.fontSize = 24;
            prompt.alignment = TextAnchor.MiddleLeft;
            prompt.rectTransform.anchorMin = prompt.rectTransform.anchorMax = new Vector2(0, 1);
            prompt.rectTransform.pivot = new Vector2(0, 1);
            prompt.rectTransform.anchoredPosition = new Vector2(28, -28);
            prompt.rectTransform.sizeDelta = new Vector2(400, 42);
        }
        prompt.name = "Ending Prompt";
        prompt.text = "";
        prompt.gameObject.SetActive(true);
        prompt.raycastTarget = false;
        fade = new GameObject("Gift reveal fade", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<Image>();
        fade.transform.SetParent(canvas.transform, false);
        fade.rectTransform.anchorMin = Vector2.zero; fade.rectTransform.anchorMax = Vector2.one;
        fade.rectTransform.offsetMin = fade.rectTransform.offsetMax = Vector2.zero;
        fade.color = Color.clear;
        fade.raycastTarget = false;
        fade.gameObject.SetActive(false);
    }

    public IEnumerator OpenEyes()
    {
        // Fungus or checkpoint restoration can request this again; never restart
        // an opening animation that has already completed or is in progress.
        if (eyesOpened || eyesOpening) yield break;
        eyesOpening = true;
        eyes.gameObject.SetActive(true);
        eyes.Openness = 0;
        foreach (var dialog in LiveObjects.Select(t => t.GetComponent<SayDialog>()).Where(d => d != null && d.name.Contains("Black Screen")))
            dialog.gameObject.SetActive(false);
        SayDialog.ActiveSayDialog = Named("SayDialog Kid").GetComponent<SayDialog>();
        yield return new WaitForSecondsRealtime(.35f);
        float duration = Mathf.Max(.01f, eyeOpeningDuration);
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        { eyes.Openness = Mathf.SmoothStep(0, 1, elapsed / duration); yield return null; }
        eyes.Openness = 1;
        eyes.gameObject.SetActive(false);
        eyesOpened = true;
        eyesOpening = false;
    }

    private void LateUpdate()
    {
        if (!wakingInBed || mom == null || player == null) return;
        player.transform.position += sleepingEyePosition - Camera.main.transform.position;
        if (!watchingMom) return;
        Transform head = mom.isHuman ? mom.GetBoneTransform(HumanBodyBones.Head) : null;
        Camera.main.transform.LookAt(head != null ? head.position : mom.transform.position + Vector3.up * 1.4f);
    }

    private IEnumerator Play(Flowchart flow)
    {
        if (flow == null)
        {
            Debug.LogError("Ending dialogue Flowchart is missing.", this);
            yield break;
        }
        bool done = false;
        if (!flow.ExecuteBlock(flow.FindBlock("New Block"), onComplete: () => done = true))
        { Debug.LogError("Could not execute ending dialogue: " + flow.name, flow); yield break; }
        yield return new WaitUntil(() => done);
    }

    private void Update()
    {
        if (dadGraph.IsValid() && dadIdleAnimation != null && dadIdleAnimation.length > 0)
        {
            var clip = dadGraph.GetRootPlayable(0);
            if (clip.GetTime() >= dadIdleAnimation.length) clip.SetTime(0);
        }
        if (sittingGraph.IsValid() && seatedAnimation != null && seatedAnimation.length > 0)
        {
            var clip = sittingGraph.GetRootPlayable(0);
            if (clip.GetTime() >= seatedAnimation.length) clip.SetTime(0);
        }
        if (Time.timeScale == 0 || player == null) return;
        if (stage == 1 && Input.GetKeyDown(KeyCode.E))
        {
            stage = -1;
            StartCoroutine(GetUp());
        }
        if (stage == 2 && greeting.bounds.Intersects(player.GetComponent<CharacterController>().bounds))
        { stage = 3; StartCoroutine(Greet()); }
    }

    private IEnumerator GetUp()
    {
        wakingInBed = false;
        if (getUpSound != null) audioSource.PlayOneShot(getUpSound);
        prompt.text = "";
        var cc = player.GetComponent<CharacterController>();
        cc.enabled = false;
        Transform cameraTransform = Camera.main.transform;
        Vector3 from = player.transform.position;
        Quaternion rotation = player.transform.rotation;
        Vector3 cameraPosition = cameraTransform.localPosition;
        Quaternion cameraRotation = cameraTransform.localRotation;
        const float duration = 1.6f;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float blend = Mathf.SmoothStep(0, 1, t / duration);
            player.transform.SetPositionAndRotation(Vector3.Lerp(from, standPosition, blend), Quaternion.Slerp(rotation, standRotation, blend));
            cameraTransform.localPosition = Vector3.Lerp(cameraPosition, standingCameraPosition, blend) + Vector3.up * Mathf.Sin(blend * Mathf.PI) * .08f;
            cameraTransform.localRotation = Quaternion.Slerp(cameraRotation, standingCameraRotation, blend);
            yield return null;
        }
        player.transform.SetPositionAndRotation(standPosition, standRotation);
        cameraTransform.localPosition = standingCameraPosition;
        cameraTransform.localRotation = standingCameraRotation;
        player.SynchronizeScriptedView();
        cc.enabled = true;
        player.disableMovement = false;
        door.allowPlayerInteraction = true;
        stage = 2;
    }

    private IEnumerator Greet()
    {
        player.disableMovement = true;
        yield return Play(Dialogue("Merry Christmas"));
        player.disableMovement = false;
        present.GetComponent<EndingPresent>().enabled = true;
        stage = 4;
    }

    public void PickUpPresent()
    {
        if (stage != 4) return;
        stage = 5;
        StartCoroutine(Unwrap());
    }

    private static Bounds VisualBounds(GameObject item)
    {
        var renderers = item.GetComponentsInChildren<Renderer>();
        Bounds bounds = new Bounds(item.transform.position, Vector3.zero);
        if (renderers.Length == 0) return bounds;
        bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private Transform PrepareHeldObject(GameObject item, float size)
    {
        item.SetActive(true);
        foreach (var c in item.GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (var rb in item.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
        Bounds bounds = VisualBounds(item);
        var pivot = new GameObject(item.name + " Presentation").transform;
        pivot.position = bounds.center;
        pivot.rotation = Camera.main.transform.rotation;
        item.transform.SetParent(pivot, true);
        float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        pivot.SetParent(Camera.main.transform, true);
        pivot.gameObject.AddComponent<EndingHeldSize>().targetScale = Vector3.one * size / Mathf.Max(.01f, longest);
        return pivot;
    }

    private IEnumerator BringToHands(Transform pivot)
    {
        Vector3 from = pivot.localPosition;
        Quaternion rotation = pivot.localRotation;
        Vector3 scale = pivot.localScale;
        Vector3 targetScale = pivot.GetComponent<EndingHeldSize>().targetScale;
        for (float t = 0; t < .9f; t += Time.deltaTime)
        {
            float blend = Mathf.SmoothStep(0, 1, t / .9f);
            pivot.localPosition = Vector3.Lerp(from, new Vector3(0, -.12f, .8f), blend) + Vector3.up * Mathf.Sin(blend * Mathf.PI) * .06f;
            pivot.localRotation = Quaternion.Slerp(rotation, Quaternion.identity, blend);
            pivot.localScale = Vector3.Lerp(scale, targetScale, blend);
            yield return null;
        }
        pivot.localPosition = new Vector3(0, -.12f, .8f);
        pivot.localRotation = Quaternion.identity;
        pivot.localScale = targetScale;
    }

    private IEnumerator FadeGift(float from, float to, float duration)
    {
        fade.gameObject.SetActive(true);
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            fade.color = new Color(0, 0, 0, Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t / duration)));
            yield return null;
        }
        fade.color = new Color(0, 0, 0, to);
        if (to == 0) fade.gameObject.SetActive(false);
    }
    private IEnumerator PlayPresentPickupSound()
    {
        if (pickupSound == null)
        {
            Debug.LogWarning("Ending: assign the present pickup sound.", this);
            yield break;
        }
        if (pickupSound.loadState == AudioDataLoadState.Unloaded) pickupSound.LoadAudioData();
        while (pickupSound.loadState == AudioDataLoadState.Loading) yield return null;
        if (pickupSound.loadState != AudioDataLoadState.Loaded)
        {
            Debug.LogWarning("Ending: could not load pickup sound " + pickupSound.name, this);
            yield break;
        }

        int startSample = 0;
        // Imported effects can contain silence before their audible attack.
        // Keep the original asset, but begin just before the sound itself.
        if (pickupSound.loadType == AudioClipLoadType.DecompressOnLoad)
        {
            var samples = new float[pickupSound.samples * pickupSound.channels];
            if (pickupSound.GetData(samples, 0))
            {
                float peak = 0;
                foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
                float threshold = Mathf.Max(.001f, peak * .02f);
                for (int i = 0; i < samples.Length; i++)
                {
                    if (Mathf.Abs(samples[i]) < threshold) continue;
                    startSample = Mathf.Max(0, i / pickupSound.channels - pickupSound.frequency / 100);
                    break;
                }
            }
        }
        pickupAudioSource.clip = pickupSound;
        pickupAudioSource.timeSamples = startSample;
        pickupAudioSource.Play();
    }

    private IEnumerator Unwrap()
    {
        player.disableMovement = true;
        present.GetComponent<EndingPresent>().enabled = false;
        Transform giftPivot = PrepareHeldObject(present, .42f);
        yield return PlayPresentPickupSound();
        yield return BringToHands(giftPivot);
        prompt.text = "Press E to unwrap";
        yield return new WaitUntil(() => Time.timeScale > 0 && Input.GetKeyDown(KeyCode.E));
        prompt.text = "";
        yield return FadeGift(0, 1, .65f);
        if (unwrapSound != null) audioSource.PlayOneShot(unwrapSound);
        yield return new WaitForSeconds(unwrapSound != null ? Mathf.Max(1.2f, unwrapSound.length) : 1.2f);
        present.SetActive(false);
        Transform reveal = PrepareHeldObject(ball, .28f);
        reveal.localScale = reveal.GetComponent<EndingHeldSize>().targetScale;
        reveal.localRotation = Quaternion.identity;
        reveal.localPosition = new Vector3(0, -.04f, .75f);
        Destroy(giftPivot.gameObject);
        yield return FadeGift(1, 0, .9f);
        yield return new WaitForSeconds(.4f);
        yield return Play(Dialogue("But I broke you"));
        yield return PillowFortPeek(reveal);
        stage = 6;
        player.disableMovement = false;
    }

    private IEnumerator PillowFortPeek(Transform heldBall)
    {
        if (peekingSanta == null || peekFocus == null)
        {
            Debug.LogError("Ending: assign Santa and his face focus for the final fort peek.", this);
            yield break;
        }

        Transform view = Camera.main.transform;
        Quaternion originalView = view.rotation;
        Vector3 heldPosition = heldBall.localPosition;
        Quaternion heldRotation = heldBall.localRotation;
        Vector3 heldScale = heldBall.localScale;
        // Only turn the head. Keep the crystal ball at the same world position
        // and orientation in the stationary hands throughout both head turns.
        heldBall.SetParent(player.transform, true);
        Vector3 peekPosition = peekingSanta.position;
        Vector3 hiddenPosition = peekPosition + peekingSanta.TransformDirection(peekRetreatOffset);
        Quaternion fortView = Quaternion.LookRotation(peekFocus.position - view.position);

        peekingSanta.gameObject.SetActive(true);
        yield return TurnEndingView(view, fortView);
        if (peekScareSound != null) audioSource.PlayOneShot(peekScareSound);
        yield return new WaitForSeconds(peekHoldDuration);
        // The reference slides the same tilted pose behind the pillow; it does
        // not stand up, turn around, or play a walking animation.
        for (float t = 0; t < peekRetreatDuration; t += Time.deltaTime)
        {
            peekingSanta.position = Vector3.Lerp(peekPosition, hiddenPosition,
                Mathf.SmoothStep(0, 1, t / peekRetreatDuration));
            yield return null;
        }
        peekingSanta.position = hiddenPosition;
        peekingSanta.gameObject.SetActive(false);
        yield return new WaitForSeconds(.6f);
        yield return TurnEndingView(view, originalView);
        heldBall.SetParent(view, false);
        heldBall.localPosition = heldPosition;
        heldBall.localRotation = heldRotation;
        heldBall.localScale = heldScale;
        player.SynchronizeScriptedView();
        player.SuppressJumpUntilReleased();
        if (creditsDelay > 0) yield return new WaitForSecondsRealtime(creditsDelay);
        var pauseMenu = FindObjectOfType<PauseMenu>();
        if (pauseMenu != null) pauseMenu.enabled = false;
        yield return RollCredits();
    }

    private IEnumerator RollCredits()
    {
        var canvasObject = new GameObject("Ending Credits", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.AddComponent<CanvasGroup>();
        var canvas = canvasObject.GetComponent<Canvas>();
        // Match the pause menu: render through the gameplay camera so the FPC's
        // Darkbringer image effect processes the credits with the scene.
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = Camera.main;
        canvas.planeDistance = Camera.main != null ? Camera.main.nearClipPlane + .02f : 1f;
        canvas.sortingOrder = 120;
        var canvasGroup = canvasObject.GetComponent<CanvasGroup>();
        canvasGroup.alpha = 0;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;

        var backgroundObject = new GameObject("Credits Background", typeof(RectTransform), typeof(Image));
        backgroundObject.transform.SetParent(canvasObject.transform, false);
        var backgroundRect = backgroundObject.GetComponent<RectTransform>();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
        var background = backgroundObject.GetComponent<Image>();
        // Use the same translucent red tint as PauseMenu's panel overlay.
        background.color = new Color(.38f, .015f, .025f, .15f);

        var viewportObject = new GameObject("Credits Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewportObject.transform.SetParent(canvasObject.transform, false);
        var viewport = viewportObject.GetComponent<RectTransform>();
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = viewport.offsetMax = Vector2.zero;

        var textObject = new GameObject("Scrolling Credits Text", typeof(RectTransform), typeof(Text), typeof(Shadow));
        textObject.transform.SetParent(viewport, false);
        var textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(.1f, 0);
        textRect.anchorMax = new Vector2(.9f, 0);
        textRect.pivot = new Vector2(.5f, 1);
        var text = textObject.GetComponent<Text>();
        text.font = Resources.Load<Font>("MenuSerif") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = creditsFontSize;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.black;
        text.alignment = TextAnchor.UpperCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.lineSpacing = 1.3f;
        text.text = creditsText;
        var shadow = textObject.GetComponent<Shadow>();
        shadow.effectColor = new Color(.9f, 0, .015f, .25f);
        shadow.effectDistance = new Vector2(1.5f, 1.5f);

        Canvas.ForceUpdateCanvases();
        float textHeight = text.cachedTextGeneratorForLayout.GetPreferredHeight(
            creditsText, text.GetGenerationSettings(new Vector2(viewport.rect.width * .8f, 10000f))) + 100;
        textRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);
        if (creditsMusic != null)
        {
            creditsMusic.playOnAwake = false;
            creditsMusic.volume = 0;
            creditsMusic.Play();
            yield return FadeCreditsMusic(0, 1, creditsMusicFadeDuration);
        }
        yield return FadeCreditsBackground(canvasGroup);
        float startY = 0;
        float endY = viewport.rect.height + textHeight;
        for (float elapsed = 0; elapsed < creditsDuration; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.Clamp01(elapsed / creditsDuration);
            textRect.anchoredPosition = new Vector2(0, Mathf.Lerp(startY, endY, t));
            yield return null;
        }
        textRect.anchoredPosition = new Vector2(0, endY);
        if (creditsMusic != null) yield return FadeCreditsMusic(creditsMusic.volume, 0, creditsMusicFadeDuration);
        SceneMusicFader.LoadScene(GameSave.MenuScene);
    }

    private IEnumerator FadeCreditsBackground(CanvasGroup group)
    {
        if (backgroundFadeDuration <= 0) { group.alpha = 1; yield break; }
        for (float elapsed = 0; elapsed < backgroundFadeDuration; elapsed += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Clamp01(elapsed / backgroundFadeDuration);
            yield return null;
        }
        group.alpha = 1;
    }

    private IEnumerator FadeCreditsMusic(float from, float to, float duration)
    {
        if (creditsMusic == null) yield break;
        if (duration <= 0) { creditsMusic.volume = to; yield break; }
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            creditsMusic.volume = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        creditsMusic.volume = to;
    }

    private IEnumerator TurnEndingView(Transform view, Quaternion target)
    {
        Quaternion from = view.rotation;
        for (float t = 0; t < peekTurnDuration; t += Time.deltaTime)
        {
            view.rotation = Quaternion.Slerp(from, target, Mathf.SmoothStep(0, 1, t / peekTurnDuration));
            yield return null;
        }
        view.rotation = target;
    }
    private void OnDestroy()
    {
        if (sittingGraph.IsValid()) sittingGraph.Destroy();
        if (dadGraph.IsValid()) dadGraph.Destroy();
    }

    public bool CanSaveCheckpoint => stage == 1 || stage == 2 || stage == 4 || stage == 6;
    public void OnCheckpointRestored()
    {
        watchingMom = false;
        eyesOpening = false;
        eyesOpened = true;
        eyes.Openness = 1;
        eyes.gameObject.SetActive(false);
        fade.gameObject.SetActive(false);
        mom.gameObject.SetActive(false);
        seatedMom.gameObject.SetActive(true);
        if (seatedAnimation != null && !sittingGraph.IsValid())
        {
            sittingGraph = PlayableGraph.Create("Ending Mom Sitting");
            var output = AnimationPlayableOutput.Create(sittingGraph, "Sitting", seatedMom);
            output.SetSourcePlayable(AnimationClipPlayable.Create(sittingGraph, seatedAnimation));
            sittingGraph.Play();
        }
        var look = seatedMom.GetComponent<EndingHeadLook>() ?? seatedMom.gameObject.AddComponent<EndingHeadLook>();
        look.target = Camera.main.transform;
        wakingInBed = stage == 1;
        player.disableMovement = wakingInBed;
        player.GetComponent<CharacterController>().enabled = !wakingInBed;
        prompt.text = wakingInBed ? "Press E to get up" : "";
        door.allowPlayerInteraction = !wakingInBed;
        if (present != null && stage < 6) present.GetComponent<EndingPresent>().enabled = stage == 4;
        if (stage == 6)
        {
            Transform reveal = PrepareHeldObject(ball, .28f);
            reveal.localScale = reveal.GetComponent<EndingHeldSize>().targetScale;
            reveal.localPosition = new Vector3(0, -.04f, .75f);
            reveal.localRotation = Quaternion.identity;
            if (peekingSanta != null) peekingSanta.gameObject.SetActive(false);
        }
    }
}
