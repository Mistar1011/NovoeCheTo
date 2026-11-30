using System;
using HangarGame.Armory;
using HangarGame.CameraControl;
using HangarGame.Dispatch;
using HangarGame.Interaction;
using HangarGame.Mechs;
using HangarGame.Repair;
using UnityEngine;

namespace HangarGame.Core
{
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Системы")]
        public HangarMechManager hangar;
        public ArmoryManager armory;
        public DispatchSystem dispatch;
        public JaegerProject jaeger;
        public RepairWorkbench workbench;
        public RoomCamera roomCamera;
        public HangarAudio sfx;
        public HangarAlarmLight alarmLight;
        public PlayerRaycaster raycaster;

        [Header("Экономика и база")]
        public int startingCredits = 220;
        public float maxBaseHp = 100f;

        public int Credits { get; private set; }
        public float BaseHp { get; private set; }
        public float JaegerProgress { get; private set; }
        public RoomView CurrentView { get; private set; } = RoomView.DispatchConsole;
        public bool IsGameWon { get; private set; }
        public bool IsGameLost { get; private set; }
        public string EndGameReason { get; private set; }

        public event Action<int> OnResourcesChanged;
        public event Action<float, float> OnBaseHpChanged;
        public event Action<RoomView> OnViewChanged;
        public event Action<float> OnJaegerProgressChanged;
        public event Action OnGameWon;
        public event Action OnGameLost;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ResolveMissingRefs();

            Credits = startingCredits;
            BaseHp = maxBaseHp;
        }

        private void Start()
        {
            OnResourcesChanged?.Invoke(Credits);
            OnBaseHpChanged?.Invoke(BaseHp, maxBaseHp);
        }

        public void ResolveMissingRefs()
        {
            hangar ??= FindAnyObjectByType<HangarMechManager>();
            armory ??= GetComponent<ArmoryManager>() ?? FindAnyObjectByType<ArmoryManager>();
            dispatch ??= GetComponent<DispatchSystem>() ?? FindAnyObjectByType<DispatchSystem>();
            jaeger ??= GetComponent<JaegerProject>() ?? FindAnyObjectByType<JaegerProject>();
            workbench ??= FindAnyObjectByType<RepairWorkbench>();
            roomCamera ??= FindAnyObjectByType<RoomCamera>();
            sfx ??= GetComponent<HangarAudio>() ?? FindAnyObjectByType<HangarAudio>();
            alarmLight ??= GetComponent<HangarAlarmLight>() ?? FindAnyObjectByType<HangarAlarmLight>();
            raycaster ??= FindAnyObjectByType<PlayerRaycaster>();
        }

        public void PlaySfx(Sfx sound) => sfx?.Play(sound);

        public bool CanAfford(int credits) => Credits >= credits;

        public bool TrySpend(int credits)
        {
            if (!CanAfford(credits)) return false;
            Credits -= credits;
            OnResourcesChanged?.Invoke(Credits);
            return true;
        }

        public void AddResources(int credits)
        {
            Credits += credits;
            OnResourcesChanged?.Invoke(Credits);
        }

        public void SwitchView(RoomView view)
        {
            if (CurrentView == view) return;
            CurrentView = view;
            OnViewChanged?.Invoke(view);
        }

        public void SetJaegerProgress(float progress)
        {
            JaegerProgress = Mathf.Clamp01(progress);
            OnJaegerProgressChanged?.Invoke(JaegerProgress);
        }

        public int ApplyBreachPenalty(int creditsCost, float baseDamage)
        {
            int lostCredits = Mathf.Min(Credits, Mathf.Max(0, creditsCost));
            Credits -= lostCredits;
            OnResourcesChanged?.Invoke(Credits);

            if (!IsGameWon && !IsGameLost)
            {
                BaseHp = Mathf.Max(0f, BaseHp - Mathf.Max(0f, baseDamage));
                OnBaseHpChanged?.Invoke(BaseHp, maxBaseHp);
                if (BaseHp <= 0f)
                    TriggerDefeat("Противник прорвал периметр обороны.");
            }

            return lostCredits;
        }

        public void TriggerDefeat(string reason = "Противник прорвал периметр обороны.")
        {
            if (IsGameWon || IsGameLost) return;
            EndGameReason = reason;
            IsGameLost = true;
            OnGameLost?.Invoke();
        }

        public void TriggerVictory(string reason = "Финальный враг повержен. База спасена.")
        {
            if (IsGameWon || IsGameLost) return;
            EndGameReason = reason;
            IsGameWon = true;
            OnGameWon?.Invoke();
        }
    }
}
