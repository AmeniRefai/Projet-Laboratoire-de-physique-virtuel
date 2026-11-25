using UnityEngine;
using System.Collections;

public class RobotMixingController : MonoBehaviour
{
    [Header("Robot")]
    [Tooltip("The ROOT transform that moves. Do not assign only the animated mesh.")]
    public Transform robot;
    [Tooltip("Place this point in front of the result beaker, at the robot's standing height.")]
    public Transform mixingPoint;
    public Animator animator;
    public float speed = 1.5f;
    public float turnSpeed = 7f;

    [Tooltip("Use 180 if the robot model walks backwards when moving toward its destination. Use 0 if it already faces forward.")]
    public float modelForwardOffset = 180f;

    [Header("Timing")]
    public float idleBeforeMixing = 0.5f;
    public float mixingDuration = 2f;
    public float resultDuration = 2f;
    public float returnDelay = 1f;

    [Header("Result")]
    public GameObject resultLiquid;
    public ExperimentUI experimentUI;
    public PouringController pouringController;
    public LabManager labManager;
    public BeakerController blueBeaker;
    public BeakerController redBeaker;
    public BeakerController yellowBeaker;
    public BeakerController resultBeaker;

    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private Vector3 initialResultScale;
    private Color initialResultColor = Color.white;
    private Renderer resultRenderer;

    private Vector3 blueInitialScale;
    private Vector3 redInitialScale;
    private Vector3 yellowInitialScale;
    private bool sourceScalesSaved;
    private bool busy;
    private Coroutine currentRoutine;

    private static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");
    private static readonly int DoMixingHash = Animator.StringToHash("DoMixing");
    private static readonly int ShowResultHash = Animator.StringToHash("ShowResult");

    private void Start()
    {
        if (robot == null)
            robot = transform;

        initialPosition = robot.position;
        initialRotation = robot.rotation;

        if (animator != null)
            animator.applyRootMotion = false;

        if (resultLiquid != null)
        {
            initialResultScale = resultLiquid.transform.localScale;
            resultRenderer = resultLiquid.GetComponent<Renderer>();

            if (resultRenderer == null)
                resultRenderer = resultLiquid.GetComponentInChildren<Renderer>();

            if (resultRenderer != null)
                initialResultColor = resultRenderer.material.color;

            resultLiquid.SetActive(false);
        }

        SaveSourceScales();
        SetAnimationState(false, false, false);
    }

    public void MixBlueAndRed()
    {
        StartMix(new Color(0.5f, 0.1f, 0.8f), blueBeaker, redBeaker);
    }

    public void StartBlueRedMix() => MixBlueAndRed();

    public void MixBlueYellow()
    {
        StartMix(Color.green, blueBeaker, yellowBeaker);
    }

    public void StartBlueYellowMix() => MixBlueYellow();

    public void MixRedYellow()
    {
        StartMix(new Color(1f, 0.5f, 0f), redBeaker, yellowBeaker);
    }

    public void StartRedYellowMix() => MixRedYellow();

    private void StartMix(Color resultColor, BeakerController first, BeakerController second)
    {
        if (busy)
            return;

        if (robot == null)
            robot = transform;

        if (mixingPoint == null)
        {
            Debug.LogError("RobotMixingController: Assign Mixing Point in the Inspector.");
            return;
        }

        if (resultBeaker == null || resultLiquid == null)
            Debug.LogWarning("Assign Result Beaker and Result Liquid in the Inspector.");

        if (currentRoutine != null)
            StopCoroutine(currentRoutine);

        currentRoutine = StartCoroutine(MixRoutine(resultColor, first, second));
    }

    private IEnumerator MixRoutine(Color resultColor, BeakerController first, BeakerController second)
    {
        busy = true;

        // 1) Walk to the point placed in front of the result beaker.
        SetAnimationState(true, false, false);
        Vector3 destination = mixingPoint.position;
        destination.y = initialPosition.y;
        yield return MoveTo(destination);

        // Face the result beaker (or the mixing point if no result beaker is assigned).
        Vector3 lookTarget = resultBeaker != null ? resultBeaker.transform.position : mixingPoint.position;
        yield return RotateTowards(lookTarget);

        // 2) Stop walking, wait briefly, then mix.
        SetAnimationState(false, false, false);
        yield return new WaitForSeconds(idleBeforeMixing);

        SetAnimationState(false, true, false);

        if (pouringController != null)
            pouringController.CreateDrop();

        yield return AnimateSourceLiquids(first, second);

        // Call the lab logic ONCE, after the mixing animation, not every frame.
        if (labManager != null)
        {
            if (first == blueBeaker && second == redBeaker)
                labManager.MixBlueRed();
            else if (first == blueBeaker && second == yellowBeaker)
                labManager.MixBlueYellow();
            else
                labManager.MixRedYellow();
        }

        SetAnimationState(false, false, true);

        // 3) Reveal and color the liquid in the result beaker.
        if (resultLiquid != null)
            yield return AnimateResult(resultColor);

        // 4) Show the experiment result.
        ShowResultMessage(first, second);

        yield return new WaitForSeconds(returnDelay);

        // 5) Return to the exact starting position and rotation.
        SetAnimationState(true, false, false);
        yield return MoveTo(initialPosition);
        yield return RotateToInitial();

        SetAnimationState(false, false, false);
        busy = false;
        currentRoutine = null;
    }

    private IEnumerator MoveTo(Vector3 destination)
    {
        destination.y = initialPosition.y;

        while (Vector3.Distance(robot.position, destination) > 0.03f)
        {
            Vector3 direction = destination - robot.position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.0001f)
                RotateStep(direction);

            robot.position = Vector3.MoveTowards(
                robot.position,
                destination,
                speed * Time.deltaTime
            );

            yield return null;
        }

        robot.position = destination;
    }

    private IEnumerator RotateTowards(Vector3 target)
    {
        Vector3 direction = target - robot.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
            yield break;

        Quaternion targetRotation = GetFacingRotation(direction);

        while (Quaternion.Angle(robot.rotation, targetRotation) > 1f)
        {
            robot.rotation = Quaternion.Slerp(
                robot.rotation,
                targetRotation,
                turnSpeed * Time.deltaTime
            );
            yield return null;
        }

        robot.rotation = targetRotation;
    }

    private void RotateStep(Vector3 direction)
    {
        Quaternion targetRotation = GetFacingRotation(direction);
        robot.rotation = Quaternion.Slerp(
            robot.rotation,
            targetRotation,
            turnSpeed * Time.deltaTime
        );
    }

    private Quaternion GetFacingRotation(Vector3 direction)
    {
        return Quaternion.LookRotation(direction.normalized) *
               Quaternion.Euler(0f, modelForwardOffset, 0f);
    }

    private IEnumerator RotateToInitial()
    {
        while (Quaternion.Angle(robot.rotation, initialRotation) > 1f)
        {
            robot.rotation = Quaternion.Slerp(
                robot.rotation,
                initialRotation,
                turnSpeed * Time.deltaTime
            );
            yield return null;
        }

        robot.rotation = initialRotation;
    }

    private IEnumerator AnimateSourceLiquids(BeakerController first, BeakerController second)
    {
        float elapsed = 0f;

        while (elapsed < mixingDuration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / mixingDuration);

            ScaleLiquid(first, progress);
            ScaleLiquid(second, progress);

            yield return null;
        }

        ScaleLiquid(first, 1f);
        ScaleLiquid(second, 1f);
    }

    private void ScaleLiquid(BeakerController beaker, float progress)
    {
        if (beaker == null || beaker.liquidRenderer == null)
            return;

        Vector3 startScale = GetSavedScale(beaker);
        Vector3 endScale = new Vector3(startScale.x, 0.02f, startScale.z);

        beaker.liquidRenderer.transform.localScale =
            Vector3.Lerp(startScale, endScale, progress);
    }

    private Vector3 GetSavedScale(BeakerController beaker)
    {
        if (beaker == blueBeaker) return blueInitialScale;
        if (beaker == redBeaker) return redInitialScale;
        if (beaker == yellowBeaker) return yellowInitialScale;
        return Vector3.one;
    }

    private IEnumerator AnimateResult(Color targetColor)
    {
        if (resultRenderer == null && resultLiquid != null)
        {
            resultRenderer = resultLiquid.GetComponent<Renderer>();
            if (resultRenderer == null)
                resultRenderer = resultLiquid.GetComponentInChildren<Renderer>();
        }

        resultLiquid.SetActive(true);
        resultLiquid.transform.localScale =
            new Vector3(initialResultScale.x, 0.02f, initialResultScale.z);

        float elapsed = 0f;
        while (elapsed < resultDuration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / resultDuration);

            resultLiquid.transform.localScale = Vector3.Lerp(
                new Vector3(initialResultScale.x, 0.02f, initialResultScale.z),
                initialResultScale,
                progress
            );

            if (resultRenderer != null)
                resultRenderer.material.color = Color.Lerp(initialResultColor, targetColor, progress);

            yield return null;
        }

        resultLiquid.transform.localScale = initialResultScale;

        if (resultRenderer != null)
            resultRenderer.material.color = targetColor;
    }

    private void ShowResultMessage(BeakerController first, BeakerController second)
    {
        if (experimentUI == null)
            return;

        if (first == blueBeaker && second == redBeaker)
            experimentUI.ShowBlueRed();
        else if (first == blueBeaker && second == yellowBeaker)
            experimentUI.ShowBlueYellow();
        else
            experimentUI.ShowRedYellow();
    }

    private void SaveSourceScales()
    {
        if (blueBeaker != null && blueBeaker.liquidRenderer != null)
            blueInitialScale = blueBeaker.liquidRenderer.transform.localScale;

        if (redBeaker != null && redBeaker.liquidRenderer != null)
            redInitialScale = redBeaker.liquidRenderer.transform.localScale;

        if (yellowBeaker != null && yellowBeaker.liquidRenderer != null)
            yellowInitialScale = yellowBeaker.liquidRenderer.transform.localScale;

        sourceScalesSaved = true;
    }

    private void SetAnimationState(bool walking, bool mixing, bool showingResult)
    {
        if (animator == null)
            return;

        animator.SetBool(IsWalkingHash, walking);
        animator.SetBool(DoMixingHash, mixing);
        animator.SetBool(ShowResultHash, showingResult);
    }

    public void ResetExperiment()
    {
        if (currentRoutine != null)
            StopCoroutine(currentRoutine);

        StopAllCoroutines();
        currentRoutine = null;
        busy = false;

        if (robot == null)
            robot = transform;

        robot.position = initialPosition;
        robot.rotation = initialRotation;

        SetAnimationState(false, false, false);

        if (resultLiquid != null)
        {
            resultLiquid.SetActive(false);
            resultLiquid.transform.localScale = initialResultScale;

            if (resultRenderer != null)
                resultRenderer.material.color = initialResultColor;
        }

        if (sourceScalesSaved)
        {
            ResetSource(blueBeaker, blueInitialScale);
            ResetSource(redBeaker, redInitialScale);
            ResetSource(yellowBeaker, yellowInitialScale);
        }

        if (labManager != null)
            labManager.ResetExperiment();

        Debug.Log("Experiment Reset!");
    }

    private void ResetSource(BeakerController beaker, Vector3 savedScale)
    {
        if (beaker == null)
            return;

        beaker.ResetLiquid();

        if (beaker.liquidRenderer != null)
            beaker.liquidRenderer.transform.localScale = savedScale;
    }

    public void ResetRobot()
    {
        ResetExperiment();
    }
}
