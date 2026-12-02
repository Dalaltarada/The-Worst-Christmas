using Fungus;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using System.Collections;
using UnityStandardAssets.Characters.FirstPerson;

[CheckpointState("IsActive", "IsComplete", "inBed", "standingPosition", "standingRotation", "standingCameraPosition", "standingCameraRotation", "sleepingEyePosition", "controllerWasEnabled", "previousMovementLock")]
public sealed class GoToBedTask : MonoBehaviour, ICheckpointParticipant
{
    [SerializeField] private Text taskLabel;
    [SerializeField] private BedTaskInteractable bedInteraction;
    [Header("Assign the bedtime dialogue when it is ready")]
    [SerializeField] private Flowchart bedDialogue;
    [SerializeField] private string bedDialogueBlock = "New Block";
    [SerializeField] private UnityEvent onBedDialogueFinished = new UnityEvent();
    [Header("Wake-up transition")]
    [SerializeField] private UnityEvent onWakeUp = new UnityEvent();
    [SerializeField] private GameObject parents;
    [SerializeField] private SayDialog blackScreenDialogue;
    [SerializeField] private SayDialog normalDialogue;
    [SerializeField] private EyeOpeningGraphic eyelids;
    [SerializeField, Min(0.1f)] private float eyeOpeningDuration = 2f;
    [SerializeField] private bool wakeUpInBed;
    [SerializeField] private AudioClip getUpSound;
    private AudioSource getUpAudio;
    [Tooltip("World-space focus matching the ending scene's initial bedside view.")]
    [SerializeField] private Vector3 sleepingLookTarget;
    private bool inBed;
    private CharacterController wakingController;
    private Transform wakingCamera;
    private Vector3 standingPosition, standingCameraPosition, sleepingEyePosition;
    private Quaternion standingRotation, standingCameraRotation;
    private bool controllerWasEnabled;

#if UNITY_EDITOR
    [Header("Play Mode Testing")]
    [Tooltip("Starts at the eye-opening transition after 'An hour later...' and plays the remaining bedtime dialogue.")]
    [SerializeField] private bool testStartAfterAnHourLater;
    [SerializeField] private Intro intro;
    [SerializeField] private ParentsArrival parentsArrival;
    private Block testWakeUpBlock;
    private int testWakeUpCommandIndex;
#endif

    private FirstPersonController wakingPlayer;
    private bool previousMovementLock;
    private bool openingEyes;

    public bool IsActive { get; private set; }
    public bool IsComplete { get; private set; }

    private void Awake()
    {
        taskLabel.gameObject.SetActive(false);
        bedInteraction.enabled = false;
#if UNITY_EDITOR
        if (GameSave.IsRestoring || !testStartAfterAnHourLater) return;

        var block = bedDialogue == null ? null : bedDialogue.FindBlock(bedDialogueBlock);
        int commandIndex = block == null ? -1 : block.CommandList.FindIndex(command => command is OpenEyesAfterSleep);
        if (commandIndex < 0 || intro == null || parentsArrival == null)
        {
            Debug.LogError("The bedtime test needs the wake-up command, Intro, and Parents Arrival.", this);
            return;
        }

        testWakeUpBlock = block;
        testWakeUpCommandIndex = commandIndex;
        intro.enabled = false;
        parentsArrival.enabled = false;
#endif
    }

#if UNITY_EDITOR
    private IEnumerator Start()
    {
        if (testWakeUpBlock == null) yield break;
        IsComplete = true;
        yield return null;
        if (!bedDialogue.ExecuteBlock(testWakeUpBlock, testWakeUpCommandIndex, BedDialogueFinished))
            Debug.LogError("Could not start the wake-up dialogue for testing.", this);
    }
#endif

    public void RestoreAfterBedtime()
    {
        StopAllCoroutines();
        RestoreStandingPose();
        FinishOpeningEyes();
        IsComplete = true;
        IsActive = false;
        parents.SetActive(false);
        bedInteraction.enabled = false;
        taskLabel.gameObject.SetActive(false);
#if UNITY_EDITOR
        testWakeUpBlock = null;
#endif
    }

    public void ActivateTask()
    {
        if (IsActive || IsComplete) return;
        IsActive = true;
        taskLabel.text = "Task: Go to bed";
        taskLabel.gameObject.SetActive(true);
        bedInteraction.enabled = true;
    }

    public void InteractWithBed()
    {
        if (!IsActive || Time.timeScale == 0f) return;
        var block = bedDialogue == null ? null : bedDialogue.FindBlock(bedDialogueBlock);
        if (block == null)
        {
            Debug.Log("Assign Bed Dialogue and its block on the go to bed task object.", this);
            return;
        }
        if (!bedDialogue.ExecuteBlock(block, onComplete: BedDialogueFinished)) return;
        IsActive = false;
        IsComplete = true;
        bedInteraction.enabled = false;
        taskLabel.gameObject.SetActive(false);
    }

    public IEnumerator OpenEyes()
    {
        if (parents != null) parents.SetActive(false);
        openingEyes = true;
        wakingPlayer = FindObjectOfType<FirstPersonController>();
        if (wakingPlayer != null)
        {
            previousMovementLock = wakingPlayer.disableMovement;
            wakingPlayer.disableMovement = true;
            if (wakeUpInBed && bedInteraction != null && Camera.main != null)
            {
                var bed = bedInteraction.GetComponent<Collider>();
                wakingController = wakingPlayer.GetComponent<CharacterController>();
                if (bed != null && wakingController != null)
                {
                    wakingCamera = Camera.main.transform;
                    standingPosition = wakingPlayer.transform.position;
                    standingRotation = wakingPlayer.transform.rotation;
                    standingCameraPosition = wakingCamera.localPosition;
                    standingCameraRotation = wakingCamera.localRotation;
                    controllerWasEnabled = wakingController.enabled;
                    wakingController.enabled = false;
                    sleepingEyePosition = bed.bounds.center;
                    sleepingEyePosition.y = bed.bounds.max.y + .25f;
                    inBed = true;
                    wakingPlayer.transform.position += sleepingEyePosition - wakingCamera.position;
                    // Match EndingSequence's opening LookAt, rather than retaining
                    // the arbitrary direction used to interact with the bed.
                    wakingCamera.LookAt(sleepingLookTarget);
                }
            }
        }
        eyelids.Openness = 0;
        eyelids.gameObject.SetActive(true);
        onWakeUp.Invoke();
        if (blackScreenDialogue != null) blackScreenDialogue.SetActive(false);
        if (normalDialogue != null) SayDialog.ActiveSayDialog = normalDialogue;
        yield return null;
        for (float elapsed = 0; elapsed < eyeOpeningDuration; elapsed += Time.deltaTime)
        {
            eyelids.Openness = Mathf.SmoothStep(0, 1, elapsed / eyeOpeningDuration);
            yield return null;
        }
        FinishOpeningEyes();
    }

    public void FinishOpeningEyes()
    {
        if (!openingEyes) return;
        openingEyes = false;
        if (eyelids != null)
        {
            eyelids.Openness = 1;
            eyelids.gameObject.SetActive(false);
        }
        if (wakingPlayer != null && !inBed) wakingPlayer.disableMovement = previousMovementLock;
    }

    private void LateUpdate()
    {
        if (!inBed || wakingPlayer == null || wakingCamera == null) return;
        wakingPlayer.disableMovement = true;
        wakingPlayer.transform.position += sleepingEyePosition - wakingCamera.position;
        wakingCamera.LookAt(sleepingLookTarget);
    }

    private void BedDialogueFinished()
    {
        if (inBed) StartCoroutine(GetUp());
        else onBedDialogueFinished.Invoke();
    }

    private IEnumerator GetUp()
    {
        taskLabel.text = "Press E to get up";
        taskLabel.gameObject.SetActive(true);
        // Do not reuse a key press which dismissed the last dialogue line.
        yield return null;
        while (Time.timeScale == 0f || !Input.GetKeyDown(KeyCode.E)) yield return null;
        if (getUpSound != null)
        {
            if (getUpAudio == null)
            {
                getUpAudio = gameObject.AddComponent<AudioSource>();
                getUpAudio.playOnAwake = false;
                getUpAudio.spatialBlend = 0f;
            }
            getUpAudio.PlayOneShot(getUpSound);
        }
        taskLabel.gameObject.SetActive(false);
        Vector3 from = wakingPlayer.transform.position;
        Quaternion rotation = wakingPlayer.transform.rotation;
        Vector3 cameraPosition = wakingCamera.localPosition;
        Quaternion cameraRotation = wakingCamera.localRotation;
        inBed = false;
        const float duration = 1.6f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
        {
            float blend = Mathf.SmoothStep(0, 1, elapsed / duration);
            wakingPlayer.disableMovement = true;
            wakingPlayer.transform.SetPositionAndRotation(Vector3.Lerp(from, standingPosition, blend),
                Quaternion.Slerp(rotation, standingRotation, blend));
            wakingCamera.localPosition = Vector3.Lerp(cameraPosition, standingCameraPosition, blend)
                + Vector3.up * Mathf.Sin(blend * Mathf.PI) * .08f;
            wakingCamera.localRotation = Quaternion.Slerp(cameraRotation, standingCameraRotation, blend);
            yield return null;
        }
        RestoreStandingPose();
        onBedDialogueFinished.Invoke();
    }

    private void RestoreStandingPose()
    {
        if (wakingController == null) return;
        inBed = false;
        wakingPlayer.transform.SetPositionAndRotation(standingPosition, standingRotation);
        wakingCamera.localPosition = standingCameraPosition;
        wakingCamera.localRotation = standingCameraRotation;
        wakingPlayer.SynchronizeScriptedView();
        wakingController.enabled = controllerWasEnabled;
        wakingPlayer.disableMovement = previousMovementLock;
        wakingController = null;
        taskLabel.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        RestoreStandingPose();
        FinishOpeningEyes();
    }

    public bool CanSaveCheckpoint => !openingEyes && (inBed || wakingController == null);
    public void OnCheckpointRestored()
    {
        if (!inBed) return;
        wakingPlayer = FindObjectOfType<FirstPersonController>();
        wakingCamera = Camera.main.transform;
        wakingController = wakingPlayer.GetComponent<CharacterController>();
        wakingController.enabled = false;
        wakingPlayer.disableMovement = true;
        StartCoroutine(GetUp());
    }
}
