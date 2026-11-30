using HangarGame.CameraControl;
using HangarGame.Core;
using HangarGame.Interaction;
using HangarGame.Mechs;
using HangarGame.Repair;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HangarGame.UI
{
    public class HUDOverlay : MonoBehaviour
    {
        [Header("Ссылки")]
        public GameManager game;
        public HangarMechManager hangar;
        public RepairWorkbench workbench;
        public JaegerProject jaeger;
        public RoomCamera roomCamera;
        public PlayerRaycaster raycaster;

        [Header("Виджеты")]
        public Text txtResources;
        public Text txtRoomIndicator;
        public Button btnTurnLeft;
        public Button btnTurnRight;
        public GameObject mechSelectPanel;
        public Button btnPrevMech;
        public Button btnNextMech;
        public Button btnRechargeBattery;
        public Text txtCurrentMech;
        public Text txtHoverPrompt;
        public GameObject wbPanel;
        public Text txtWbTitle;
        public Text txtWbInfo;
        public GameObject victoryPanel;
        public Text txtVicTitle;
        public Text txtVicSub;
        public Image imgEndArtwork;
        public Button btnRestart;

        private string lastPrompt;
        private string overridePrompt;
        private float overridePromptTimer;
        private bool hasStarted;

        private int cachedMechIdx = -1;
        private int cachedMechCount = -1;
        private int cachedHp = -1;
        private int cachedEnergy = -1;
        private bool cachedDeployed;
        private bool cachedFullEnergy;

        private void Awake()
        {
            game ??= GameManager.Instance ?? FindAnyObjectByType<GameManager>();
            hangar ??= game?.hangar ?? FindAnyObjectByType<HangarMechManager>();
            workbench ??= game?.workbench ?? FindAnyObjectByType<RepairWorkbench>();
            jaeger ??= game?.jaeger ?? FindAnyObjectByType<JaegerProject>();
            roomCamera ??= game?.roomCamera ?? FindAnyObjectByType<RoomCamera>();
            raycaster ??= game?.raycaster ?? FindAnyObjectByType<PlayerRaycaster>();

            if (btnTurnLeft != null) { btnTurnLeft.onClick.RemoveAllListeners(); btnTurnLeft.onClick.AddListener(() => roomCamera?.TurnLeft()); }
            if (btnTurnRight != null) { btnTurnRight.onClick.RemoveAllListeners(); btnTurnRight.onClick.AddListener(() => roomCamera?.TurnRight()); }
            if (btnPrevMech != null) { btnPrevMech.onClick.RemoveAllListeners(); btnPrevMech.onClick.AddListener(() => { game?.PlaySfx(Sfx.Click); hangar?.PrevMech(); }); }
            if (btnNextMech != null) { btnNextMech.onClick.RemoveAllListeners(); btnNextMech.onClick.AddListener(() => { game?.PlaySfx(Sfx.Click); hangar?.NextMech(); }); }
            if (btnRechargeBattery != null) { btnRechargeBattery.onClick.RemoveAllListeners(); btnRechargeBattery.onClick.AddListener(() => { hangar?.RechargeCurrentMech(); UpdateMechInfo(true); }); }
            if (btnRestart != null) { btnRestart.onClick.RemoveAllListeners(); btnRestart.onClick.AddListener(() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex)); }
        }

        private void Start()
        {
            hasStarted = true;
            HookEvents(true);
        }

        private void OnEnable()
        {
            if (hasStarted) HookEvents(true);
        }

        private void OnDisable() => HookEvents(false);

        private void HookEvents(bool subscribe)
        {
            if (game != null)
            {
                game.OnResourcesChanged -= OnResourcesChanged;
                game.OnBaseHpChanged -= OnBaseHpChanged;
                game.OnJaegerProgressChanged -= OnJaegerChanged;
                game.OnViewChanged -= HandleViewChanged;
                game.OnGameWon -= ShowVictory;
                game.OnGameLost -= ShowDefeat;

                if (subscribe)
                {
                    game.OnResourcesChanged += OnResourcesChanged;
                    game.OnBaseHpChanged += OnBaseHpChanged;
                    game.OnJaegerProgressChanged += OnJaegerChanged;
                    game.OnViewChanged += HandleViewChanged;
                    game.OnGameWon += ShowVictory;
                    game.OnGameLost += ShowDefeat;
                }
            }

            if (hangar != null)
            {
                hangar.OnMechSwitched -= HandleMechSwitched;
                if (subscribe) hangar.OnMechSwitched += HandleMechSwitched;
            }

            if (workbench != null)
            {
                workbench.OnWorkChanged -= UpdateWorkbenchInfo;
                workbench.OnRepairRejected -= HandleRepairRejected;
                if (subscribe)
                {
                    workbench.OnWorkChanged += UpdateWorkbenchInfo;
                    workbench.OnRepairRejected += HandleRepairRejected;
                }
            }

            if (subscribe) RefreshAll();
        }

        private void Update()
        {
            if (game != null && game.CurrentView == RoomView.Hangar)
            {
                if (GameInput.PrevMech) hangar?.PrevMech();
                if (GameInput.NextMech) hangar?.NextMech();
            }

            if (game != null && game.sfx != null && game.sfx.IsIntroPlaying && GameInput.SkipBriefing)
            {
                game.sfx.StopIntroVoice();
                SetPrompt(raycaster != null ? raycaster.CurrentPrompt : "");
            }

            if (overridePromptTimer > 0f)
            {
                overridePromptTimer -= Time.deltaTime;
                if (overridePromptTimer <= 0f)
                {
                    overridePrompt = null;
                    SetPrompt(raycaster != null ? raycaster.CurrentPrompt : "");
                }
            }
            else if (game != null && game.sfx != null && game.sfx.IsIntroPlaying)
            {
                string sub = GetBriefingSubtitle(game.sfx.IntroTime);
                if (sub != lastPrompt)
                {
                    lastPrompt = sub;
                    if (txtHoverPrompt != null) txtHoverPrompt.text = sub;
                }
            }
            else
            {
                string prompt = raycaster != null ? raycaster.CurrentPrompt : "";
                if (prompt != lastPrompt)
                {
                    lastPrompt = prompt;
                    SetPrompt(prompt);
                }
            }

            if (mechSelectPanel != null && mechSelectPanel.activeSelf)
                UpdateMechInfo(false);
        }

        private void HandleRepairRejected(string message)
        {
            overridePrompt = message;
            overridePromptTimer = 2.2f;
            SetPrompt(message);
        }

        public void SetPrompt(string text)
        {
            if (txtHoverPrompt == null) return;
            if (!string.IsNullOrEmpty(overridePrompt))
            {
                txtHoverPrompt.text = overridePrompt;
                return;
            }
            if (!string.IsNullOrEmpty(text))
            {
                txtHoverPrompt.text = text;
                return;
            }

            RoomView view = game != null ? game.CurrentView : RoomView.Hangar;
            txtHoverPrompt.text = view switch
            {
                RoomView.Hangar => "A / D — смена робота  •  Клик по детали — ремонт  •  Q / E — пульт",
                RoomView.DispatchConsole => "Клик по радару — высадка / приказ  •  Колесо — зум  •  Tab — оружейная  •  Q / E — ангар",
                _ => "ПКМ — вращение  •  Колесо — масштаб  •  Пробел — готово"
            };
        }

        public void RefreshAll()
        {
            if (game != null)
            {
                RefreshTopBar();
                HandleViewChanged(game.CurrentView);
            }
            UpdateMechInfo(true);
            UpdateWorkbenchInfo();
            SetPrompt("");
        }

        private void OnResourcesChanged(int credits) => RefreshTopBar();
        private void OnBaseHpChanged(float hp, float max) => RefreshTopBar();
        private void OnJaegerChanged(float p) => RefreshTopBar();
        private void HandleMechSwitched(int idx) => UpdateMechInfo(true);

        private void RefreshTopBar()
        {
            if (txtResources == null || game == null) return;
            string jStr = jaeger != null ? $"{jaeger.CurrentStage}/{jaeger.TotalStages}" : "0/5";
            txtResources.text = $"Кредиты: {game.Credits}   |   База: {game.BaseHp:F0}%   |   Егерь: {jStr}";
        }

        private void HandleViewChanged(RoomView view)
        {
            if (txtRoomIndicator != null)
            {
                txtRoomIndicator.text = view switch
                {
                    RoomView.Hangar => "Ангар",
                    RoomView.DispatchConsole => "Пульт",
                    _ => "Верстак"
                };
            }

            bool showNav = view != RoomView.WorkbenchFocus;
            if (btnTurnLeft != null) btnTurnLeft.gameObject.SetActive(showNav);
            if (btnTurnRight != null) btnTurnRight.gameObject.SetActive(showNav);

            if (showNav)
            {
                string label = view == RoomView.Hangar ? "Пульт" : "Ангар";
                var lTxt = btnTurnLeft?.GetComponentInChildren<Text>();
                var rTxt = btnTurnRight?.GetComponentInChildren<Text>();
                if (lTxt != null) lTxt.text = $"◄ {label} (Q)";
                if (rTxt != null) rTxt.text = $"{label} (E) ►";
            }

            if (mechSelectPanel != null) mechSelectPanel.SetActive(view == RoomView.Hangar);
            if (wbPanel != null) wbPanel.SetActive(view == RoomView.WorkbenchFocus);
            if (view == RoomView.WorkbenchFocus) UpdateWorkbenchInfo();
            if (view == RoomView.Hangar) UpdateMechInfo(true);
            SetPrompt("");
        }

        private void UpdateWorkbenchInfo()
        {
            if (workbench == null || !workbench.HasItem) return;
            if (txtWbTitle != null)
            {
                string action = workbench.CurrentJaegerModule != null ? "Сборка Егеря" : "Ремонт";
                txtWbTitle.text = $"{action}: {workbench.CurrentItemName}";
            }
            if (txtWbInfo != null) txtWbInfo.text = workbench.RepairStepInfo;
        }

        private void UpdateMechInfo(bool force)
        {
            if (hangar?.CurrentMech == null || txtCurrentMech == null) return;

            var m = hangar.CurrentMech;
            int idx = hangar.CurrentIndex;
            int count = hangar.Mechs.Count;
            int hpInt = Mathf.RoundToInt(m.HpPercent);
            int enInt = Mathf.RoundToInt(m.currentEnergy);
            bool fullEnergy = m.currentEnergy >= m.maxEnergy * 0.99f;

            if (!force
                && idx == cachedMechIdx
                && count == cachedMechCount
                && m.isDeployed == cachedDeployed
                && hpInt == cachedHp
                && enInt == cachedEnergy
                && fullEnergy == cachedFullEnergy)
            {
                return;
            }

            cachedMechIdx = idx;
            cachedMechCount = count;
            cachedDeployed = m.isDeployed;
            cachedHp = hpInt;
            cachedEnergy = enInt;
            cachedFullEnergy = fullEnergy;

            if (m.isDeployed)
            {
                txtCurrentMech.text = $"{m.mechName} [{idx + 1}/{count}] — в бою";
                if (btnRechargeBattery != null) btnRechargeBattery.gameObject.SetActive(false);
                return;
            }

            txtCurrentMech.text = $"{m.mechName} [{idx + 1}/{count}]  •  ХП {hpInt}%  •  Бат. {enInt}%";
            if (btnRechargeBattery != null) btnRechargeBattery.gameObject.SetActive(!fullEnergy);
        }

        private static string GetBriefingSubtitle(float t)
        {
            if (t < 8f) return "Надя [Радио]: Приём! Спереди радар — выставляй и направляй роботов. (M — пропустить)";
            if (t < 24f) return "Надя [Радио]: Сзади мастерская (Q / E) — кликай по частям меха для ремонта. (M — пропустить)";
            if (t < 39f) return "Надя [Радио]: Следи за звуками тревоги, щитами и зарядом батарей роботов. (M — пропустить)";
            if (t < 47f) return "Надя [Радио]: Главная задача — собрать Егеря для победы над главным врагом. (M — пропустить)";
            if (t < 58f) return "Надя [Радио]: Экран справа (Tab) — магазин улучшений за кредиты с боёв. (M — пропустить)";
            return "Надя [Радио]: Всё рассказала. Сообщу, когда враги подойдут к базе! (M — пропустить)";
        }

        private void ShowVictory()
        {
            string title = jaeger != null && !jaeger.enableBossFight
                ? "Победа! Проект «Егерь» завершён"
                : "Победа! Кайдзю повержен";
            string sub = !string.IsNullOrEmpty(game?.EndGameReason) ? game.EndGameReason : "Егерь и база выстояли.";
            ShowEndPanel(title, sub, Resources.Load<Sprite>("UI/EndWin"), UITheme.AccentGreen);
        }

        private void ShowDefeat()
        {
            string sub = !string.IsNullOrEmpty(game?.EndGameReason) ? game.EndGameReason : "Противник прорвал периметр обороны.";
            ShowEndPanel("Поражение", sub, Resources.Load<Sprite>("UI/EndHurt2"), UITheme.AccentRed);
        }

        private void ShowEndPanel(string title, string sub, Sprite artwork, Color accentColor)
        {
            if (victoryPanel == null) return;
            victoryPanel.SetActive(true);

            if (victoryPanel.transform is RectTransform vrt)
            {
                vrt.sizeDelta = new Vector2(780f, 560f);
                vrt.anchoredPosition = Vector2.zero;
            }

            if (imgEndArtwork == null)
            {
                var found = victoryPanel.transform.Find("Img_EndArt")?.GetComponent<Image>();
                if (found != null)
                {
                    imgEndArtwork = found;
                }
                else
                {
                    var artGo = new GameObject("Img_EndArt");
                    artGo.transform.SetParent(victoryPanel.transform, false);
                    imgEndArtwork = artGo.AddComponent<Image>();
                    imgEndArtwork.raycastTarget = false;
                }
            }

            if (imgEndArtwork != null)
            {
                imgEndArtwork.sprite = artwork;
                imgEndArtwork.preserveAspect = true;
                imgEndArtwork.color = Color.white;
                imgEndArtwork.gameObject.SetActive(artwork != null);
                var rt = imgEndArtwork.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(0f, 16f);
                rt.sizeDelta = new Vector2(700f, 330f);
            }

            if (txtVicTitle != null)
            {
                txtVicTitle.text = title;
                txtVicTitle.color = accentColor;
                var rt = txtVicTitle.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 1f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -44f);
                rt.sizeDelta = new Vector2(720f, 48f);
            }

            if (txtVicSub != null)
            {
                txtVicSub.text = sub;
                var rt = txtVicSub.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 108f);
                rt.sizeDelta = new Vector2(720f, 44f);
            }

            if (btnRestart != null)
            {
                var rt = btnRestart.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 48f);
                rt.sizeDelta = new Vector2(240f, 48f);
            }
        }
    }
}
