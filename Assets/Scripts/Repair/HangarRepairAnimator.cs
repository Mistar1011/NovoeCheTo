using System.Collections;
using System.Collections.Generic;
using HangarGame.Core;
using HangarGame.Mechs;
using UnityEngine;

namespace HangarGame.Repair
{
    public class HangarRepairAnimator : MonoBehaviour
    {
        public HangarMechManager hangar;
        public Animator hookAnimator;

        [Header("Тайминги")]
        [Min(0.2f)] public float detachDuration = 2.8f;
        [Min(0.2f)] public float attachDuration = 2.5f;
        [Min(0f)] public float detachCameraDelay = 2.75f;
        [Min(0f)] public float attachCameraLeadDelay = 0.25f;

        private struct PartEntry
        {
            public Animator anim;
            public Vector3 restLocalPos;
            public Quaternion restLocalRot;
            public Vector3 restLocalScale;
        }

        private struct BayMechAnimSet
        {
            public PartEntry head;
            public PartEntry leftArm;
            public PartEntry rightArm;
        }

        private readonly Dictionary<int, BayMechAnimSet> bayAnimators = new Dictionary<int, BayMechAnimSet>();
        private Transform hookTransform;
        private Transform hookTipTransform;
        private Vector3 hookRestLocalPos;
        private bool hasHookRestPos;
        private Coroutine animTrackRoutine;

        private RuntimeAnimatorController hookCtrl;
        private RuntimeAnimatorController headCtrl;
        private RuntimeAnimatorController leftArmCtrl;
        private RuntimeAnimatorController rightArmCtrl;

        private void Awake()
        {
            hangar ??= GameManager.Instance?.hangar ?? FindAnyObjectByType<HangarMechManager>();
            LoadControllers();
            ResolveSceneAnimators();
        }

        private void Start()
        {
            ResolveSceneAnimators();
            ResetAllToAttachedPose();
        }

        private void LoadControllers()
        {
            hookCtrl ??= Resources.Load<RuntimeAnimatorController>("Animations/HookController");
            headCtrl ??= Resources.Load<RuntimeAnimatorController>("Animations/MechHeadController");
            leftArmCtrl ??= Resources.Load<RuntimeAnimatorController>("Animations/MechLeftArmController");
            rightArmCtrl ??= Resources.Load<RuntimeAnimatorController>("Animations/MechRightArmController");
        }

        public void ResolveSceneAnimators()
        {
            LoadControllers();

            GameObject hangarObj = GameObject.Find("Hangar");
            if (hangarObj != null)
            {
                var rootAnim = hangarObj.GetComponent<Animator>();
                if (rootAnim != null) rootAnim.enabled = false;

                Transform realHook = FindRealHook(hangarObj.transform);
                if (realHook != null)
                {
                    hookTransform = realHook;
                    if (!hasHookRestPos)
                    {
                        hookRestLocalPos = realHook.localPosition;
                        hasHookRestPos = true;
                    }
                    hookAnimator = EnsureAnimator(realHook.gameObject, hookCtrl);
                    var smr = realHook.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    hookTipTransform = smr != null && smr.bones != null && smr.bones.Length > 0
                        ? smr.bones[smr.bones.Length - 1]
                        : realHook;
                }
            }

            if (bayAnimators.Count == 0 && hangar != null)
            {
                for (int i = 0; i < hangar.bayMechs.Count; i++)
                {
                    Transform bayRoot = hangar.bayMechs[i];
                    if (bayRoot == null) continue;

                    bayAnimators[i] = new BayMechAnimSet
                    {
                        head = CreatePartEntry(bayRoot, "HeadLow02", headCtrl),
                        leftArm = CreatePartEntry(bayRoot, "LeftArmLow02", leftArmCtrl),
                        rightArm = CreatePartEntry(bayRoot, "RightArmLow02", rightArmCtrl)
                    };
                }
            }
        }

        private static Transform FindRealHook(Transform hangarRoot)
        {
            Transform hook1 = hangarRoot.Find("Hook 1");
            if (hook1 != null && hook1.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                return hook1;

            for (int i = 0; i < hangarRoot.childCount; i++)
            {
                Transform ch = hangarRoot.GetChild(i);
                if (ch.name == "Hook" && ch.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                    return ch;
            }
            return hangarRoot.Find("Hook");
        }

        private static PartEntry CreatePartEntry(Transform root, string childName, RuntimeAnimatorController ctrl)
        {
            Transform child = root.Find(childName);
            if (child == null) return default;
            return new PartEntry
            {
                anim = EnsureAnimator(child.gameObject, ctrl),
                restLocalPos = child.localPosition,
                restLocalRot = child.localRotation,
                restLocalScale = child.localScale
            };
        }

        private static Animator EnsureAnimator(GameObject go, RuntimeAnimatorController ctrl)
        {
            var anim = ModelUtils.GetOrAdd<Animator>(go);
            if (ctrl != null && anim.runtimeAnimatorController != ctrl)
                anim.runtimeAnimatorController = ctrl;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return anim;
        }

        public float PlayDetach(int mechIndex, PartSlot slot)
        {
            if (!IsSupportedSlot(slot)) return 0f;
            ResolveSceneAnimators();
            ResetAllToAttachedPose();

            PartEntry part = GetPartEntry(mechIndex, slot);
            Vector3 mechOffset = GetMechDeltaOffset(mechIndex, slot);

            if (gameObject.activeInHierarchy)
            {
                animTrackRoutine = StartCoroutine(PlayRoutine(slot, part, mechOffset, isDetach: true));
            }

            return detachCameraDelay;
        }

        public void PlayAttach(int mechIndex, PartSlot slot)
        {
            if (!IsSupportedSlot(slot)) return;
            ResolveSceneAnimators();
            ResetAllToAttachedPose();

            if (!gameObject.activeInHierarchy)
                return;

            PartEntry part = GetPartEntry(mechIndex, slot);
            Vector3 mechOffset = GetMechDeltaOffset(mechIndex, slot);
            animTrackRoutine = StartCoroutine(PlayRoutine(slot, part, mechOffset, isDetach: false));
        }

        private IEnumerator PlayRoutine(PartSlot slot, PartEntry part, Vector3 mechOffset, bool isDetach)
        {
            if (!isDetach && attachCameraLeadDelay > 0f)
                yield return new WaitForSeconds(attachCameraLeadDelay);

            if (slot == PartSlot.LeftArm)
            {
                yield return PlayLeftArmRoutine(part, mechOffset, isDetach);
            }
            else
            {
                GetDirectClipParams(slot, isDetach, out string hookState, out float hFrom, out float hTo, out string partState, out float pFrom, out float pTo, out float peakWeightT);
                yield return PlayDirectRoutine(hookState, hFrom, hTo, part, partState, pFrom, pTo, mechOffset, peakWeightT, isDetach);
            }

            if (!isDetach)
                ResetAllToAttachedPose();

            animTrackRoutine = null;
        }

        private IEnumerator PlayDirectRoutine(
            string hookState, float hFrom, float hTo,
            PartEntry part, string partState, float pFrom, float pTo,
            Vector3 mechOffset, float peakOffsetT, bool isDetach)
        {
            float dur = Mathf.Max(0.2f, isDetach ? detachDuration : attachDuration);
            float elapsed = 0f;

            while (elapsed < dur && hookAnimator != null && hookAnimator.gameObject.activeInHierarchy)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
                float offWeight = EvalBellWeight(k, peakOffsetT);
                ApplyHookOffset(mechOffset * offWeight);
                SampleState(hookAnimator, hookState, Mathf.Lerp(hFrom, hTo, k));
                SampleState(part.anim, partState, Mathf.Lerp(pFrom, pTo, k));
                elapsed += Time.deltaTime;
                yield return null;
            }

            ApplyHookOffset(mechOffset * EvalBellWeight(1f, peakOffsetT));
            SampleState(hookAnimator, hookState, hTo);
            SampleState(part.anim, partState, pTo);
        }

        // LeftArmLow02.fbx exports carry along -Z, while Hook 1 carries forward along +Z to the turntable.
        // We decouple at shoulder using ArmConnecting (0..0.21) and then carry LeftArm with the hook tip along Hook 1's path.
        private IEnumerator PlayLeftArmRoutine(PartEntry part, Vector3 mechOffset, bool isDetach)
        {
            const float detachSlideFrac = 0.36f;
            const float attachSlideStart = 0.64f;
            const float armSlideEndT = 0.21f;
            const float detachClipEnd = 0.42f;
            const float attachClipStart = 0.58f;

            string hookState = isDetach ? "Disconnect_LeftArm" : "Connect_LeftArm";
            float grabHookT = isDetach ? detachSlideFrac : attachSlideStart;

            ApplyHookOffset(mechOffset);
            SampleState(hookAnimator, hookState, grabHookT);
            Vector3 grabTipWorld = hookTipTransform != null ? hookTipTransform.position : Vector3.zero;

            float dur = Mathf.Max(0.2f, isDetach ? detachDuration : attachDuration);
            float elapsed = 0f;

            while (elapsed < dur && hookAnimator != null && hookAnimator.gameObject.activeInHierarchy)
            {
                float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
                float clipT = isDetach ? Mathf.Lerp(0f, detachClipEnd, progress) : Mathf.Lerp(attachClipStart, 1f, progress);
                float offWeight = EvalBellWeight(progress, isDetach ? (detachSlideFrac / detachClipEnd) : ((attachSlideStart - attachClipStart) / (1f - attachClipStart)));
                SampleLeftArmFrame(part, hookState, clipT, offWeight, isDetach, detachSlideFrac, attachSlideStart, armSlideEndT, mechOffset, grabTipWorld);
                elapsed += Time.deltaTime;
                yield return null;
            }

            float endClipT = isDetach ? detachClipEnd : 1f;
            float endWeight = EvalBellWeight(1f, isDetach ? (detachSlideFrac / detachClipEnd) : ((attachSlideStart - attachClipStart) / (1f - attachClipStart)));
            SampleLeftArmFrame(part, hookState, endClipT, endWeight, isDetach, detachSlideFrac, attachSlideStart, armSlideEndT, mechOffset, grabTipWorld);
        }

        private void SampleLeftArmFrame(
            PartEntry part, string hookState, float k, float offWeight, bool isDetach,
            float detachSlideFrac, float attachSlideStart, float armSlideEndT,
            Vector3 mechOffset, Vector3 grabTipWorld)
        {
            ApplyHookOffset(mechOffset * offWeight);
            SampleState(hookAnimator, hookState, k);

            if (part.anim == null) return;

            if (isDetach)
            {
                if (k <= detachSlideFrac)
                {
                    float s = Mathf.Clamp01(k / detachSlideFrac);
                    part.anim.transform.localPosition = part.restLocalPos;
                    SampleState(part.anim, "Connect", s * armSlideEndT);
                }
                else
                {
                    SampleState(part.anim, "Connect", armSlideEndT);
                    part.anim.transform.localPosition = part.restLocalPos;
                    if (hookTipTransform != null)
                        part.anim.transform.position += (hookTipTransform.position - grabTipWorld);
                }
            }
            else
            {
                if (k <= attachSlideStart)
                {
                    SampleState(part.anim, "Connect", armSlideEndT);
                    part.anim.transform.localPosition = part.restLocalPos;
                    if (hookTipTransform != null)
                        part.anim.transform.position += (hookTipTransform.position - grabTipWorld);
                }
                else
                {
                    float s = Mathf.Clamp01((k - attachSlideStart) / (1f - attachSlideStart));
                    part.anim.transform.localPosition = part.restLocalPos;
                    SampleState(part.anim, "Connect", Mathf.Lerp(armSlideEndT, 0f, s));
                }
            }
        }

        public void ResetAllToAttachedPose()
        {
            if (animTrackRoutine != null)
            {
                StopCoroutine(animTrackRoutine);
                animTrackRoutine = null;
            }

            ApplyHookOffset(Vector3.zero);
            if (hookAnimator != null && hookAnimator.gameObject.activeInHierarchy)
            {
                hookAnimator.Rebind();
                SampleState(hookAnimator, "Disconnect_RightArm", 0f);
            }

            foreach (var set in bayAnimators.Values)
            {
                ResetPart(set.head);
                ResetPart(set.leftArm);
                ResetPart(set.rightArm);
            }
        }

        private static void ResetPart(PartEntry entry)
        {
            if (entry.anim == null) return;
            Transform t = entry.anim.transform;
            t.localPosition = entry.restLocalPos;
            if (entry.restLocalScale != Vector3.zero)
            {
                t.localRotation = entry.restLocalRot;
                t.localScale = entry.restLocalScale;
            }
            if (entry.anim.gameObject.activeInHierarchy)
            {
                entry.anim.Rebind();
                SetIdle(entry.anim);
            }
        }

        private PartEntry GetPartEntry(int mechIndex, PartSlot slot)
        {
            if (!bayAnimators.TryGetValue(mechIndex, out var set)) return default;
            return slot switch
            {
                PartSlot.Head => set.head,
                PartSlot.LeftArm => set.leftArm,
                PartSlot.RightArm => set.rightArm,
                _ => default
            };
        }

        private static void SampleState(Animator anim, string stateName, float normalizedTime)
        {
            if (anim == null || anim.runtimeAnimatorController == null || string.IsNullOrEmpty(stateName)) return;
            if (!anim.gameObject.activeInHierarchy) return;
            anim.speed = 0f;
            anim.Play(stateName, 0, normalizedTime);
            anim.Update(0f);
        }

        private static void SetIdle(Animator anim)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return;
            if (!anim.gameObject.activeInHierarchy) return;
            anim.speed = 1f;
            anim.Play("Idle", 0, 0f);
            anim.Update(0f);
        }

        private void ApplyHookOffset(Vector3 worldOffset)
        {
            if (hookTransform == null || !hasHookRestPos) return;
            hookTransform.localPosition = hookRestLocalPos;
            if (worldOffset != Vector3.zero)
                hookTransform.position += worldOffset;
        }

        private static float EvalBellWeight(float k, float peakT)
        {
            if (k <= peakT)
                return peakT > 0.001f ? Mathf.Clamp01(k / peakT) : 1f;
            return 1f - Mathf.Clamp01((k - peakT) / Mathf.Max(0.001f, 1f - peakT));
        }

        private static Vector3 GetMechDeltaOffset(int mechIndex, PartSlot slot)
        {
            if (mechIndex == 1)
                return new Vector3(slot == PartSlot.LeftArm ? -0.10f : (slot == PartSlot.RightArm ? 0.06f : 0f), 0.22f, 0f);
            if (mechIndex == 2)
                return new Vector3(slot == PartSlot.LeftArm ? -0.22f : (slot == PartSlot.RightArm ? 0.14f : 0f), 0.50f, 0f);
            return Vector3.zero;
        }

        private static void GetDirectClipParams(
            PartSlot slot, bool isDetach,
            out string hookState, out float hFrom, out float hTo,
            out string partState, out float pFrom, out float pTo,
            out float peakOffsetT)
        {
            if (slot == PartSlot.Head)
            {
                // Trim to ~3s contact & lift window around head position (t=1.0 <-> 0.50).
                hookState = isDetach ? "Disconnect_Head" : "Connect_Head";
                hFrom = isDetach ? 1f : 0.50f;
                hTo = isDetach ? 0.50f : 1f;
                partState = isDetach ? "Disconnect" : "Connect";
                pFrom = isDetach ? 0f : 0.50f;
                pTo = isDetach ? 0.50f : 1f;
                peakOffsetT = isDetach ? 0.60f : 0.40f;
            }
            else
            {
                // Trim ~14s RightArm clips to ~3-4s detach/attach at shoulder.
                hookState = isDetach ? "Disconnect_RightArm" : "Connect_RightArm";
                hFrom = isDetach ? 0f : 0.64f;
                hTo = isDetach ? 0.38f : 1f;
                partState = isDetach ? "Disconnect" : "Connect";
                pFrom = isDetach ? 0f : 0.64f;
                pTo = isDetach ? 0.38f : 1f;
                peakOffsetT = isDetach ? 0.62f : 0.36f;
            }
        }

        private static bool IsSupportedSlot(PartSlot slot) =>
            slot == PartSlot.Head || slot == PartSlot.LeftArm || slot == PartSlot.RightArm;
    }
}
