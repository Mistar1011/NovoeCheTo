#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using HangarGame.Core;
using HangarGame.Mechs;
using HangarGame.Repair;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace HangarGame.EditorTools
{
    [InitializeOnLoad]
    public static class HangarAnimationSetup
    {
        private const string OutputFolder = "Assets/Resources/Animations";

        private const string HangarFbx = "Assets/Prefabs/Hangar/Hangar.fbx";
        private const string Hook1Fbx = "Assets/Prefabs/Hangar/Hook 1.fbx";
        private const string WrenchLeftFbx = "Assets/Prefabs/Hangar/WrenchLeft.fbx";
        private const string WrenchRightFbx = "Assets/Prefabs/Hangar/WrenchRight.fbx";
        private const string HeadFbx = "Assets/Prefabs/Mech01/HeadLow02.fbx";
        private const string LeftArmFbx = "Assets/Prefabs/Mech01/LeftArmLow02.fbx";
        private const string RightArmFbx = "Assets/Prefabs/Mech01/RightArmLow02.fbx";

        static HangarAnimationSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/HookController.controller") == null)
                    EnsureControllersExist(false);
            };
        }

        [MenuItem("Tools/Setup Hangar Animations", false, 3)]
        public static void SetupMenu()
        {
            EnsureControllersExist(true);
            SetupSceneAnimators();
            Debug.Log("[Hangar] Контроллеры и аниматоры ангара настроены.");
        }

        public static void EnsureControllersExist(bool forceRebuild)
        {
            EnsureFolder(OutputFolder);

            BuildController($"{OutputFolder}/HookController.controller", forceRebuild, new[]
            {
                ("Connect_Head", FindClip(Hook1Fbx, "HookConnectingHead"), 1f),
                ("Disconnect_Head", FindClip(Hook1Fbx, "HookDisconnectingHead"), 1f),
                ("Connect_LeftArm", FindClip(Hook1Fbx, "HookConnectingLeftArm"), 1f),
                ("Disconnect_LeftArm", FindClip(Hook1Fbx, "HookDisconnectingLeftArm"), 1f),
                ("Connect_RightArm", FindClip(Hook1Fbx, "HookConnectingRightArm"), 1f),
                ("Disconnect_RightArm", FindClip(Hook1Fbx, "HookDisconectingRightArm"), 1f)
            });

            BuildController($"{OutputFolder}/WrenchLeftController.controller", forceRebuild, new[]
            {
                ("Work", FindClip(WrenchLeftFbx, "WrenchScrewLeft"), 1f)
            });

            BuildController($"{OutputFolder}/WrenchRightController.controller", forceRebuild, new[]
            {
                ("Work", FindClip(WrenchRightFbx, "WrenchScrew"), 1f)
            });

            BuildController($"{OutputFolder}/MechHeadController.controller", forceRebuild, new[]
            {
                ("Disconnect", FindClip(HeadFbx, "HeadDissconecting"), 1f),
                ("Connect", FindClip(HeadFbx, "HeadConnecting"), 1f)
            });

            BuildController($"{OutputFolder}/MechLeftArmController.controller", forceRebuild, new[]
            {
                ("Disconnect", FindClip(LeftArmFbx, "ArmDisconnecting.001"), 1f),
                ("Connect", FindClip(LeftArmFbx, "ArmConnecting"), 1f)
            });

            BuildController($"{OutputFolder}/MechRightArmController.controller", forceRebuild, new[]
            {
                ("Disconnect", FindClip(RightArmFbx, "ArmDisconnecting"), 1f),
                ("Connect", FindClip(RightArmFbx, "ArmConnecting.001"), 1f)
            });

            AssetDatabase.SaveAssets();
        }

        public static void SetupSceneAnimators()
        {
            EnsureControllersExist(false);

            var hookCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/HookController.controller");
            var wlCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/WrenchLeftController.controller");
            var wrCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/WrenchRightController.controller");
            var headCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/MechHeadController.controller");
            var leftCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/MechLeftArmController.controller");
            var rightCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{OutputFolder}/MechRightArmController.controller");

            Animator hookAnim = null;
            Animator wlAnim = null;
            Animator wrAnim = null;

            GameObject hangarObj = GameObject.Find("Hangar");
            if (hangarObj != null)
            {
                var oldHangarAnim = hangarObj.GetComponent<Animator>();
                if (oldHangarAnim != null)
                    ModelUtils.DestroySafe(oldHangarAnim);

                Transform realHook = FindRealHook(hangarObj.transform);
                if (realHook != null)
                    hookAnim = AssignAnimator(realHook.gameObject, hookCtrl);

                Transform wl = hangarObj.transform.Find("WrenchLeft");
                if (wl != null) wlAnim = AssignAnimator(wl.gameObject, wlCtrl);
                Transform wr = hangarObj.transform.Find("WrenchRight");
                if (wr != null) wrAnim = AssignAnimator(wr.gameObject, wrCtrl);
            }

            var mechMgr = UnityEngine.Object.FindAnyObjectByType<HangarMechManager>();
            if (mechMgr != null)
            {
                foreach (var bay in mechMgr.bayMechs)
                {
                    if (bay == null) continue;
                    AssignChildAnimator(bay, "HeadLow02", headCtrl);
                    AssignChildAnimator(bay, "LeftArmLow02", leftCtrl);
                    AssignChildAnimator(bay, "RightArmLow02", rightCtrl);
                }
            }

            var wb = UnityEngine.Object.FindAnyObjectByType<RepairWorkbench>();
            if (wb != null)
            {
                var repAnim = ModelUtils.GetOrAdd<HangarRepairAnimator>(wb.gameObject);
                repAnim.hangar = mechMgr;
                repAnim.hookAnimator = hookAnim;
                wb.repairAnimator = repAnim;
                EditorUtility.SetDirty(repAnim);
                EditorUtility.SetDirty(wb);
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

        private static void AssignChildAnimator(Transform root, string childName, RuntimeAnimatorController ctrl)
        {
            Transform ch = root.Find(childName);
            if (ch != null) AssignAnimator(ch.gameObject, ctrl);
        }

        private static Animator AssignAnimator(GameObject go, RuntimeAnimatorController ctrl)
        {
            var anim = ModelUtils.GetOrAdd<Animator>(go);
            anim.runtimeAnimatorController = ctrl;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            EditorUtility.SetDirty(anim);
            return anim;
        }

        private static void BuildController(string path, bool forceRebuild, IEnumerable<(string stateName, AnimationClip clip, float speed)> states)
        {
            if (!forceRebuild && AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null)
                return;

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null)
                AssetDatabase.DeleteAsset(path);

            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            AnimatorState idle = sm.AddState("Idle");
            idle.motion = null;
            sm.defaultState = idle;

            foreach (var (stateName, clip, speed) in states)
            {
                if (clip == null)
                {
                    Debug.LogWarning($"[HangarAnimationSetup] Клип для состояния {stateName} не найден ({path}).");
                    continue;
                }
                AnimatorState st = sm.AddState(stateName);
                st.motion = clip;
                st.speed = speed;
            }

            EditorUtility.SetDirty(ctrl);
        }

        private static AnimationClip FindClip(string fbxPath, string targetName, string excludeSubstring = null)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            AnimationClip partial = null;
            foreach (var obj in assets)
            {
                if (!(obj is AnimationClip clip)) continue;
                if (clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(excludeSubstring) && clip.name.Contains(excludeSubstring)) continue;

                if (string.Equals(clip.name, targetName, StringComparison.Ordinal)
                    || clip.name.EndsWith("|" + targetName, StringComparison.Ordinal))
                {
                    return clip;
                }

                if (partial == null && clip.name.Contains(targetName))
                    partial = clip;
            }
            return partial;
        }

        private static void EnsureFolder(string fullPath)
        {
            string[] parts = fullPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
#endif
