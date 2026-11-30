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
        [Min(0.2f)] public float detachDuration = 3.2f;
        [Min(0.2f)] public float attachDuration = 3.0f;
        [Min(0f)] public float detachCameraDelay = 3.2f;
        [Min(0f)] public float attachCameraLeadDelay = 0.4f;

        private struct PartEntry
        {
            public Animator anim;
            public Vector3 restLocalPos;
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
                restLocalPos = child.localPosition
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

            if (animTrackRoutine != null) StopCoroutine(animTrackRoutine);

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

            if (animTrackRoutine != null) StopCoroutine(animTrackRoutine);

            if (!gameObject.activeInHierarchy)
            {
                ResetAllToAttachedPose();
                return;
            }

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

            string hookState = isDetach ? "Disconnect_LeftArm" : "Connect_LeftArm";
            float grabHookT = isDetach ? detachSlideFrac : attachSlideStart;

            ApplyHookOffset(mechOffset);
            SampleState(hookAnimator, hookState, grabHookT);
            Vector3 grabTipWorld = hookTipTransform != null ? hookTipTransform.position : Vector3.zero;

            float dur = Mathf.Max(0.2f, isDetach ? detachDuration : attachDuration);
            float elapsed = 0f;

            while (elapsed < dur && hookAnimator != null && hookAnimator.gameObject.activeInHierarchy)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
                SampleLeftArmFrame(part, hookState, k, isDetach, detachSlideFrac, attachSlideStart, armSlideEndT, mechOffset, grabTipWorld);
                elapsed += Time.deltaTime;
                yield return null;
            }

            SampleLeftArmFrame(part, hookState, 1f, isDetach, detachSlideFrac, attachSlideStart, armSlideEndT, mechOffset, grabTipWorld);
        }

        private void SampleLeftArmFrame(
            PartEntry part, string hookState, float k, bool isDetach,
            float detachSlideFrac, float attachSlideStart, float armSlideEndT,
            Vector3 mechOffset, Vector3 grabTipWorld)
        {
            float offWeight = EvalBellWeight(k, isDetach ? detachSlideFrac : attachSlideStart);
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
            SampleState(hookAnimator, "Disconnect_RightArm", 0f);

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
            entry.anim.transform.localPosition = entry.restLocalPos;
            SetIdle(entry.anim);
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
                // In Hook 1.fbx both Head clips run from turntable (t=0) -> head (t=0.7) -> truss (t=1).
                hookState = isDetach ? "Disconnect_Head" : "Connect_Head";
                hFrom = isDetach ? 1f : 0f;
                hTo = isDetach ? 0f : 1f;
                partState = isDetach ? "Disconnect" : "Connect";
                pFrom = 0f;
                pTo = 1f;
                peakOffsetT = isDetach ? 0.30f : 0.70f;
            }
            else
            {
                hookState = isDetach ? "Disconnect_RightArm" : "Connect_RightArm";
                hFrom = 0f;
                hTo = 1f;
                partState = isDetach ? "Disconnect" : "Connect";
                pFrom = 0f;
                pTo = 1f;
                peakOffsetT = isDetach ? 0.40f : 0.65f;
            }
        }

        private static bool IsSupportedSlot(PartSlot slot) =>
            slot == PartSlot.Head || slot == PartSlot.LeftArm || slot == PartSlot.RightArm;
    }
}
