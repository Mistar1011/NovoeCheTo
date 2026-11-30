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

        [Header("Тайминги и выравнивание")]
        [Min(0.2f)] public float detachDuration = 1.6f;
        [Min(0.2f)] public float attachDuration = 1.5f;
        [Min(0f)] public float detachCameraDelay = 1.8f;
        [Min(0f)] public float attachCameraLeadDelay = 0.45f;
        [Range(0.2f, 0.8f)] public float armDetachFraction = 0.42f;
        [Range(0.2f, 0.8f)] public float headDetachFraction = 0.45f;

        // Compensates the X offset baked into the Hangar.fbx clips so t=0 (t=1 for Head) matches the Hook's rest pose in the scene.
        public Vector3 rightArmAndHeadOffset = new Vector3(-5.19f, 0f, 0f);
        public Vector3 leftArmOffset = new Vector3(-4.54f, 0f, 0f);
        public Vector3 leftArmDetachedOffset = new Vector3(-5.78f, -0.22f, 0f);

        private struct BayMechAnimSet
        {
            public Animator head;
            public Animator leftArm;
            public Animator rightArm;
        }

        private readonly Dictionary<int, BayMechAnimSet> bayAnimators = new Dictionary<int, BayMechAnimSet>();
        private Transform hookTransform;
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
                }
            }

            bayAnimators.Clear();
            if (hangar == null) return;

            for (int i = 0; i < hangar.bayMechs.Count; i++)
            {
                Transform bayRoot = hangar.bayMechs[i];
                if (bayRoot == null) continue;

                bayAnimators[i] = new BayMechAnimSet
                {
                    head = EnsureChildAnimator(bayRoot, "HeadLow02", headCtrl),
                    leftArm = EnsureChildAnimator(bayRoot, "LeftArmLow02", leftArmCtrl),
                    rightArm = EnsureChildAnimator(bayRoot, "RightArmLow02", rightArmCtrl)
                };
            }
        }

        private static Transform FindRealHook(Transform hangarRoot)
        {
            for (int i = 0; i < hangarRoot.childCount; i++)
            {
                Transform ch = hangarRoot.GetChild(i);
                if (ch.name == "Hook" && ch.GetComponentInChildren<SkinnedMeshRenderer>(true) != null)
                    return ch;
            }
            return hangarRoot.Find("Hook");
        }

        private static Animator EnsureChildAnimator(Transform root, string childName, RuntimeAnimatorController ctrl)
        {
            Transform child = root.Find(childName);
            return child != null ? EnsureAnimator(child.gameObject, ctrl) : null;
        }

        private static Animator EnsureAnimator(GameObject go, RuntimeAnimatorController ctrl)
        {
            var anim = ModelUtils.GetOrAdd<Animator>(go);
            if (anim.runtimeAnimatorController == null && ctrl != null)
                anim.runtimeAnimatorController = ctrl;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return anim;
        }

        public float PlayDetach(int mechIndex, PartSlot slot)
        {
            if (!IsSupportedSlot(slot)) return 0f;
            ResolveSceneAnimators();

            if (animTrackRoutine != null) StopCoroutine(animTrackRoutine);

            Vector3 baseOff = slot == PartSlot.LeftArm ? leftArmOffset : rightArmAndHeadOffset;
            Vector3 targetOff = (slot == PartSlot.LeftArm ? leftArmDetachedOffset : rightArmAndHeadOffset) + GetMechDeltaOffset(mechIndex, slot);
            ApplyHookOffset(baseOff);

            GetClipRanges(slot, out string hookState, out string partState, out float hRestT, out float hDetachedT, out float pRestT, out float pDetachedT);
            Animator partAnim = GetPartAnimator(mechIndex, slot);

            SampleState(hookAnimator, hookState, hRestT);
            SampleState(partAnim, partState, pRestT);

            if (gameObject.activeInHierarchy)
            {
                animTrackRoutine = StartCoroutine(PlayRangeRoutine(
                    hookState, hRestT, hDetachedT,
                    partAnim, partState, pRestT, pDetachedT,
                    baseOff, targetOff, detachDuration, 0f, false));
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

            Vector3 baseOff = slot == PartSlot.LeftArm ? leftArmOffset : rightArmAndHeadOffset;
            Vector3 targetOff = (slot == PartSlot.LeftArm ? leftArmDetachedOffset : rightArmAndHeadOffset) + GetMechDeltaOffset(mechIndex, slot);
            ApplyHookOffset(targetOff);

            GetClipRanges(slot, out string hookState, out string partState, out float hRestT, out float hDetachedT, out float pRestT, out float pDetachedT);
            Animator partAnim = GetPartAnimator(mechIndex, slot);

            SampleState(hookAnimator, hookState, hDetachedT);
            SampleState(partAnim, partState, pDetachedT);

            animTrackRoutine = StartCoroutine(PlayRangeRoutine(
                hookState, hDetachedT, hRestT,
                partAnim, partState, pDetachedT, pRestT,
                targetOff, baseOff, attachDuration, attachCameraLeadDelay, true));
        }

        private IEnumerator PlayRangeRoutine(
            string hookState, float hFrom, float hTo,
            Animator partAnim, string partState, float pFrom, float pTo,
            Vector3 fromOff, Vector3 toOff,
            float duration, float leadDelay, bool resetAtEnd)
        {
            if (leadDelay > 0f)
                yield return new WaitForSeconds(leadDelay);

            float elapsed = 0f;
            float dur = Mathf.Max(0.05f, duration);
            while (elapsed < dur && hookAnimator != null && hookAnimator.gameObject.activeInHierarchy)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / dur));
                ApplyHookOffset(Vector3.Lerp(fromOff, toOff, k));
                SampleState(hookAnimator, hookState, Mathf.Lerp(hFrom, hTo, k));
                SampleState(partAnim, partState, Mathf.Lerp(pFrom, pTo, k));
                yield return null;
            }

            if (resetAtEnd)
                ResetAllToAttachedPose();

            animTrackRoutine = null;
        }

        public void ResetAllToAttachedPose()
        {
            if (animTrackRoutine != null)
            {
                StopCoroutine(animTrackRoutine);
                animTrackRoutine = null;
            }

            ApplyHookOffset(rightArmAndHeadOffset);
            SampleState(hookAnimator, "Disconnect_RightArm", 0f);

            foreach (var set in bayAnimators.Values)
            {
                SetIdle(set.head);
                SetIdle(set.leftArm);
                SetIdle(set.rightArm);
            }
        }

        private Animator GetPartAnimator(int mechIndex, PartSlot slot)
        {
            if (!bayAnimators.TryGetValue(mechIndex, out var set)) return null;
            return slot switch
            {
                PartSlot.Head => set.head,
                PartSlot.LeftArm => set.leftArm,
                PartSlot.RightArm => set.rightArm,
                _ => null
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

        private void ApplyHookOffset(Vector3? worldOffset)
        {
            if (hookTransform == null || !hasHookRestPos) return;
            hookTransform.localPosition = hookRestLocalPos;
            if (worldOffset.HasValue)
                hookTransform.position += worldOffset.Value;
        }

        private static Vector3 GetMechDeltaOffset(int mechIndex, PartSlot slot)
        {
            if (mechIndex == 1)
                return new Vector3(slot == PartSlot.LeftArm ? -0.10f : (slot == PartSlot.RightArm ? 0.06f : 0f), 0.22f, 0f);
            if (mechIndex == 2)
                return new Vector3(slot == PartSlot.LeftArm ? -0.22f : (slot == PartSlot.RightArm ? 0.14f : 0f), 0.50f, 0f);
            return Vector3.zero;
        }

        private void GetClipRanges(PartSlot slot, out string hookState, out string partState, out float hRestT, out float hDetachedT, out float pRestT, out float pDetachedT)
        {
            switch (slot)
            {
                case PartSlot.Head:
                    hookState = "Connect_Head";
                    partState = "Disconnect";
                    hRestT = 1f;
                    hDetachedT = 1f - headDetachFraction;
                    pRestT = 0f;
                    pDetachedT = headDetachFraction;
                    break;
                case PartSlot.LeftArm:
                    hookState = "Disconnect_LeftArm";
                    partState = "Connect";
                    hRestT = 0f;
                    hDetachedT = armDetachFraction;
                    pRestT = 0f;
                    pDetachedT = 0.27f;
                    break;
                default:
                    hookState = "Disconnect_RightArm";
                    partState = "Disconnect";
                    hRestT = 0f;
                    hDetachedT = armDetachFraction;
                    pRestT = 0f;
                    pDetachedT = armDetachFraction;
                    break;
            }
        }

        private static bool IsSupportedSlot(PartSlot slot) =>
            slot == PartSlot.Head || slot == PartSlot.LeftArm || slot == PartSlot.RightArm;
    }
}
