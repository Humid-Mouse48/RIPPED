using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

public enum FingerInput
{
    Trigger,
    Grip,
    Thumb
}

[Serializable]
public sealed class FingerChain
{
    public string label = "Finger";
    public FingerInput input = FingerInput.Trigger;
    public Transform[] bones = new Transform[0];
    public float maxAngleDegrees = 80f;
    public Vector3 curlAxis = Vector3.right;
    public Vector3[] jointAxes = new Vector3[0];
    [Range(0.3f, 1.2f)] public float jointFalloff = 1f;
}

[DefaultExecutionOrder(300)]
public sealed class HandFingerCurl : MonoBehaviour
{
    private const string RollKeyPrefix = "ripped.curlroll.";
    private const string ThumbRollKeyPrefix = "ripped.thumbroll.";
    private const float DefaultLeftRoll = 90f;
    private const float DefaultRightRoll = 270f;
    private const float DefaultThumbRoll = 180f;

    [SerializeField] private XRNode handNode = XRNode.LeftHand;
    [SerializeField] private Transform handBone;
    [SerializeField] private FingerChain[] chains = new FingerChain[0];
    [SerializeField] private float closeSpeed = 18f;
    [SerializeField] private float openSpeed = 12f;
    [SerializeField] private bool readFromDevice = true;
    [SerializeField] private bool usePreviewValues;
    [SerializeField, Range(0f, 1f)] private float previewTrigger;
    [SerializeField, Range(0f, 1f)] private float previewGrip;
    [SerializeField, Range(0f, 1f)] private float previewThumb;

    private Quaternion[][] restRotations;
    private Vector3[][] baseAxes;
    private Vector3[][] fingerAxes;
    private float[] currentCurl;
    private float triggerTarget;
    private float gripTarget;
    private float thumbTarget;

    public XRNode Node => handNode;
    public float TriggerValue => triggerTarget;
    public float GripValue => gripTarget;
    public float ThumbValue => thumbTarget;

    private static float DefaultRoll(XRNode node)
    {
        return node == XRNode.RightHand ? DefaultRightRoll : DefaultLeftRoll;
    }

    public static float SavedRoll(XRNode node)
    {
        return PlayerPrefs.GetFloat(RollKeyPrefix + node, DefaultRoll(node));
    }

    public static float SavedThumbRoll(XRNode node)
    {
        return PlayerPrefs.GetFloat(ThumbRollKeyPrefix + node, DefaultThumbRoll);
    }

    public static void SetRoll(XRNode node, float degrees)
    {
        PlayerPrefs.SetFloat(RollKeyPrefix + node, degrees);
        PlayerPrefs.Save();

        HandFingerCurl[] all = FindObjectsByType<HandFingerCurl>(FindObjectsSortMode.None);

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].handNode == node)
            {
                all[i].ApplyRoll(degrees);
            }
        }
    }

    public static void SetThumbRoll(XRNode node, float degrees)
    {
        PlayerPrefs.SetFloat(ThumbRollKeyPrefix + node, degrees);
        PlayerPrefs.Save();

        HandFingerCurl[] all = FindObjectsByType<HandFingerCurl>(FindObjectsSortMode.None);

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].handNode == node)
            {
                all[i].ApplyRoll(SavedRoll(node));
            }
        }
    }

    private void Awake()
    {
        CaptureRestPose();
    }

    private void Update()
    {
        if (usePreviewValues)
        {
            triggerTarget = previewTrigger;
            gripTarget = previewGrip;
            thumbTarget = previewThumb;
            return;
        }

        if (readFromDevice)
        {
            ReadDevice();
        }
    }

    private void LateUpdate()
    {
        if (restRotations == null || restRotations.Length != chains.Length)
        {
            CaptureRestPose();
            PrepareAxes();
        }

        for (int i = 0; i < chains.Length; i++)
        {
            FingerChain chain = chains[i];
            float target = Mathf.Clamp01(TargetFor(chain.input));
            float speed = target > currentCurl[i] ? closeSpeed : openSpeed;
            currentCurl[i] = Mathf.MoveTowards(currentCurl[i], target, speed * Time.deltaTime);
            ApplyChain(i, chain);
        }
    }

    public void Configure(XRNode node, Transform hand, FingerChain[] fingerChains)
    {
        handNode = node;
        handBone = hand;
        chains = fingerChains;
        restRotations = null;
        baseAxes = null;
    }

    public void SetRemoteValues(float trigger, float grip, float thumb)
    {
        readFromDevice = false;
        triggerTarget = Mathf.Clamp01(trigger);
        gripTarget = Mathf.Clamp01(grip);
        thumbTarget = Mathf.Clamp01(thumb);
    }

    public void SetDeviceReading(bool enabled)
    {
        readFromDevice = enabled;
    }

    private void ReadDevice()
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(handNode);

        if (!device.isValid)
        {
            triggerTarget = 0f;
            gripTarget = 0f;
            thumbTarget = 0f;
            return;
        }

        triggerTarget = device.TryGetFeatureValue(CommonUsages.trigger, out float trigger) ? trigger : 0f;
        gripTarget = device.TryGetFeatureValue(CommonUsages.grip, out float grip) ? grip : 0f;

        bool thumbActive = ReadBool(device, CommonUsages.primaryButton)
            || ReadBool(device, CommonUsages.secondaryButton)
            || ReadBool(device, CommonUsages.primaryTouch)
            || ReadBool(device, CommonUsages.secondaryTouch)
            || ReadBool(device, CommonUsages.primary2DAxisTouch);

        thumbTarget = thumbActive ? 1f : 0f;
    }

    private static bool ReadBool(InputDevice device, InputFeatureUsage<bool> usage)
    {
        return device.TryGetFeatureValue(usage, out bool value) && value;
    }

    private float TargetFor(FingerInput input)
    {
        switch (input)
        {
            case FingerInput.Trigger:
                return triggerTarget;
            case FingerInput.Grip:
                return gripTarget;
            default:
                return thumbTarget;
        }
    }

    private void ApplyChain(int chainIndex, FingerChain chain)
    {
        Quaternion[] rest = restRotations[chainIndex];
        Vector3 fallbackAxis = chain.curlAxis.sqrMagnitude > 0.0001f ? chain.curlAxis.normalized : Vector3.right;
        bool hasJointAxes = chain.jointAxes != null && chain.jointAxes.Length >= chain.bones.Length;

        for (int j = 0; j < chain.bones.Length && j < rest.Length; j++)
        {
            Transform bone = chain.bones[j];

            if (bone == null)
            {
                continue;
            }

            Vector3 axis = fallbackAxis;

            if (hasJointAxes && chain.jointAxes[j].sqrMagnitude > 0.0001f)
            {
                axis = chain.jointAxes[j].normalized;
            }

            float angle = chain.maxAngleDegrees * currentCurl[chainIndex] * Mathf.Pow(chain.jointFalloff, j);
            bone.localRotation = rest[j] * Quaternion.AngleAxis(angle, axis);
        }
    }

    private void CaptureRestPose()
    {
        restRotations = new Quaternion[chains.Length][];
        currentCurl = new float[chains.Length];

        for (int i = 0; i < chains.Length; i++)
        {
            Transform[] bones = chains[i].bones;
            restRotations[i] = new Quaternion[bones.Length];

            for (int j = 0; j < bones.Length; j++)
            {
                restRotations[i][j] = bones[j] != null ? bones[j].localRotation : Quaternion.identity;
            }
        }
    }

    private void PrepareAxes()
    {
        baseAxes = new Vector3[chains.Length][];
        fingerAxes = new Vector3[chains.Length][];
        Vector3 knuckle = KnuckleDirection();

        for (int i = 0; i < chains.Length; i++)
        {
            FingerChain chain = chains[i];
            int count = chain.bones.Length;
            baseAxes[i] = new Vector3[count];
            fingerAxes[i] = new Vector3[count];

            if (count == 0 || chain.bones[0] == null)
            {
                continue;
            }

            Vector3 direction = ChainDirection(chain);
            Vector3 axisWorld = InitialWorldAxis(chain);
            Vector3 intended = Vector3.Cross(axisWorld, direction);
            intended = intended.sqrMagnitude > 0.0001f ? intended.normalized : Vector3.zero;

            if (chain.input != FingerInput.Thumb && knuckle.sqrMagnitude > 0.0001f)
            {
                Vector3 hinge = Vector3.ProjectOnPlane(knuckle, direction);

                if (hinge.magnitude > 0.5f)
                {
                    hinge.Normalize();

                    if (intended.sqrMagnitude > 0.0001f && Vector3.Dot(Vector3.Cross(hinge, direction), intended) < 0f)
                    {
                        hinge = -hinge;
                    }

                    axisWorld = hinge;
                    intended = Vector3.Cross(hinge, direction).normalized;
                }
            }

            for (int j = 0; j < count; j++)
            {
                Transform bone = chain.bones[j];
                Quaternion inverse = bone != null ? Quaternion.Inverse(bone.rotation) : Quaternion.identity;
                baseAxes[i][j] = inverse * axisWorld;
                fingerAxes[i][j] = inverse * direction;
            }

            if (intended.sqrMagnitude > 0.0001f)
            {
                Transform first = chain.bones[0];
                Transform tip = TipOf(chain);
                Quaternion saved = first.localRotation;
                Vector3 before = tip.position;
                first.localRotation = saved * Quaternion.AngleAxis(15f, baseAxes[i][0]);
                Vector3 after = tip.position;
                first.localRotation = saved;

                if (Vector3.Dot(after - before, intended) < 0f)
                {
                    for (int j = 0; j < count; j++)
                    {
                        baseAxes[i][j] = -baseAxes[i][j];
                    }
                }
            }
        }

        ApplyRoll(SavedRoll(handNode));
    }

    private void ApplyRoll(float degrees)
    {
        if (baseAxes == null || baseAxes.Length != chains.Length)
        {
            return;
        }

        float thumbDegrees = degrees + SavedThumbRoll(handNode);

        for (int i = 0; i < chains.Length; i++)
        {
            FingerChain chain = chains[i];
            int count = chain.bones.Length;

            if (count == 0 || baseAxes[i].Length != count)
            {
                continue;
            }

            float chainDegrees = chain.input == FingerInput.Thumb ? thumbDegrees : degrees;
            Vector3[] axes = new Vector3[count];

            for (int j = 0; j < count; j++)
            {
                Vector3 around = fingerAxes[i][j].sqrMagnitude > 0.0001f ? fingerAxes[i][j].normalized : Vector3.forward;
                axes[j] = Quaternion.AngleAxis(chainDegrees, around) * baseAxes[i][j];
            }

            chain.jointAxes = axes;
            chain.curlAxis = axes[0];
        }
    }

    private static Transform TipOf(FingerChain chain)
    {
        Transform last = chain.bones[chain.bones.Length - 1];
        return last.childCount > 0 ? last.GetChild(0) : last;
    }

    private Vector3 ChainDirection(FingerChain chain)
    {
        Vector3 direction = TipOf(chain).position - chain.bones[0].position;

        if (direction.sqrMagnitude > 0.000001f)
        {
            return direction.normalized;
        }

        return handBone != null ? handBone.forward : transform.forward;
    }

    private static Vector3 InitialWorldAxis(FingerChain chain)
    {
        Vector3 local = chain.curlAxis;

        if (chain.jointAxes != null && chain.jointAxes.Length > 0 && chain.jointAxes[0].sqrMagnitude > 0.0001f)
        {
            local = chain.jointAxes[0];
        }

        Vector3 world = chain.bones[0].rotation * local;
        return world.sqrMagnitude > 0.0001f ? world.normalized : Vector3.right;
    }

    private Vector3 KnuckleDirection()
    {
        List<Vector3> bases = new List<Vector3>();

        for (int i = 0; i < chains.Length; i++)
        {
            if (chains[i].input != FingerInput.Thumb && chains[i].bones.Length > 0 && chains[i].bones[0] != null)
            {
                bases.Add(chains[i].bones[0].position);
            }
        }

        if (bases.Count < 2)
        {
            return Vector3.zero;
        }

        float widest = 0f;
        Vector3 best = Vector3.zero;

        for (int a = 0; a < bases.Count; a++)
        {
            for (int b = a + 1; b < bases.Count; b++)
            {
                Vector3 line = bases[b] - bases[a];

                if (line.sqrMagnitude > widest)
                {
                    widest = line.sqrMagnitude;
                    best = line;
                }
            }
        }

        return best.sqrMagnitude > 0.000001f ? best.normalized : Vector3.zero;
    }

    [ContextMenu("Auto Assign Chains From Hand Bone")]
    private void AutoAssignChains()
    {
        if (handBone == null)
        {
            Debug.LogWarning("Assign the hand bone first.", this);
            return;
        }

        FingerInput[] defaultInputs = { FingerInput.Trigger, FingerInput.Grip, FingerInput.Thumb, FingerInput.Grip };
        List<FingerChain> found = new List<FingerChain>();

        for (int c = 0; c < handBone.childCount; c++)
        {
            List<Transform> bones = new List<Transform>();
            Transform current = handBone.GetChild(c);

            while (current != null)
            {
                bones.Add(current);
                current = current.childCount > 0 ? current.GetChild(0) : null;
            }

            FingerChain chain = new FingerChain();
            chain.label = "Finger " + c + " (" + handBone.GetChild(c).name + ")";
            chain.input = defaultInputs[Mathf.Min(c, defaultInputs.Length - 1)];
            chain.bones = bones.ToArray();
            found.Add(chain);
        }

        chains = found.ToArray();

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    [ContextMenu("Reset To Rest Pose")]
    private void ResetToRestPose()
    {
        if (restRotations == null)
        {
            return;
        }

        for (int i = 0; i < chains.Length && i < restRotations.Length; i++)
        {
            for (int j = 0; j < chains[i].bones.Length && j < restRotations[i].Length; j++)
            {
                if (chains[i].bones[j] != null)
                {
                    chains[i].bones[j].localRotation = restRotations[i][j];
                }
            }
        }
    }
}
