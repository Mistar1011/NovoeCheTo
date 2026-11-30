using System.Collections;
using HangarGame.CameraControl;
using HangarGame.Core;
using HangarGame.Dispatch;
using UnityEngine;

namespace HangarGame.Repair
{
    public class JaegerProject : MonoBehaviour
    {
        public GameManager game;
        public RepairWorkbench workbench;
        public RoomCamera roomCamera;
        public DispatchSystem dispatch;

        public Transform[] stageVisualParts = new Transform[5];
        public GameObject[] stageWorkbenchPrefabs = new GameObject[5];
        public GameObject platePrefab;

        public string[] stageNames = { "Голова", "Левая рука", "Правая рука", "Щит", "Копьё" };
        public int[] stageCredits = { 160, 210, 260, 330, 420 };

        [Header("Финал")]
        [Tooltip("Если выключено — победа сразу после сборки 5/5. Включите галочку, чтобы вернуть финальный босс-файт с Егерем.")]
        public bool enableBossFight = false;

        public int CurrentStage { get; private set; }
        public int TotalStages => 5;
        public bool IsComplete => CurrentStage >= TotalStages;

        [ContextMenu("Вкл/выкл босс-файт")]
        public void ToggleBossFight() => enableBossFight = !enableBossFight;
        public void SetBossFightEnabled(bool enabled) => enableBossFight = enabled;

        private void Awake()
        {
            game ??= GetComponent<GameManager>() ?? FindAnyObjectByType<GameManager>();
            workbench ??= game?.workbench ?? FindAnyObjectByType<RepairWorkbench>();
            roomCamera ??= game?.roomCamera ?? FindAnyObjectByType<RoomCamera>();
            dispatch ??= game?.dispatch ?? FindAnyObjectByType<DispatchSystem>();
        }

        private void Start()
        {
            RefreshVisualStages();
            if (workbench != null && platePrefab != null)
                workbench.platePrefab = platePrefab;
        }

        public string GetStageName(int idx) => (stageNames != null && idx >= 0 && idx < stageNames.Length) ? stageNames[idx] : $"Этап {idx + 1}";
        public int GetStageCredits(int idx) => (stageCredits != null && idx >= 0 && idx < stageCredits.Length) ? stageCredits[idx] : 0;

        public void RefreshVisualStages()
        {
            if (stageVisualParts == null) return;
            for (int i = 0; i < stageVisualParts.Length; i++)
                if (stageVisualParts[i] != null) stageVisualParts[i].gameObject.SetActive(i < CurrentStage);
        }

        public bool CanStartNext()
        {
            return !IsComplete
                && workbench != null
                && !workbench.HasItem
                && game != null
                && game.CanAfford(stageCredits[CurrentStage]);
        }

        public void StartNextStage()
        {
            if (!CanStartNext()) return;
            if (!game.TrySpend(stageCredits[CurrentStage])) return;

            if (platePrefab != null && workbench != null)
                workbench.platePrefab = platePrefab;

            GameObject model = CreateWorkbenchModel(CurrentStage);
            workbench?.ReceiveJaegerModule(model, stageNames[CurrentStage], OnStageCompleted);
        }

        private void OnStageCompleted()
        {
            int doneIdx = CurrentStage++;
            if (stageVisualParts != null && doneIdx < stageVisualParts.Length && stageVisualParts[doneIdx] != null)
            {
                var part = stageVisualParts[doneIdx];
                part.gameObject.SetActive(true);
                if (Application.isPlaying) StartCoroutine(AnimateStageMount(part));
            }

            game?.PlaySfx(Sfx.JaegerStage);
            roomCamera?.Shake(0.32f, 0.14f);
            game?.SetJaegerProgress(CurrentStage / (float)TotalStages);

            if (IsComplete)
            {
                if (enableBossFight && dispatch != null)
                {
                    dispatch.StartJaegerBossFight();
                    game?.SwitchView(RoomView.DispatchConsole);
                    roomCamera?.Shake(0.45f, 0.2f);
                }
                else
                {
                    game?.PlaySfx(Sfx.Victory);
                    game?.TriggerVictory("Егерь полностью собран и готов к бою!");
                }
            }
        }

        private static IEnumerator AnimateStageMount(Transform part)
        {
            Vector3 targetScale = part.localScale;
            part.localScale = targetScale * 0.1f;

            float t = 0f;
            const float dur = 0.4f;
            while (t < dur && part != null)
            {
                t += Time.deltaTime;
                part.localScale = Vector3.Lerp(targetScale * 0.1f, targetScale, Mathf.SmoothStep(0f, 1f, t / dur));
                yield return null;
            }
            if (part != null) part.localScale = targetScale;
        }

        private GameObject CreateWorkbenchModel(int stageIndex)
        {
            GameObject prefab = stageWorkbenchPrefabs != null && stageIndex < stageWorkbenchPrefabs.Length
                ? stageWorkbenchPrefabs[stageIndex]
                : null;

            if (prefab != null)
            {
                GameObject instance = Instantiate(prefab);
                instance.name = $"Jaeger_Work_{stageIndex}";
                return instance;
            }

            GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallback.name = $"Jaeger_Work_{stageIndex}";
            fallback.transform.localScale = new Vector3(0.45f, 0.35f, 0.45f);
            return fallback;
        }
    }
}
