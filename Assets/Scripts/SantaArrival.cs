using System.Collections;
using Fungus;
using UnityEngine;
using UnityEngine.UI;
using UnityStandardAssets.Characters.FirstPerson;

[CheckpointState("checkpointPhase", "checkpointPushes", "checkpointPosition", "checkpointRotation", "santaStartPosition", "santaStartRotation", "started", "nightStarted", "fortWarningPlayed", "explorationStart")]
public sealed class SantaArrival : MonoBehaviour, ICheckpointParticipant
{
    [SerializeField] private FirstPersonController player;
    [SerializeField] private Transform hidingSpot;
    [SerializeField] private BoxCollider insidePillowFort;
    [SerializeField] private Transform santa;
    [SerializeField] private Animator santaAnimator;
    [SerializeField] private Transform fireplaceStandingSpot;
    [SerializeField] private Transform santaFace;
    [SerializeField] private Transform[] arrivalWaypoints;
    [SerializeField] private Transform[] chaseWaypoints;
    [SerializeField] private GameObject playerBlocker;
    [SerializeField] private GameObject playerBlocker2;

    [Header("Maze Transition")]
    [SerializeField] private GameObject mainArea;
    [Tooltip("Assign the Pillow Fort Maze object from this scene. Its Spawn child is used automatically.")]
    [SerializeField] private GameObject pillowFortMaze;
    [Tooltip("Optional. Assign a different spawn point inside the selected Pillow Fort Maze.")]
    [SerializeField] private Transform mazeSpawn;
    [Tooltip("The Global Fog component on the player camera, enabled when entering the maze.")]
    [SerializeField] private Behaviour mazeGlobalFog;
    [SerializeField, Min(0f)] private float mazeFadeDuration = 0.35f;
    [SerializeField, Min(0.1f)] private float fortDarkenDuration = 1.5f;
    [SerializeField, Range(0f, 1f)] private float fortDarknessMultiplier = 0.75f;
    [SerializeField, Min(0f)] private float fortBlackFogDensity = 0.08f;

    [SerializeField] private GameObject[] lightsToTurnOff;
    [SerializeField, Range(0f, 1f)] private float nightBrightness = 0.28f;
    [SerializeField, Range(0f, 1f)] private float remainingLightBrightness = 0.45f;
    [Tooltip("The scene's starting environment and house lights already use the dark baseline. Nightfall only switches off the designated lamps; the maze still darkens further.")]
    [SerializeField] private bool startsWithDarkLighting;
    [SerializeField] private Text taskLabel;

    [Header("Fungus")]
    [SerializeField] private Flowchart dialogue;
    [SerializeField] private Block fireplaceLine;
    [SerializeField] private Block hidingHint;
    [SerializeField] private Block greeting;
    [SerializeField] private Flowchart whisperDialogue;
    [SerializeField] private Block whisper;

    [Header("Sound effects")]
    [SerializeField] private AudioSource fireplaceAudio;
    [SerializeField] private AudioSource doorAudio;
    [SerializeField] private AudioSource santaAudio;
    [SerializeField] private AudioClip fireplaceNoise;
    [SerializeField] private AudioClip doorOpen;
    [SerializeField] private AudioClip doorClose;
    [SerializeField] private AudioClip heavyFootsteps;
    [SerializeField] private AudioClip heavyBreathing;
    [SerializeField] private AudioClip santaReaction;
    [SerializeField] private AudioSource whisperAudio;
    [SerializeField] private AudioClip whisperNoise;

    [Header("Timing and distances")]
    [SerializeField, Min(0f)] private float hintAfterWalkingSeconds = 10f;
    [SerializeField, Min(0.1f)] private float hidingRadius = 0.85f;
    [SerializeField, Min(0.1f)] private float greetingRadius = 2f;
    [SerializeField, Min(0.1f), Tooltip("Santa's movement speed while chasing the player, in world units per second.")]
    private float chaseSpeed = 3.5f;
    [SerializeField, Min(0.1f)] private float chasePlayerGap = 1.75f;
    [SerializeField, Min(0.1f)] private float fortSafetyRadius = 2.25f;
    [SerializeField, Min(0.1f)] private float fortStopDistance = 1.05f;
    [SerializeField, Min(0.1f)] private float livingRoomRadius = 3.8f;
    [SerializeField, Min(0.1f)] private float arrivalWalkSpeed = 1.2f;
    [SerializeField, Min(0f)] private float arrivalWaypointWait = 5f;
    [SerializeField, Range(0f, 35f)] private float arrivalLookAngle = 16f;

    [Header("Face close-up")]
    [SerializeField, Min(0f)] private float faceCutDuration = 2f;
    [Tooltip("Distance from Santa's face. Increase this to zoom out.")]
    [SerializeField, Min(0.1f)] private float faceCutDistance = 0.7f;
    [Tooltip("Moves the entire close-up up or down in world units.")]
    [SerializeField] private float faceCutHeightOffset = -0.04f;

    [Header("Fort escape and retry")]
    [SerializeField] private GameObject pillowFortOpen;
    [SerializeField] private GameObject pillowFortClose;
    [SerializeField] private Transform entranceLookTarget;
    [SerializeField] private Block entranceLine;
    [SerializeField] private Block trappedLine;
    [SerializeField] private GameObject caughtPanel;
    [SerializeField] private Button retryButton;
    [SerializeField] private GameObject pushPanel;
    [SerializeField] private Text pushPrompt;
    [SerializeField] private Slider pushProgress;
    [SerializeField, Min(1)] private int requiredPushes = 12;
    [SerializeField, Min(0.1f)] private float entranceTurnDuration = 1.2f;
    [SerializeField] private AudioClip[] pillowPushSounds;
    [SerializeField, Range(0f, 1f)] private float pillowPushVolume = 0.8f;
    [SerializeField, Min(0.05f)] private float pushFeedbackDuration = 0.28f;
    [SerializeField, Range(0f, 10f)] private float pushZoom = 3f;
    [SerializeField, Min(0.1f)] private float catchRadius = 0.75f;
    [SerializeField, Min(0f)] private float chaseHeadStart = 2f;
    [Tooltip("Player must reach this distance from the hiding marker before the escape dialogue starts.")]
    [SerializeField, Min(0.1f)] private float fortEscapeRadius = 0.25f;
    [Header("Testing")]
    [SerializeField] private bool testMazeSkyFromStart;
    public const string FortCheckpoint = "santa-fort";
    private Vector3 checkpointPosition;
    private Quaternion checkpointRotation;
    private Vector3 santaStartPosition;
    private Quaternion santaStartRotation;
    private bool caught;
    private bool retryRequested;
    private bool started;
    private bool nightStarted;
    private bool fortWarningPlayed;
    private bool fortCheckpointSaved;
    private Camera cutCamera;
    private Vector3 previousCameraPosition;
    private Quaternion previousCameraRotation;
    private float previousNearClip;
    private bool previousMovementLock;
    private AudioSource breathingAudio;
    private AudioSource pushAudio;
    private Transform santaHead;
    private float arrivalLookYaw;
    private Quaternion animatedHeadRotation;
    private Quaternion adjustedHeadRotation;
    private bool headOffsetApplied;
    private Image mazeFade;
    private bool mazeMovementWasLocked;
    private int checkpointPhase, checkpointPushes;
    private bool lightingChanging;
    private Vector3 explorationStart;

    private void Awake()
    {
        if (insidePillowFort != null) insidePillowFort.isTrigger = true;
        santaStartPosition = santa.position;
        santaStartRotation = santa.rotation;
        if (caughtPanel != null) caughtPanel.SetActive(false);
        if (pushPanel != null) pushPanel.SetActive(false);
        if (retryButton != null) retryButton.onClick.AddListener(() => retryRequested = true);
        if (pillowFortClose != null) pillowFortClose.SetActive(false);
        SetFortBlocked(false);
        if (playerBlocker2 != null) playerBlocker2.SetActive(false);
        if (pillowFortMaze != null) pillowFortMaze.SetActive(false);
        santa.gameObject.SetActive(false);
        SetFortBlocked(false);
        if (arrivalWaypoints == null || arrivalWaypoints.Length == 0) return;

        santaAudio.spatialBlend = 1f;
        santaAudio.dopplerLevel = 0f;
        if (heavyBreathing == null) return;

        breathingAudio = santaAudio.gameObject.AddComponent<AudioSource>();
        breathingAudio.playOnAwake = false;
        breathingAudio.clip = heavyBreathing;
        breathingAudio.loop = true;
        breathingAudio.spatialBlend = 1f;
        breathingAudio.dopplerLevel = 0f;
        breathingAudio.minDistance = 1.2f;
        breathingAudio.maxDistance = santaAudio.maxDistance;
        breathingAudio.volume = 0.65f;
        breathingAudio.outputAudioMixerGroup = santaAudio.outputAudioMixerGroup;
    }

    private void Start()
    {
        if (!GameSave.IsRestoring && testMazeSkyFromStart) StartCoroutine(DarkenFort());
    }

    public void BeginEncounter()
    {
        if (started) return;
        started = true;
        StartCoroutine(Encounter());
    }

    public IEnumerator StartMazeTestingCheckpoint()
    {
        StopAllCoroutines();
        checkpointPhase = 8;
        started = true;
        HideTask();
        if (caughtPanel != null) caughtPanel.SetActive(false);
        if (pushPanel != null) pushPanel.SetActive(false);
        // The testing shortcut places the player at the fort once; normal maze
        // activation continues to preserve the player's position.
        if (hidingSpot != null)
        {
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.position = hidingSpot.position;
            controller.enabled = true;
        }
        player.CrouchImmediately();
        BeginNight();
        yield return DarkenFort();
        yield return EnterMaze(null);
        player.disableMovement = false;
        player.scriptedMovement = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void BeginNight()
    {
        if (nightStarted) return;
        nightStarted = true;
        foreach (var lightObject in lightsToTurnOff)
            if (lightObject != null) lightObject.SetActive(false);

        if (startsWithDarkLighting) return;

        RenderSettings.ambientIntensity *= nightBrightness;
        // ambientLight and ambientSkyColor alias the same color in Unity.
        if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat)
            RenderSettings.ambientLight *= nightBrightness;
        else RenderSettings.ambientSkyColor *= nightBrightness;
        RenderSettings.ambientEquatorColor *= nightBrightness;
        RenderSettings.ambientGroundColor *= nightBrightness;
        RenderSettings.reflectionIntensity *= nightBrightness;
        foreach (var light in FindObjectsOfType<Light>())
        {
            if (light.gameObject.scene != gameObject.scene) continue;
            if (PreserveLightBrightness(light)) continue;
            if (fireplaceAudio != null && FlatDistance(light.transform.position, fireplaceAudio.transform.position) < 0.45f &&
                light.type == LightType.Point) continue;
            light.intensity *= remainingLightBrightness;
        }
    }

    private IEnumerator Encounter()
    {
        BeginNight();
        SetFortBlocked(false);
        if (checkpointPhase == 0) explorationStart = player.transform.position;
        checkpointPhase = 1;
        yield return new WaitUntil(() =>
            Near(fireplaceStandingSpot.position, livingRoomRadius) &&
            FlatDistance(player.transform.position, explorationStart) >= 0.6f);

        checkpointPhase = 2;
        if (fireplaceAudio != null && fireplaceNoise != null) fireplaceAudio.PlayOneShot(fireplaceNoise);
        yield return Say(fireplaceLine);

        bool usesWaypoints = arrivalWaypoints != null && arrivalWaypoints.Length > 0;
        if (usesWaypoints && !IsHiding()) ShowTask("Task: Hide in the pillow fort");

        float walking = 0f;
        var lastPosition = player.transform.position;
        while (!IsHiding() && walking < hintAfterWalkingSeconds)
        {
            yield return null;
            var position = player.transform.position;
            if (usesWaypoints || Vector3.ProjectOnPlane(position - lastPosition, Vector3.up).sqrMagnitude > 0.000001f)
                walking += Time.deltaTime;
            lastPosition = position;
        }
        bool hintFinished = true;
        if (usesWaypoints)
        {
            if (!IsHiding() && hidingHint != null && dialogue != null)
            {
                hintFinished = false;
                if (!dialogue.ExecuteBlock(hidingHint, onComplete: () => hintFinished = true))
                    hintFinished = true;
            }
        }
        else
        {
            if (!IsHiding()) yield return Say(hidingHint);
            ShowTask("Task: Hide in the pillow fort");
        }
        yield return new WaitUntil(IsHiding);
        HideTask();
        if (!hintFinished) yield return new WaitUntil(() => hintFinished);

        checkpointPosition = player.transform.position;
        checkpointRotation = player.transform.rotation;
        checkpointPhase = 3;
        if (caughtPanel != null)
        {
            GameSave.SaveCheckpoint(FortCheckpoint);
            fortCheckpointSaved = true;
            if (playerBlocker2 != null) playerBlocker2.SetActive(true);
        }
        SetFortBlocked(true);
        yield return EncounterFromCheckpoint();
    }

    public void RestoreFortCheckpoint()
    {
        fortWarningPlayed = false; // The warning happens after the jumpscare and chase.
        foreach (var intro in FindObjectsOfType<Intro>()) intro.enabled = false;
        foreach (var parents in FindObjectsOfType<ParentsArrival>()) parents.enabled = false;
        foreach (var bed in FindObjectsOfType<GoToBedTask>()) bed.RestoreAfterBedtime();
        started = true;
        StartCoroutine(ResumeFort());
    }

    public void RestoreMazeCheckpoint()
    {
        StopAllCoroutines();
        testMazeSkyFromStart = false;
        foreach (var intro in FindObjectsOfType<Intro>()) { intro.StopAllCoroutines(); intro.enabled = false; }
        foreach (var parents in FindObjectsOfType<ParentsArrival>()) { parents.StopAllCoroutines(); parents.enabled = false; }
        foreach (var bed in FindObjectsOfType<GoToBedTask>()) { bed.StopAllCoroutines(); bed.RestoreAfterBedtime(); }
        started = true;
        StartCoroutine(ResumeMazeCheckpoint());
    }

    private IEnumerator ResumeMazeCheckpoint()
    {
        player.disableMovement = true;
        yield return null;
        HideTask();
        if (caughtPanel != null) caughtPanel.SetActive(false);
        if (pushPanel != null) pushPanel.SetActive(false);
        player.CrouchImmediately();
        BeginNight();
        yield return DarkenFort();
        yield return EnterMaze(null);
        player.disableMovement = false;
        player.scriptedMovement = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private IEnumerator ResumeFort()
    {
        yield return null; // Let the player's Start initialize crouch and mouse look.
        BeginNight();
        checkpointPosition = player.transform.position;
        checkpointRotation = player.transform.rotation;
        player.CrouchImmediately();
        yield return EncounterFromCheckpoint();
    }

    private IEnumerator EncounterFromCheckpoint()
    {
        bool usesWaypoints = arrivalWaypoints != null && arrivalWaypoints.Length > 0;
        if (checkpointPhase < 9)
        {
            do
            {
                caught = false;
                retryRequested = false;
                if (checkpointPhase <= 4)
                {
                    checkpointPhase = 4;
                    santa.SetPositionAndRotation(santaStartPosition, santaStartRotation);
                    santa.gameObject.SetActive(false);
                    SetFortBlocked(true);
                    yield return PlaySound(doorAudio, doorOpen, 0.55f);
                    yield return PlaySound(doorAudio, doorClose, 0.55f);
                    if (usesWaypoints)
                    {
                        yield return WalkArrivalRoute();
                    }
                    else
                    {
                        santa.gameObject.SetActive(true);
                        yield return MoveSanta(fireplaceStandingSpot.position, arrivalWalkSpeed, 0.08f, 0.48f);
                        santa.rotation = fireplaceStandingSpot.rotation;
                    }
                    SetFortBlocked(false);
                    checkpointPhase = 5;
                }
                if (checkpointPhase <= 5)
                {
                    ShowTask("Task: Go greet Santa");
                    yield return new WaitUntil(() => Near(santa.position, greetingRadius));
                    HideTask();
                    checkpointPhase = 6;
                    yield return Say(greeting);

                    if (santaReaction != null) santaAudio.PlayOneShot(santaReaction);
                    yield return TurnSanta();
                    yield return ShowFaceCut();
                    ShowTask("Task: Run back to the pillow fort!");
                    if (caughtPanel == null)
                    {
                        yield return FinishLegacyEncounter();
                        yield break;
                    }
                    yield return new WaitForSeconds(chaseHeadStart);
                    checkpointPhase = 7;
                }
                yield return FollowPlayerToFort();
                if (caught)
                {
                    HideTask();
                    if (breathingAudio != null) breathingAudio.Stop();
                    player.disableMovement = true;
                    caughtPanel.SetActive(true);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    yield return new WaitUntil(() => retryRequested);
                    caughtPanel.SetActive(false);
                    santa.gameObject.SetActive(false);
                    var controller = player.GetComponent<CharacterController>();
                    controller.enabled = false;
                    player.transform.SetPositionAndRotation(checkpointPosition, checkpointRotation);
                    player.BeginCrouchedView(checkpointPosition + checkpointRotation * Vector3.forward, Vector2.zero);
                    controller.enabled = true;
                    Physics.SyncTransforms();
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    player.disableMovement = false;
                    checkpointPhase = 4;
                }
            } while (caught);
        }

        if (checkpointPhase < 9)
        {
            checkpointPhase = 8;
            HideTask();
            santa.gameObject.SetActive(false);
            if (breathingAudio != null) breathingAudio.Stop();
            player.disableMovement = true;
            SetFortBlocked(true);

            if (whisperNoise != null && whisperAudio != null && Camera.main != null)
            {
                var listener = Camera.main.transform;
                whisperAudio.transform.position = listener.position - listener.forward * 0.9f;
                whisperAudio.PlayOneShot(whisperNoise);
            }
            yield return PlayFortWarning();
            yield return DarkenFort();
            pillowFortClose.SetActive(true);
            yield return TurnPlayerToEntrance();
            yield return Say(entranceLine);
            checkpointPushes = 0;
            checkpointPhase = 9;
        }
        ShowTask("Task: push the pillows away");
        pushPanel.SetActive(true);
        pushProgress.value = (float)checkpointPushes / requiredPushes;
        const string letters = "QERTFGZXCV";
        int previous = -1;

        while (checkpointPushes < requiredPushes)
        {
            int next;
            do { next = Random.Range(0, letters.Length); } while (next == previous);
            previous = next;
            var key = (KeyCode)((int)KeyCode.A + letters[next] - 'A');
            pushPrompt.text = "Click [" + letters[next] + "]";
            yield return null;
            bool correct = false;
            while (!correct)
            {
                yield return null;
                if (Time.timeScale <= 0f) continue;
                bool wrong = false;
                for (int letter = (int)KeyCode.A; letter <= (int)KeyCode.Z; letter++)
                    if (Input.GetKeyDown((KeyCode)letter) && (KeyCode)letter != key) wrong = true;
                if (wrong)
                {
                    checkpointPushes = Mathf.Max(0, checkpointPushes - 1);
                    pushProgress.value = (float)checkpointPushes / requiredPushes;
                }
                else correct = Input.GetKeyDown(key);
            }
            checkpointPushes++;
            pushProgress.value = (float)checkpointPushes / requiredPushes;
            checkpointPhase = 8;
            yield return PushFeedback();
            checkpointPhase = 9;
        }
        pushPanel.SetActive(false);
        HideTask();
        checkpointPhase = 11;
        yield return Say(trappedLine);
        if (pillowFortMaze != null) yield return EnterMaze(null);
        player.disableMovement = false;
        SetFortBlocked(false);
    }

    // Older scenes without the new fort UI keep their original ending.
    private IEnumerator FinishLegacyEncounter()
    {
        var spawn = FindMazeSpawn();
        if (pillowFortMaze != null && mainArea != null && spawn != null)
        {
            yield return FollowPlayerToFort();
            yield return new WaitUntil(IsHiding);
            HideTask();
            yield return EnterMaze(spawn);
        }
        else
        {
            yield return new WaitUntil(IsHiding);
            HideTask();
            SetFortBlocked(true);
            if (chaseWaypoints != null && chaseWaypoints.Length > 0)
                yield return RunChaseRoute();
            else
                yield return MoveSanta(hidingSpot.position, chaseSpeed, fortStopDistance, 1f);
        }

        if (whisperNoise != null && whisperAudio != null && Camera.main != null)
        {
            var listener = Camera.main.transform;
            whisperAudio.transform.position = listener.position - listener.forward * 0.9f;
            whisperAudio.PlayOneShot(whisperNoise);
        }
        yield return PlayFortWarning();
        SetFortBlocked(false);
    }

    private IEnumerator FollowPlayerToFort()
    {
        int waypointIndex = 0;
        bool running = false;
        Physics.SyncTransforms();
        while (insidePillowFort != null ? !IsHiding() :
            (caughtPanel != null ? !Near(hidingSpot.position, fortEscapeRadius) : !Near(hidingSpot.position, fortSafetyRadius)))
        {
            var toPlayer = Vector3.ProjectOnPlane(player.transform.position - santa.position, Vector3.up);
            if (caughtPanel != null && Near(santa.position, catchRadius) && ChasePathIsClear(toPlayer))
            {
                caught = true;
                break;
            }
            float permittedStep = caughtPanel != null ? toPlayer.magnitude : Mathf.Max(0f, toPlayer.magnitude - chasePlayerGap);
            while (chaseWaypoints != null && waypointIndex < chaseWaypoints.Length &&
                   FlatDistance(santa.position, chaseWaypoints[waypointIndex].position) < 0.06f)
                waypointIndex++;

            var offset = toPlayer.normalized * permittedStep;
            if (!ChasePathIsClear(offset) && chaseWaypoints != null && waypointIndex < chaseWaypoints.Length)
                offset = Vector3.ProjectOnPlane(chaseWaypoints[waypointIndex].position - santa.position, Vector3.up);

            var step = Vector3.ClampMagnitude(offset, Mathf.Min(chaseSpeed * Time.deltaTime, permittedStep));
            bool moving = step.sqrMagnitude > 0.000001f && ChasePathIsClear(step);
            if (moving != running)
            {
                running = moving;
                santaAnimator.SetBool("Running", running);
                if (running) StartFootsteps();
                else StopFootsteps();
            }
            var facing = moving ? step : toPlayer;
            if (facing.sqrMagnitude > 0.000001f)
                santa.rotation = Quaternion.RotateTowards(santa.rotation, Quaternion.LookRotation(facing), 540f * Time.deltaTime);
            if (moving) santa.position += step;
            yield return null;
        }
        StopFootsteps();
        santaAnimator.SetBool("Running", false);
    }

    private bool ChasePathIsClear(Vector3 offset)
    {
        if (offset.sqrMagnitude < 0.000001f) return true;
        var lower = santa.position + Vector3.up * 0.45f;
        var upper = santa.position + Vector3.up * 1.31f;
        foreach (var hit in Physics.CapsuleCastAll(lower, upper, 0.29f, offset.normalized,
                     offset.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            var obstacle = hit.collider.transform;
            if (obstacle.IsChildOf(santa) || obstacle.IsChildOf(player.transform)) continue;
            if (hit.collider.bounds.max.y > santa.position.y + 0.2f) return false;
        }
        return true;
    }

    private Transform FindMazeSpawn()
    {
        if (pillowFortMaze == null) return null;

        var root = pillowFortMaze.transform;
        if (mazeSpawn != null && mazeSpawn.IsChildOf(root)) return mazeSpawn;
        foreach (var child in pillowFortMaze.GetComponentsInChildren<Transform>(true))
            if (child != root && child.name == "Spawn") return child;

        Debug.LogWarning("Assign a maze spawn inside Pillow Fort Maze or add a child named Spawn.", this);
        return null;
    }

    private IEnumerator EnterMaze(Transform spawn)
    {
        SetFortBlocked(false);
        if (breathingAudio != null) breathingAudio.Stop();
        santa.gameObject.SetActive(false);
        if (pillowFortOpen != null) pillowFortOpen.SetActive(false);
        if (pillowFortClose != null) pillowFortClose.SetActive(true);
        // Keep the sealed entrance visible when the house is hidden.
        KeepFortVisible(pillowFortClose);
        if (mainArea != null) mainArea.SetActive(false);
        if (pillowFortMaze != null) pillowFortMaze.SetActive(true);
        if (mazeGlobalFog != null) mazeGlobalFog.enabled = true;
        checkpointPhase = 10;
        Physics.SyncTransforms();
        yield break;
    }

    private void KeepFortVisible(GameObject fort)
    {
        if (fort == null || mainArea == null || fort == mainArea) return;
        if (fort.transform.IsChildOf(mainArea.transform))
            fort.transform.SetParent(mainArea.transform.parent, true);
        fort.SetActive(true);
    }

    private IEnumerator DarkenFort()
    {
        lightingChanging = true;
        float ambient = RenderSettings.ambientIntensity;
        float reflection = RenderSettings.reflectionIntensity;
        Color flat = RenderSettings.ambientLight;
        Color sky = RenderSettings.ambientSkyColor;
        Color equator = RenderSettings.ambientEquatorColor;
        Color ground = RenderSettings.ambientGroundColor;
        float initialFogDensity = RenderSettings.fog ? RenderSettings.fogDensity : 0f;
        Color initialFogColor = RenderSettings.fog ? RenderSettings.fogColor : Color.black;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = initialFogDensity;
        if (mazeGlobalFog != null) mazeGlobalFog.enabled = true;
        var lights = FindObjectsOfType<Light>();
        var intensities = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) intensities[i] = lights[i].intensity;
        for (float elapsed = 0f; ; elapsed += Time.deltaTime)
        {
            float t = Mathf.Clamp01(elapsed / Mathf.Max(.1f, fortDarkenDuration));
            float brightness = Mathf.Lerp(1f, fortDarknessMultiplier, Mathf.SmoothStep(0f, 1f, t));
            float fogBlend = Mathf.SmoothStep(0f, 1f, t);
            RenderSettings.fogColor = Color.Lerp(initialFogColor, Color.black, fogBlend);
            RenderSettings.fogDensity = Mathf.Lerp(initialFogDensity, fortBlackFogDensity, fogBlend);
            RenderSettings.ambientIntensity = ambient * brightness;
            RenderSettings.reflectionIntensity = reflection * brightness;
            if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Flat)
                RenderSettings.ambientLight = flat * brightness;
            else RenderSettings.ambientSkyColor = sky * brightness;
            RenderSettings.ambientEquatorColor = equator * brightness;
            RenderSettings.ambientGroundColor = ground * brightness;
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null && lights[i].gameObject.scene == gameObject.scene &&
                    !PreserveLightBrightness(lights[i]))
                    lights[i].intensity = intensities[i] * brightness;
            if (t >= 1f) break;
            yield return null;
        }
        lightingChanging = false;
    }

    // Spotlights keep their authored brightness through both nightfall and the
    // maze fade. Ambient light, reflections, fog, and other lights still darken.
    private static bool PreserveLightBrightness(Light light) =>
        light.type == LightType.Spot || light.GetComponent<PreserveMazeLight>() != null;

    private static void ApplyMazeLighting()
    {
        // Match the standalone maze scene's environment.
        var background = new Color(0.035f, 0.025f, 0.022f);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.35f, 0.28f, 0.235f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 0.12f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = background;
        RenderSettings.fogDensity = 0.055f;

        var camera = Camera.main;
        if (camera == null) return;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = background;
    }

    private IEnumerator FadeMaze(float from, float to)
    {
        for (float elapsed = 0f; elapsed < mazeFadeDuration; elapsed += Time.deltaTime)
        {
            mazeFade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(from, to, elapsed / mazeFadeDuration));
            yield return null;
        }
        mazeFade.color = new Color(0f, 0f, 0f, to);
    }

    private void ClearMazeFade()
    {
        if (mazeFade == null) return;
        Destroy(mazeFade.transform.parent.gameObject);
        mazeFade = null;
        if (player != null) player.disableMovement = mazeMovementWasLocked;
    }

    private IEnumerator WalkArrivalRoute()
    {
        var destination = santa.position;
        var finalRotation = santa.rotation;
        var first = arrivalWaypoints[0];
        santa.position = new Vector3(first.position.x, destination.y, first.position.z);
        var next = arrivalWaypoints.Length > 1 ? arrivalWaypoints[1].position : destination;
        var direction = Vector3.ProjectOnPlane(next - santa.position, Vector3.up);
        if (direction.sqrMagnitude > 0.001f) santa.rotation = Quaternion.LookRotation(direction);
        santa.gameObject.SetActive(true);
        foreach (var bone in santa.GetComponentsInChildren<Transform>())
        {
            if (bone.name != "mixamorig:Head") continue;
            santaHead = bone;
            break;
        }
        if (breathingAudio != null) breathingAudio.Play();

        for (int index = 1; index < arrivalWaypoints.Length; index++)
        {
            yield return LookAroundAtWaypoint(index - 1);
            yield return WalkTo(arrivalWaypoints[index].position);
        }
        yield return LookAroundAtWaypoint(arrivalWaypoints.Length - 1);
        yield return WalkTo(destination);
        santa.SetPositionAndRotation(destination, finalRotation);
    }

    private IEnumerator LookAroundAtWaypoint(int waypointIndex)
    {
        float direction = waypointIndex % 2 == 0 ? 1f : -1f;
        for (float elapsed = 0f; elapsed < arrivalWaypointWait; elapsed += Time.deltaTime)
        {
            float phase = Mathf.PI * elapsed / arrivalWaypointWait;
            arrivalLookYaw = direction * arrivalLookAngle * Mathf.Sin(phase) * Mathf.Sin(2f * phase);
            yield return null;
        }
        arrivalLookYaw = 0f;
    }

    private void LateUpdate()
    {
        RestoreHeadRotation();
        if (santaHead == null || Mathf.Approximately(arrivalLookYaw, 0f)) return;

        animatedHeadRotation = santaHead.localRotation;
        Vector3 yawAxis = santaHead.parent.InverseTransformDirection(Vector3.up);
        adjustedHeadRotation = Quaternion.AngleAxis(arrivalLookYaw, yawAxis) * animatedHeadRotation;
        santaHead.localRotation = adjustedHeadRotation;
        headOffsetApplied = true;
    }

    private void RestoreHeadRotation()
    {
        if (headOffsetApplied && santaHead != null &&
            Quaternion.Angle(santaHead.localRotation, adjustedHeadRotation) < 0.01f)
            santaHead.localRotation = animatedHeadRotation;
        headOffsetApplied = false;
    }

    private IEnumerator WalkTo(Vector3 destination)
    {
        santaAnimator.CrossFadeInFixedTime("Base Layer.Walk", 0.12f);
        StartFootsteps();
        yield return MoveTo(destination, arrivalWalkSpeed, 0f);
        StopFootsteps();
        santaAnimator.CrossFadeInFixedTime("Base Layer.Idle", 0.12f);
    }

    private IEnumerator RunChaseRoute()
    {
        santaAnimator.SetBool("Running", true);
        StartFootsteps();
        foreach (var waypoint in chaseWaypoints)
            yield return MoveTo(waypoint.position, chaseSpeed, 0f);
        StopFootsteps();
        santaAnimator.SetBool("Running", false);
    }

    private void SetFortBlocked(bool blocked)
    {
        if (playerBlocker != null) playerBlocker.SetActive(blocked);
    }

    private IEnumerator MoveSanta(Vector3 target, float speed, float stoppingDistance, float animationSpeed)
    {
        santaAnimator.speed = animationSpeed;
        santaAnimator.SetBool("Running", true);
        StartFootsteps();
        yield return MoveTo(target, speed, stoppingDistance);
        StopFootsteps();
        santaAnimator.SetBool("Running", false);
        santaAnimator.speed = 1f;
    }

    private IEnumerator MoveTo(Vector3 target, float speed, float stoppingDistance)
    {
        while (FlatDistance(santa.position, target) > stoppingDistance + 0.01f)
        {
            Vector3 offset = Vector3.ProjectOnPlane(target - santa.position, Vector3.up);
            santa.rotation = Quaternion.RotateTowards(santa.rotation, Quaternion.LookRotation(offset), 540f * Time.deltaTime);
            santa.position += offset.normalized * Mathf.Min(speed * Time.deltaTime, offset.magnitude - stoppingDistance);
            yield return null;
        }
    }

    private void StartFootsteps()
    {
        if (heavyFootsteps == null) return;
        santaAudio.clip = heavyFootsteps;
        santaAudio.loop = true;
        santaAudio.Play();
    }

    private void StopFootsteps()
    {
        if (heavyFootsteps == null) return;
        santaAudio.Stop();
        santaAudio.loop = false;
    }

    private IEnumerator ShowFaceCut()
    {
        if (faceCutDuration <= 0f || Camera.main == null || santaFace == null) yield break;
        cutCamera = Camera.main;
        previousCameraPosition = cutCamera.transform.localPosition;
        previousCameraRotation = cutCamera.transform.localRotation;
        previousNearClip = cutCamera.nearClipPlane;
        previousMovementLock = player.disableMovement;
        player.disableMovement = true;
        cutCamera.nearClipPlane = 0.03f;
        for (float elapsed = 0; elapsed < faceCutDuration; elapsed += Time.deltaTime)
        {
            var target = santaFace.position + Vector3.up * faceCutHeightOffset;
            var position = target + santa.forward * faceCutDistance;
            cutCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            yield return null;
        }
        RestoreCamera();
    }

    private void RestoreCamera()
    {
        if (cutCamera == null) return;
        cutCamera.transform.localPosition = previousCameraPosition;
        cutCamera.transform.localRotation = previousCameraRotation;
        cutCamera.nearClipPlane = previousNearClip;
        cutCamera = null;
        if (player != null) player.disableMovement = previousMovementLock;
    }

    private void OnDisable()
    {
        ClearMazeFade();
        arrivalLookYaw = 0f;
        RestoreHeadRotation();
        RestoreCamera();
        SetFortBlocked(false);
        if (breathingAudio != null) breathingAudio.Stop();
    }

    private IEnumerator TurnSanta()
    {
        var from = santa.rotation;
        var direction = Vector3.ProjectOnPlane(player.transform.position - santa.position, Vector3.up);
        if (direction.sqrMagnitude < 0.001f) yield break;
        var to = Quaternion.LookRotation(direction);
        const float duration = 0.19f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            santa.rotation = Quaternion.Slerp(from, to, elapsed / duration);
            yield return null;
        }
        santa.rotation = to;
    }

    private bool IsHiding()
    {
        if (insidePillowFort != null)
        {
            if (!insidePillowFort.enabled || !insidePillowFort.gameObject.activeInHierarchy || player == null) return false;
            var playerCapsule = player.GetComponent<CharacterController>();
            if (playerCapsule == null || !playerCapsule.enabled) return false;
            // Query the actual trigger shape, including rotation and scale.
            // This also works after checkpoint teleports without stale enter/exit flags.
            return Physics.ComputePenetration(insidePillowFort, insidePillowFort.transform.position,
                insidePillowFort.transform.rotation, playerCapsule, playerCapsule.transform.position,
                playerCapsule.transform.rotation, out _, out _);
        }
        if (!Near(hidingSpot.position, hidingRadius)) return false;
        // A proximity radius must not close the entrance while the capsule is
        // still crossing its blocker.
        if (playerBlocker == null) return true;
        var capsule = player.GetComponent<CharacterController>();
        foreach (var collider in playerBlocker.GetComponentsInChildren<Collider>(true))
        {
            var bounds = collider.bounds;
            if (!collider.gameObject.activeInHierarchy)
            {
                var box = collider as BoxCollider;
                if (box == null) continue;
                bounds = new Bounds(box.transform.TransformPoint(box.center),
                    Vector3.Scale(box.size, box.transform.lossyScale));
            }
            bounds.Expand(capsule.radius * 2f + 0.06f);
            if (bounds.Contains(player.transform.position)) return false;
        }
        return true;
    }

    private IEnumerator TurnPlayerToEntrance()
    {
        var camera = Camera.main;
        if (camera == null || entranceLookTarget == null) yield break;
        player.CrouchImmediately();
        Quaternion from = camera.transform.rotation;
        Vector3 direction = entranceLookTarget.position - camera.transform.position;
        if (direction.sqrMagnitude < 0.0001f) yield break;
        Quaternion to = Quaternion.LookRotation(direction);
        for (float elapsed = 0f; elapsed < entranceTurnDuration; elapsed += Time.deltaTime)
        {
            camera.transform.rotation = Quaternion.Slerp(from, to,
                Mathf.SmoothStep(0f, 1f, elapsed / entranceTurnDuration));
            yield return null;
        }
        player.BeginCrouchedView(entranceLookTarget.position, Vector2.zero);
    }

    private IEnumerator PushFeedback()
    {
        AudioClip clip = pillowPushSounds != null && pillowPushSounds.Length > 0
            ? pillowPushSounds[Random.Range(0, pillowPushSounds.Length)] : null;
        if (clip != null)
        {
            if (pushAudio == null)
            {
                pushAudio = player.gameObject.AddComponent<AudioSource>();
                pushAudio.playOnAwake = false;
                pushAudio.spatialBlend = 0f;
            }
            pushAudio.pitch = Random.Range(0.92f, 1.08f);
            pushAudio.Stop();
            pushAudio.PlayOneShot(clip, pillowPushVolume);
        }
        var camera = Camera.main;
        if (camera == null) yield break;
        float fov = camera.fieldOfView;
        for (float elapsed = 0f; elapsed < pushFeedbackDuration; elapsed += Time.deltaTime)
        {
            camera.fieldOfView = fov - pushZoom * Mathf.Sin(Mathf.PI * elapsed / pushFeedbackDuration);
            yield return null;
        }
        camera.fieldOfView = fov;
    }
    private bool Near(Vector3 target, float radius) =>
        Mathf.Abs(player.transform.position.y - target.y) < 1.25f &&
        FlatDistance(player.transform.position, target) <= radius;
    private static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private IEnumerator PlayFortWarning()
    {
        if (fortWarningPlayed) yield break;
        fortWarningPlayed = true;
        yield return Say(whisper, whisperDialogue);
    }

    private IEnumerator Say(Block block, Flowchart flowchart = null)
    {
        bool done = false;
        if (block != null && (flowchart != null ? flowchart : block.GetComponent<Flowchart>()).ExecuteBlock(block, onComplete: () => done = true))
            yield return new WaitUntil(() => done);
    }

    private static IEnumerator PlaySound(AudioSource source, AudioClip clip, float fallbackDelay)
    {
        if (clip != null) source.PlayOneShot(clip);
        yield return new WaitForSeconds(clip != null ? clip.length : fallbackDelay);
    }

    private void ShowTask(string message)
    {
        taskLabel.text = message;
        taskLabel.gameObject.SetActive(true);
    }

    private void HideTask() => taskLabel.gameObject.SetActive(false);

    // Each resumable phase waits for player input; animations/dialogue finish first.
    public bool CanSaveCheckpoint => !caught && !lightingChanging && (checkpointPhase == 0 || checkpointPhase == 1 || checkpointPhase == 3 ||
        checkpointPhase == 5 || checkpointPhase == 7 || checkpointPhase == 9 || checkpointPhase == 10);
    public void OnCheckpointRestored()
    {
        fortCheckpointSaved = checkpointPhase >= 3;
        if (fortCheckpointSaved && playerBlocker2 != null) playerBlocker2.SetActive(true);
        if (!isActiveAndEnabled) return;
        if (checkpointPhase == 1) StartCoroutine(Encounter());
        else if (checkpointPhase == 3 || checkpointPhase == 5 || checkpointPhase == 7 || checkpointPhase == 9)
            StartCoroutine(EncounterFromCheckpoint());
    }
}
