using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

[DefaultExecutionOrder(350)]
public sealed class MonkeAvatar : MonoBehaviour
{
    private sealed class Arm
    {
        public XRNode node;
        public float side;
        public Transform shoulder;
        public Transform upper;
        public Transform lower;
        public Transform hand;
        public Transform target;
        public Transform anchor;
        public Quaternion upperRest;
        public Quaternion lowerRest;
        public Quaternion handCorrection;
        public float palmOffset;
        public Vector3 shoulderBase;
        public Vector3 handBaseScale;
        public Vector3 fingerWeights;
    }

    [SerializeField] private Transform modelRoot;
    [SerializeField] private Transform headTarget;
    [SerializeField] private Transform leftHandTarget;
    [SerializeField] private Transform rightHandTarget;
    [SerializeField] private Transform leftTrackedAnchor;
    [SerializeField] private Transform rightTrackedAnchor;
    [SerializeField] private float armLengthMeters = 0.8f;
    [SerializeField] private float bodyBackOffset = 0.08f;
    [SerializeField] private float yawFollowSpeed = 10f;
    [Tooltip("True for the avatar you control. Remote players' avatars must be false so everyone else still sees their full body and head.")]
    [SerializeField] private bool isLocalPlayer = true;
    [SerializeField] private bool hideBodyForLocalPlayer = true;
    [SerializeField] private float minElbowSideDistance = 0.1f;
    [Tooltip("Only used when Auto Detect Palm is off or fails.")]
    [SerializeField] private Vector3 restPalmDirection = Vector3.down;
    [SerializeField] private bool autoDetectPalm = true;
    [SerializeField] private bool flipLeftCurl;
    [SerializeField] private bool flipRightCurl;
    [Tooltip("Spins the finger curl plane around the fingers. Try 90 or -90 if the fingers still curl sideways.")]
    [SerializeField] private float curlRollDegrees;
    [SerializeField] private float leftHandRollDegrees;
    [SerializeField] private float rightHandRollDegrees;

    private readonly List<Transform> allBones = new List<Transform>();
    private readonly List<Mesh> createdMeshes = new List<Mesh>();
    private readonly List<Material> colorMaterials = new List<Material>();
    private Arm leftArm;
    private Arm rightArm;
    private Quaternion alignment = Quaternion.identity;
    private Quaternion yawRotation = Quaternion.identity;
    private Vector3 headOffsetInModel;
    private Color tint = Color.white;
    private bool hasTint;
    private bool colorsReady;
    private bool ready;

    public bool IsLocalPlayer => isLocalPlayer;

    public void Configure(Transform model, Transform head, Transform leftTarget, Transform rightTarget, Transform leftAnchor, Transform rightAnchor)
    {
        modelRoot = model;
        headTarget = head;
        leftHandTarget = leftTarget;
        rightHandTarget = rightTarget;
        leftTrackedAnchor = leftAnchor;
        rightTrackedAnchor = rightAnchor;
    }

    public void SetLocalPlayer(bool local)
    {
        isLocalPlayer = local;
    }

    public void ApplyColor(Color color)
    {
        tint = color;
        hasTint = true;
        if (colorsReady)
        {
            ApplyTint();
        }
    }

    private void OnProfileChanged()
    {
        if (isLocalPlayer)
        {
            ApplyColor(MonkeProfile.CurrentColor);
        }
    }

    private void ApplyTint()
    {
        Color shown = tint * HandCalibration.Brightness;
        shown.a = 1f;

        for (int i = 0; i < colorMaterials.Count; i++)
        {
            Material material = colorMaterials[i];
            if (material == null)
            {
                continue;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", shown);
            }

            if (material.HasProperty("baseColorFactor"))
            {
                material.SetColor("baseColorFactor", shown);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", shown);
            }

            MakeMatte(material);
        }
    }

    private static void MakeMatte(Material material)
    {
        if (material.HasProperty("_Metallic"))
        {
            material.SetFloat("_Metallic", 0f);
        }

        if (material.HasProperty("_Smoothness"))
        {
            material.SetFloat("_Smoothness", 0f);
        }

        if (material.HasProperty("_Glossiness"))
        {
            material.SetFloat("_Glossiness", 0f);
        }

        if (material.HasProperty("metallicFactor"))
        {
            material.SetFloat("metallicFactor", 0f);
        }

        if (material.HasProperty("roughnessFactor"))
        {
            material.SetFloat("roughnessFactor", 1f);
        }

        if (material.HasProperty("_SpecularHighlights"))
        {
            material.SetFloat("_SpecularHighlights", 0f);
        }

        if (material.HasProperty("_EnvironmentReflections"))
        {
            material.SetFloat("_EnvironmentReflections", 0f);
        }

        material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
    }

    private void OnCalibrationChanged()
    {
        if (colorsReady)
        {
            ApplyTint();
        }
    }

    private void OnDestroy()
    {
        MonkeProfile.Changed -= OnProfileChanged;
        HandCalibration.Changed -= OnCalibrationChanged;

        for (int i = 0; i < colorMaterials.Count; i++)
        {
            if (colorMaterials[i] != null)
            {
                Destroy(colorMaterials[i]);
            }
        }

        for (int i = 0; i < createdMeshes.Count; i++)
        {
            if (createdMeshes[i] != null)
            {
                Destroy(createdMeshes[i]);
            }
        }
    }

    private void Start()
    {
        if (modelRoot == null || headTarget == null)
        {
            Debug.LogError("MonkeAvatar is missing its model or head reference.", this);
            enabled = false;
            return;
        }

        modelRoot.GetComponentsInChildren<Transform>(true, allBones);

        Transform shoulderL = FindBone("ShoulderL");
        Transform shoulderR = FindBone("ShoulderR");
        Transform upperL = FindBone("UpperArmL");
        Transform upperR = FindBone("UpperArmR");
        Transform lowerL = FindBone("LowerArmL");
        Transform lowerR = FindBone("LowerArmR");
        Transform handL = FindBone("HandL");
        Transform handR = FindBone("HandR");
        Transform head = FindBone("Head_");

        if (shoulderL == null || shoulderR == null || upperL == null || upperR == null || lowerL == null || lowerR == null || handL == null || handR == null)
        {
            Debug.LogError("MonkeAvatar could not find the arm bones in the model (expected names starting with ShoulderL, UpperArmL, LowerArmL, HandL and the R versions).", this);
            enabled = false;
            return;
        }

        modelRoot.localPosition = Vector3.zero;
        modelRoot.localRotation = Quaternion.identity;
        modelRoot.localScale = Vector3.one;

        Vector3 right = Vector3.ProjectOnPlane(shoulderR.position - shoulderL.position, Vector3.up);
        Vector3 modelForward = Vector3.Cross(right.normalized, Vector3.up);
        alignment = modelForward.sqrMagnitude > 0.0001f ? Quaternion.FromToRotation(modelForward.normalized, Vector3.forward) : Quaternion.identity;

        float measured = Vector3.Distance(upperR.position, lowerR.position) + Vector3.Distance(lowerR.position, handR.position);
        if (measured > 0.0001f)
        {
            modelRoot.localScale = Vector3.one * (armLengthMeters / measured);
        }

        leftArm = BuildArm(XRNode.LeftHand, -1f, shoulderL, upperL, lowerL, handL, leftHandTarget, leftTrackedAnchor, leftHandRollDegrees, flipLeftCurl);
        rightArm = BuildArm(XRNode.RightHand, 1f, shoulderR, upperR, lowerR, handR, rightHandTarget, rightTrackedAnchor, rightHandRollDegrees, flipRightCurl);

        Transform reference = head != null ? head : shoulderL;
        headOffsetInModel = reference.position - modelRoot.position;

        SkinnedMeshRenderer[] skins = modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skins.Length; i++)
        {
            skins[i].updateWhenOffscreen = true;
        }

        if (isLocalPlayer && hideBodyForLocalPlayer)
        {
            HideBodyExceptArms(skins, shoulderL, shoulderR, upperL, upperR);
        }

        leftArm.shoulderBase = leftArm.shoulder.localPosition;
        rightArm.shoulderBase = rightArm.shoulder.localPosition;

        Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            colorMaterials.AddRange(renderers[i].materials);
        }

        colorsReady = true;

        if (isLocalPlayer)
        {
            tint = MonkeProfile.CurrentColor;
            hasTint = true;
            MonkeProfile.Changed += OnProfileChanged;
        }

        HandCalibration.Changed += OnCalibrationChanged;

        if (hasTint)
        {
            ApplyTint();
        }

        Vector3 flatForward = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
        yawRotation = flatForward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flatForward.normalized, Vector3.up) : Quaternion.identity;
        ready = true;
    }

    private void HideBodyExceptArms(SkinnedMeshRenderer[] skins, Transform shoulderL, Transform shoulderR, Transform upperL, Transform upperR)
    {
        HashSet<Transform> armBones = new HashSet<Transform>();
        AddSubtree(armBones, shoulderL);
        AddSubtree(armBones, shoulderR);
        AddSubtree(armBones, upperL);
        AddSubtree(armBones, upperR);

        List<SkinnedMeshRenderer> unreadable = new List<SkinnedMeshRenderer>();
        for (int i = 0; i < skins.Length; i++)
        {
            SkinnedMeshRenderer skin = skins[i];
            Mesh source = skin.sharedMesh;
            if (source == null)
            {
                continue;
            }

            if (!source.isReadable)
            {
                unreadable.Add(skin);
                continue;
            }

            Mesh filtered = BuildArmOnlyMesh(skin, source, armBones, out int keptTriangles);
            if (filtered == null || keptTriangles == 0)
            {
                skin.enabled = false;
                if (filtered != null)
                {
                    Destroy(filtered);
                }

                continue;
            }

            createdMeshes.Add(filtered);
            skin.sharedMesh = filtered;
        }

        if (unreadable.Count > 0)
        {
            CollapseBodyBones(unreadable, shoulderL, shoulderR, upperL, upperR, armBones);
        }

        MeshRenderer[] rigid = modelRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < rigid.Length; i++)
        {
            if (!IsArmPart(rigid[i].transform, armBones))
            {
                rigid[i].enabled = false;
            }
        }
    }

    private void CollapseBodyBones(List<SkinnedMeshRenderer> skins, Transform shoulderL, Transform shoulderR, Transform upperL, Transform upperR, HashSet<Transform> armBones)
    {
        if (!upperL.IsChildOf(shoulderL) || !upperR.IsChildOf(shoulderR))
        {
            Debug.LogWarning("Cannot hide the body: the upper arm bones are not children of the shoulder bones. Turn on Read/Write for the player model.", this);
            return;
        }

        shoulderL.SetParent(modelRoot, true);
        shoulderR.SetParent(modelRoot, true);

        for (int i = 0; i < skins.Count; i++)
        {
            Transform[] bones = skins[i].bones;
            for (int j = 0; j < bones.Length; j++)
            {
                Transform bone = bones[j];
                if (bone != null && bone != modelRoot && !armBones.Contains(bone))
                {
                    bone.localScale = Vector3.one * 0.0001f;
                }
            }
        }
    }

    private static void AddSubtree(HashSet<Transform> set, Transform root)
    {
        Transform[] subtree = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < subtree.Length; i++)
        {
            set.Add(subtree[i]);
        }
    }

    private bool IsArmPart(Transform part, HashSet<Transform> armBones)
    {
        Transform current = part;
        while (current != null && current != modelRoot)
        {
            if (armBones.Contains(current))
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    private static Mesh BuildArmOnlyMesh(SkinnedMeshRenderer skin, Mesh source, HashSet<Transform> armBones, out int keptTriangles)
    {
        keptTriangles = 0;
        BoneWeight[] weights = source.boneWeights;
        Transform[] bones = skin.bones;
        if (weights.Length != source.vertexCount || bones.Length == 0)
        {
            return null;
        }

        bool[] keep = new bool[weights.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            BoneWeight w = weights[i];
            int dominant = w.boneIndex0;
            float best = w.weight0;
            if (w.weight1 > best)
            {
                best = w.weight1;
                dominant = w.boneIndex1;
            }

            if (w.weight2 > best)
            {
                best = w.weight2;
                dominant = w.boneIndex2;
            }

            if (w.weight3 > best)
            {
                dominant = w.boneIndex3;
            }

            keep[i] = dominant >= 0 && dominant < bones.Length && bones[dominant] != null && armBones.Contains(bones[dominant]);
        }

        Mesh result = Instantiate(source);
        result.name = source.name + "_ArmsOnly";
        result.subMeshCount = source.subMeshCount;

        for (int s = 0; s < source.subMeshCount; s++)
        {
            int[] triangles = source.GetTriangles(s);
            List<int> kept = new List<int>(triangles.Length);
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                if (keep[triangles[t]] && keep[triangles[t + 1]] && keep[triangles[t + 2]])
                {
                    kept.Add(triangles[t]);
                    kept.Add(triangles[t + 1]);
                    kept.Add(triangles[t + 2]);
                }
            }

            result.SetTriangles(kept, s);
            keptTriangles += kept.Count / 3;
        }

        return result;
    }

    private Arm BuildArm(XRNode node, float side, Transform shoulder, Transform upper, Transform lower, Transform hand, Transform target, Transform anchor, float rollDegrees, bool flipCurl)
    {
        Arm arm = new Arm
        {
            node = node,
            side = side,
            shoulder = shoulder,
            upper = upper,
            lower = lower,
            hand = hand,
            target = target,
            anchor = anchor,
            upperRest = upper.localRotation,
            lowerRest = lower.localRotation
        };

        Vector3 palmHint = restPalmDirection.sqrMagnitude > 0.0001f ? restPalmDirection.normalized : Vector3.down;
        FingerChain[] chains = BuildFingerChains(hand, side, palmHint, autoDetectPalm, flipCurl, curlRollDegrees, out Vector3 fingerDirection, out float meanBaseDistance, out Vector3 palm);
        arm.palmOffset = meanBaseDistance * 0.6f;

        Vector3 palmFlat = Vector3.ProjectOnPlane(palm, fingerDirection);
        if (palmFlat.sqrMagnitude < 0.0001f)
        {
            palmFlat = Vector3.down;
        }

        Quaternion restFrame = Quaternion.LookRotation(fingerDirection, -palmFlat.normalized);
        Quaternion boneToFrame = Quaternion.Inverse(hand.rotation) * restFrame;
        Quaternion controllerFrame = Quaternion.LookRotation(Vector3.forward, Vector3.right * side);
        arm.handCorrection = controllerFrame * Quaternion.AngleAxis(rollDegrees, Vector3.forward) * Quaternion.Inverse(boneToFrame);

        arm.handBaseScale = hand.localScale;
        Vector3 fingerLocal = Quaternion.Inverse(hand.rotation) * fingerDirection;
        arm.fingerWeights = new Vector3(fingerLocal.x * fingerLocal.x, fingerLocal.y * fingerLocal.y, fingerLocal.z * fingerLocal.z);

        if (chains.Length > 0)
        {
            HandFingerCurl curl = hand.gameObject.AddComponent<HandFingerCurl>();
            curl.Configure(node, hand, chains);
        }

        return arm;
    }

    private static FingerChain[] BuildFingerChains(Transform hand, float side, Vector3 palmHint, bool autoDetect, bool flip, float rollDegrees, out Vector3 averageDirection, out float meanBaseDistance, out Vector3 palm)
    {
        palm = palmHint;
        List<List<Transform>> chains = new List<List<Transform>>();

        for (int i = 0; i < hand.childCount; i++)
        {
            List<Transform> bones = new List<Transform>();
            Transform current = hand.GetChild(i);
            while (current != null && !current.name.Contains("_end"))
            {
                bones.Add(current);
                current = current.childCount > 0 ? current.GetChild(0) : null;
            }

            if (bones.Count > 0)
            {
                chains.Add(bones);
            }
        }

        averageDirection = hand.forward;
        meanBaseDistance = 0.1f;
        if (chains.Count == 0)
        {
            return new FingerChain[0];
        }

        Vector3[] directions = new Vector3[chains.Count];
        Vector3 sum = Vector3.zero;
        float baseDistance = 0f;
        for (int i = 0; i < chains.Count; i++)
        {
            Transform last = chains[i][chains[i].Count - 1];
            Transform tip = last.childCount > 0 ? last.GetChild(0) : last;
            Vector3 direction = tip.position - chains[i][0].position;
            directions[i] = direction.sqrMagnitude > 0.000001f ? direction.normalized : hand.forward;
            sum += directions[i];
            baseDistance += Vector3.Distance(hand.position, chains[i][0].position);
        }

        averageDirection = sum.sqrMagnitude > 0.0001f ? sum.normalized : hand.forward;
        meanBaseDistance = baseDistance / chains.Count;

        int thumb = -1;
        if (chains.Count >= 3)
        {
            float widest = 0f;
            for (int i = 0; i < chains.Count; i++)
            {
                float angle = Vector3.Angle(directions[i], averageDirection);
                if (angle > widest)
                {
                    widest = angle;
                    thumb = i;
                }
            }
        }

        List<int> order = new List<int>();
        for (int i = 0; i < chains.Count; i++)
        {
            if (i != thumb)
            {
                order.Add(i);
            }
        }

        if (thumb >= 0)
        {
            Vector3 thumbBase = chains[thumb][0].position;
            order.Sort((a, b) => Vector3.Distance(chains[a][0].position, thumbBase).CompareTo(Vector3.Distance(chains[b][0].position, thumbBase)));

            Vector3 fingerSum = Vector3.zero;
            Vector3 baseSum = Vector3.zero;
            for (int i = 0; i < order.Count; i++)
            {
                fingerSum += directions[order[i]];
                baseSum += chains[order[i]][0].position;
            }

            if (order.Count > 0 && fingerSum.sqrMagnitude > 0.0001f)
            {
                Vector3 fingerDirection = fingerSum.normalized;
                averageDirection = fingerDirection;
                if (autoDetect)
                {
                    Vector3 toThumb = Vector3.ProjectOnPlane(thumbBase - baseSum / order.Count, fingerDirection);
                    if (toThumb.sqrMagnitude > 0.000001f)
                    {
                        palm = side * Vector3.Cross(fingerDirection, toThumb.normalized);
                    }
                }
            }
        }

        palm = palm.sqrMagnitude > 0.0001f ? palm.normalized : Vector3.down;

        FingerChain[] result = new FingerChain[chains.Count];
        for (int i = 0; i < chains.Count; i++)
        {
            bool isThumb = i == thumb;
            int rank = order.IndexOf(i);

            Vector3 worldAxis = Vector3.Cross(directions[i], palm);
            if (flip)
            {
                worldAxis = -worldAxis;
            }

            if (Mathf.Abs(rollDegrees) > 0.01f && worldAxis.sqrMagnitude > 0.0001f)
            {
                worldAxis = Quaternion.AngleAxis(rollDegrees, directions[i]) * worldAxis;
            }

            Vector3 axisInWorld = worldAxis.sqrMagnitude > 0.0001f ? worldAxis.normalized : Vector3.right;

            Vector3[] jointAxes = new Vector3[chains[i].Count];
            for (int j = 0; j < jointAxes.Length; j++)
            {
                jointAxes[j] = Quaternion.Inverse(chains[i][j].rotation) * axisInWorld;
            }

            FingerChain chain = new FingerChain();
            chain.label = chains[i][0].name;
            chain.input = isThumb ? FingerInput.Thumb : (rank == 0 ? FingerInput.Trigger : FingerInput.Grip);
            chain.bones = chains[i].ToArray();
            chain.curlAxis = jointAxes[0];
            chain.jointAxes = jointAxes;
            chain.maxAngleDegrees = isThumb ? 55f : 85f;
            chain.jointFalloff = 1f;
            result[i] = chain;
        }

        return result;
    }

    private Transform FindBone(string namePrefix)
    {
        for (int i = 0; i < allBones.Count; i++)
        {
            if (allBones[i].name.StartsWith(namePrefix))
            {
                return allBones[i];
            }
        }

        return null;
    }

    private void LateUpdate()
    {
        if (!ready)
        {
            return;
        }

        UpdateBodyPose();
        ApplyShoulders();
        ApplyHandSize(leftArm);
        ApplyHandSize(rightArm);
        SolveArm(leftArm);
        SolveArm(rightArm);
    }

    private void ApplyShoulders()
    {
        leftArm.shoulder.localPosition = leftArm.shoulderBase;
        rightArm.shoulder.localPosition = rightArm.shoulderBase;

        float keep = Mathf.Clamp01(HandCalibration.ArmSpread);
        Vector3 left = leftArm.shoulder.position;
        Vector3 right = rightArm.shoulder.position;
        Vector3 center = (left + right) * 0.5f;
        leftArm.shoulder.position = center + (left - center) * keep;
        rightArm.shoulder.position = center + (right - center) * keep;
    }

    private static void ApplyHandSize(Arm arm)
    {
        float thickness = HandCalibration.HandSize;
        Vector3 weights = arm.fingerWeights;
        Vector3 scale = new Vector3(
            Mathf.Lerp(thickness, 1f, weights.x),
            Mathf.Lerp(thickness, 1f, weights.y),
            Mathf.Lerp(thickness, 1f, weights.z));
        arm.hand.localScale = Vector3.Scale(arm.handBaseScale, scale);
    }

    private void UpdateBodyPose()
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.04f)
        {
            flatForward = Vector3.ProjectOnPlane(headTarget.up, Vector3.up) * (headTarget.forward.y < 0f ? 1f : -1f);
        }

        if (flatForward.sqrMagnitude > 0.0001f)
        {
            Quaternion targetYaw = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
            float blend = 1f - Mathf.Exp(-yawFollowSpeed * Time.deltaTime);
            yawRotation = Quaternion.Slerp(yawRotation, targetYaw, blend);
        }

        Quaternion rotation = yawRotation * alignment;
        modelRoot.rotation = rotation;
        modelRoot.position = headTarget.position - rotation * headOffsetInModel - yawRotation * Vector3.forward * bodyBackOffset;
    }

    private static Vector3 ComputeElbow(Vector3 shoulderPosition, Vector3 direction, float along, float across, Vector3 hint, Vector3 outward)
    {
        Vector3 hintAcross = Vector3.ProjectOnPlane(hint, direction);
        if (hintAcross.sqrMagnitude < 0.0001f)
        {
            hintAcross = Vector3.ProjectOnPlane(outward, direction);
        }

        return shoulderPosition + direction * along + hintAcross.normalized * across;
    }

    private void SolveArm(Arm arm)
    {
        if (arm == null || arm.target == null || arm.anchor == null)
        {
            return;
        }

        Quaternion trackedRotation = arm.anchor.rotation;
        Quaternion handRotation = trackedRotation * HandCalibration.Offset(arm.side);
        Vector3 wristTarget = arm.target.position - handRotation * Vector3.forward * arm.palmOffset;

        arm.upper.localRotation = arm.upperRest;
        arm.lower.localRotation = arm.lowerRest;

        Vector3 shoulderPosition = arm.upper.position;
        Vector3 elbowPosition = arm.lower.position;
        Vector3 wristPosition = arm.hand.position;
        float upperLength = Vector3.Distance(shoulderPosition, elbowPosition);
        float lowerLength = Vector3.Distance(elbowPosition, wristPosition);

        Vector3 toTarget = wristTarget - shoulderPosition;
        float distance = toTarget.magnitude;
        if (distance < 0.0001f || upperLength < 0.0001f)
        {
            return;
        }

        float reach = Mathf.Clamp(distance, Mathf.Abs(upperLength - lowerLength) * 1.001f + 0.001f, (upperLength + lowerLength) * 0.999f);
        Vector3 direction = toTarget / distance;
        float cosShoulder = Mathf.Clamp((upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2f * upperLength * reach), -1f, 1f);
        float along = upperLength * cosShoulder;
        float across = upperLength * Mathf.Sqrt(1f - cosShoulder * cosShoulder);

        Vector3 bodyRight = yawRotation * Vector3.right;
        Vector3 bodyForward = yawRotation * Vector3.forward;
        Vector3 outward = bodyRight * arm.side;
        Vector3 bodyCenter = (leftArm.upper.position + rightArm.upper.position) * 0.5f;

        Vector3 desiredElbow = ComputeElbow(shoulderPosition, direction, along, across, Vector3.down + outward * 0.2f - bodyForward * 0.1f, outward);
        float minSide = minElbowSideDistance * Mathf.Clamp01(HandCalibration.ArmSpread);
        if (Vector3.Dot(desiredElbow - bodyCenter, outward) < minSide)
        {
            desiredElbow = ComputeElbow(shoulderPosition, direction, along, across, outward * 0.4f + Vector3.down, outward);
        }

        Vector3 desiredWrist = shoulderPosition + direction * reach;

        arm.upper.rotation = Quaternion.FromToRotation(elbowPosition - shoulderPosition, desiredElbow - shoulderPosition) * arm.upper.rotation;
        arm.lower.rotation = Quaternion.FromToRotation(arm.hand.position - arm.lower.position, desiredWrist - arm.lower.position) * arm.lower.rotation;
        arm.hand.rotation = handRotation * arm.handCorrection;
    }
}
