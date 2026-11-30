using System;
using System.Collections.Generic;
using HangarGame.Core;
using HangarGame.Dispatch;
using HangarGame.Mechs;
using HangarGame.Repair;
using UnityEngine;
using UnityEngine.UI;

namespace HangarGame.UI
{
    public class TerminalUI : MonoBehaviour
    {
        [Serializable]
        public class MechSlotView
        {
            public Button mainBtn;
            public Button shieldBtn;
            public Button recallBtn;
            public Image mainBg;
            public Image hpFill;
            public Image energyFill;
            public Image avatar;
            public Text title;
            public Text stats;
        }

        [Header("Ссылки")]
        public GameManager game;
        public HangarMechManager hangar;
        public DispatchSystem dispatch;
        public JaegerProject jaeger;

        [Header("Виджеты")]
        public Text txtRadarTitle;
        public Text txtBattleLog;
        public Text txtJaegerInfo;
        public Button btnBuildJaeger;
        public Text txtBuildBtn;
        public Button btnScanThreat;
        public RectTransform radarArea;
        public RadarClickHandler radarClick;
        public Transform markerContainer;
        public MechSlotView[] slots = new MechSlotView[3];

        private struct MarkerView
        {
            public GameObject root;
            public RectTransform rt;
            public Image bg;
            public Image fill;
            public Text label;
        }

        private readonly List<MarkerView> mechPool = new List<MarkerView>();
        private readonly List<MarkerView> enemyPool = new List<MarkerView>();
        private MarkerView baseMarker;
        private MarkerView jaegerMarker;
        private GameObject bossHudRoot;
        private Image bossHpFill;
        private Text bossHudLabel;
        private Button btnSelectJaeger;
        private Button btnJaegerShield;
        private Text txtJaegerShield;
        private float refreshTimer;
        private bool hasStarted;

        private void Awake()
        {
            game ??= GameManager.Instance ?? FindAnyObjectByType<GameManager>();
            hangar ??= game?.hangar ?? FindAnyObjectByType<HangarMechManager>();
            dispatch ??= game?.dispatch ?? FindAnyObjectByType<DispatchSystem>();
            jaeger ??= game?.jaeger ?? FindAnyObjectByType<JaegerProject>();

            if (radarClick != null) radarClick.onRadarClick = OnRadarClicked;

            if (btnBuildJaeger != null)
            {
                btnBuildJaeger.onClick.RemoveAllListeners();
                btnBuildJaeger.onClick.AddListener(() =>
                {
                    game?.PlaySfx(Sfx.Click);
                    jaeger?.StartNextStage();
                    Refresh();
                });
            }

            if (btnScanThreat != null)
            {
                btnScanThreat.onClick.RemoveAllListeners();
                btnScanThreat.onClick.AddListener(() =>
                {
                    game?.PlaySfx(Sfx.Click);
                    dispatch?.SpawnEnemy();
                    Refresh();
                });
            }

            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null) continue;
                int idx = i;

                if (s.mainBtn != null)
                {
                    s.mainBtn.onClick.RemoveAllListeners();
                    s.mainBtn.onClick.AddListener(() => OnSlotClicked(idx));
                }
                if (s.shieldBtn != null)
                {
                    s.shieldBtn.onClick.RemoveAllListeners();
                    s.shieldBtn.onClick.AddListener(() => OnShieldClicked(idx));
                }
                if (s.recallBtn != null)
                {
                    s.recallBtn.onClick.RemoveAllListeners();
                    s.recallBtn.onClick.AddListener(() => OnRecallClicked(idx));
                }
            }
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
                game.OnResourcesChanged -= OnGameDataChanged;
                game.OnBaseHpChanged -= OnHpDataChanged;
                game.OnJaegerProgressChanged -= OnProgressDataChanged;
                if (subscribe)
                {
                    game.OnResourcesChanged += OnGameDataChanged;
                    game.OnBaseHpChanged += OnHpDataChanged;
                    game.OnJaegerProgressChanged += OnProgressDataChanged;
                }
            }
            if (dispatch != null)
            {
                dispatch.OnRadarChanged -= Refresh;
                if (subscribe) dispatch.OnRadarChanged += Refresh;
            }
            if (subscribe) Refresh();
        }

        private void OnGameDataChanged(int credits) => Refresh();
        private void OnHpDataChanged(float hp, float max) => Refresh();
        private void OnProgressDataChanged(float p) => Refresh();

        private void Update()
        {
            if (game != null && game.CurrentView != RoomView.DispatchConsole)
                return;

            refreshTimer += Time.deltaTime;
            if (refreshTimer >= 0.1f)
            {
                refreshTimer = 0f;
                Refresh();
            }
        }

        private void OnSlotClicked(int slotIdx)
        {
            if (hangar == null || dispatch == null || slotIdx >= hangar.Mechs.Count) return;

            var mech = hangar.Mechs[slotIdx];
            game?.PlaySfx(Sfx.Click);

            bool toggleOff = !mech.CanDeploy() || (dispatch.SelectedMechId == mech.id && dispatch.IsDeployMode);
            dispatch.SelectedMechId = mech.id;
            dispatch.IsDeployMode = !toggleOff;
            Refresh();
        }

        private void OnShieldClicked(int slotIdx)
        {
            if (hangar == null || dispatch == null || slotIdx >= hangar.Mechs.Count) return;
            dispatch.ToggleMechShield(hangar.Mechs[slotIdx].id);
        }

        private void OnRecallClicked(int slotIdx)
        {
            if (hangar == null || dispatch == null || slotIdx >= hangar.Mechs.Count) return;
            dispatch.RecallMech(hangar.Mechs[slotIdx].id);
        }

        private Vector2 RadarToUI(Vector2 worldPos)
        {
            if (radarArea == null) return worldPos;
            float sx = Mathf.Max(0.1f, (radarArea.rect.width - 130f) / 900f);
            float sy = Mathf.Max(0.1f, (radarArea.rect.height - 64f) / 480f);
            return new Vector2(worldPos.x * sx, worldPos.y * sy);
        }

        private Vector2 UIToRadar(Vector2 localPos)
        {
            if (radarArea == null) return localPos;
            float sx = Mathf.Max(0.1f, (radarArea.rect.width - 130f) / 900f);
            float sy = Mathf.Max(0.1f, (radarArea.rect.height - 64f) / 480f);
            return new Vector2(Mathf.Clamp(localPos.x / sx, -440f, 440f), Mathf.Clamp(localPos.y / sy, -235f, 235f));
        }

        public void OnRadarClicked(Vector2 pos)
        {
            if (dispatch == null || hangar == null) return;

            Vector2 mapPos = UIToRadar(pos);
            MechUnit selected = dispatch.SelectedMechId == DispatchSystem.JaegerUnitId
                ? dispatch.JaegerAlly
                : (dispatch.SelectedMechId >= 0 ? hangar.GetMechById(dispatch.SelectedMechId) : null);

            if (selected != null && dispatch.IsDeployMode && !selected.isDeployed)
            {
                dispatch.DeployMech(selected.id, mapPos);
                return;
            }

            // Allow switching to another deployed mech (including Егерь) on the radar even when one is already selected.
            var nearby = dispatch.GetClosestMech(mapPos, 72f);
            if (nearby != null && (selected == null || nearby.id != selected.id || !selected.isDeployed))
            {
                dispatch.SelectedMechId = nearby.id;
                dispatch.IsDeployMode = false;
                game?.PlaySfx(Sfx.Click);
                Refresh();
                return;
            }

            if (selected != null && selected.isDeployed)
            {
                dispatch.OrderMechMove(selected.id, mapPos);
            }
        }

        public void Refresh()
        {
            if (dispatch == null) return;

            if (txtRadarTitle != null)
            {
                var boss = dispatch.ActiveBoss;
                int enemies = dispatch.Enemies.Count;
                float baseHp = game != null ? game.BaseHp : 100f;
                if (boss != null)
                {
                    float jHp = dispatch.JaegerAlly != null ? dispatch.JaegerAlly.HpPercent : 0f;
                    txtRadarTitle.text = $"БОСС-ФАЙТ  •  Кайдзю {boss.hp:F0}/{boss.maxHp:F0}  •  Егерь {jHp:F0}%";
                    txtRadarTitle.color = UITheme.AccentRed;
                }
                else
                {
                    txtRadarTitle.text = enemies > 0
                        ? $"РАДАР ОБОРОНЫ   •   УГРОЗ: {enemies}   •   БАЗА: {baseHp:F0}%"
                        : $"РАДАР ОБОРОНЫ   •   ПЕРИМЕТР ЧИСТ   •   БАЗА: {baseHp:F0}%";
                    txtRadarTitle.color = enemies > 0 ? UITheme.AccentAmber : UITheme.TextMain;
                }
            }

            if (txtJaegerInfo != null && jaeger != null)
                txtJaegerInfo.text = jaeger.IsComplete ? "Егерь 5/5" : $"Егерь {jaeger.CurrentStage}/{jaeger.TotalStages}";

            if (btnBuildJaeger != null && jaeger != null)
            {
                bool canBuild = jaeger.CanStartNext();
                btnBuildJaeger.interactable = canBuild;
                var img = btnBuildJaeger.GetComponent<Image>();
                if (img != null)
                    img.color = jaeger.IsComplete ? UITheme.AccentGreen : (canBuild ? UITheme.AccentTeal : UITheme.BgCard);
                if (txtBuildBtn != null)
                {
                    if (jaeger.IsComplete)
                    {
                        txtBuildBtn.text = "Егерь готов";
                        txtBuildBtn.color = UITheme.TextMain;
                    }
                    else
                    {
                        int s = jaeger.CurrentStage;
                        txtBuildBtn.text = $"Собрать: {jaeger.GetStageName(s)}";
                        txtBuildBtn.color = canBuild ? UITheme.TextMain : UITheme.TextMuted;
                    }
                }
            }

            if (txtBattleLog != null)
                txtBattleLog.text = dispatch.LastBattleLog;

            UpdateSlots();
            UpdateRadarMarkers();
        }

        private void UpdateSlots()
        {
            if (hangar == null) return;

            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                if (slot == null) continue;
                if (i >= hangar.Mechs.Count)
                {
                    if (slot.mainBtn != null) slot.mainBtn.gameObject.SetActive(false);
                    continue;
                }

                if (slot.avatar != null)
                    slot.avatar.enabled = slot.avatar.sprite != null;

                var m = hangar.Mechs[i];
                bool selected = dispatch.SelectedMechId == m.id;
                bool damagedParts = m.HasMissingOrDetachedParts();

                if (slot.mainBg != null)
                {
                    if (selected && dispatch.IsDeployMode) slot.mainBg.color = UITheme.AccentAmber;
                    else if (selected) slot.mainBg.color = UITheme.AccentTeal;
                    else if (m.isDeployed) slot.mainBg.color = UITheme.AccentGreen;
                    else if (damagedParts) slot.mainBg.color = UITheme.AccentRed;
                    else slot.mainBg.color = UITheme.BgHeader;
                }

                if (slot.title != null)
                    slot.title.text = $"{m.mechName}  •  {GetMechStatus(m, selected, damagedParts)}";

                if (slot.hpFill != null)
                {
                    float hpR = m.GetTotalHpPercent();
                    slot.hpFill.color = hpR > 0.5f ? UITheme.AccentGreen : (hpR > 0.25f ? UITheme.AccentAmber : UITheme.AccentRed);
                    UIBuilder.SetBar(slot.hpFill, hpR);
                }

                if (slot.energyFill != null)
                    UIBuilder.SetBar(slot.energyFill, m.maxEnergy > 0f ? m.currentEnergy / m.maxEnergy : 0f);

                if (slot.stats != null)
                    slot.stats.text = $"ХП {m.HpPercent:F0}%     ЭН {m.currentEnergy:F0}%";

                if (slot.shieldBtn != null)
                {
                    slot.shieldBtn.gameObject.SetActive(m.isDeployed);
                    slot.shieldBtn.interactable = m.isDeployed;
                    var img = slot.shieldBtn.GetComponent<Image>();
                    if (img != null) img.color = m.isShieldActive ? UITheme.AccentAmber : UITheme.AccentTeal;
                    var st = slot.shieldBtn.GetComponentInChildren<Text>();
                    if (st != null) st.text = m.isShieldActive ? "Щит: ВКЛ" : "Щит";
                }

                if (slot.recallBtn != null)
                {
                    slot.recallBtn.gameObject.SetActive(m.isDeployed);
                    slot.recallBtn.interactable = m.isDeployed && !m.isReturning;
                    var img = slot.recallBtn.GetComponent<Image>();
                    if (img != null) img.color = !m.isReturning ? UITheme.AccentRed : UITheme.BgRecessed;
                    var rt = slot.recallBtn.GetComponentInChildren<Text>();
                    if (rt != null) rt.text = m.isReturning ? "Отходит" : "На базу";
                }
            }
        }

        private string GetMechStatus(MechUnit m, bool selected, bool damagedParts)
        {
            if (m.isReturning) return "Отходит";
            if (m.isDeployed) return "В бою";
            if (selected && dispatch.IsDeployMode) return "Укажите точку";
            if (damagedParts) return "Нужен ремонт";
            return m.CanDeploy() ? "Готов" : "Разряд / крит.";
        }

        private void UpdateRadarMarkers()
        {
            if (markerContainer == null) return;

            if (baseMarker.root == null)
            {
                GameObject go = UIBuilder.Panel(markerContainer, "BaseMarker", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 22f), UITheme.BgHeader, UITheme.AccentTeal);
                go.GetComponent<Image>().raycastTarget = false;
                Text lbl = UIBuilder.Label(go.transform, "Txt", "БАЗА", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(104f, 18f), 11, UITheme.AccentTeal, null, FontStyle.Bold);
                baseMarker = new MarkerView { root = go, rt = go.GetComponent<RectTransform>(), label = lbl };
            }
            baseMarker.rt.anchoredPosition = RadarToUI(dispatch.BasePosition);

            if (jaegerMarker.root == null)
            {
                GameObject go = UIBuilder.Panel(markerContainer, "JaegerFieldMarker", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(108f, 36f), UITheme.AccentAmber, UITheme.TextMain);
                go.GetComponent<Image>().raycastTarget = false;
                Text lbl = UIBuilder.Label(go.transform, "Txt", "ЕГЕРЬ", new Vector2(0.5f, 0.5f), new Vector2(0f, 5f), new Vector2(100f, 18f), 12, UITheme.TextMain, null, FontStyle.Bold);
                Image fill = UIBuilder.BarFill(go.transform, "Hp", new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(96f, 5f), UITheme.BgRecessed, UITheme.AccentGreen);
                jaegerMarker = new MarkerView { root = go, rt = go.GetComponent<RectTransform>(), bg = go.GetComponent<Image>(), fill = fill, label = lbl };
            }

            bool showJaeger = dispatch.JaegerAlly != null && dispatch.JaegerAlly.isDeployed;
            jaegerMarker.root.SetActive(showJaeger);
            if (showJaeger)
            {
                var j = dispatch.JaegerAlly;
                jaegerMarker.rt.anchoredPosition = RadarToUI(j.battlefieldPos);
                bool jSel = dispatch.SelectedMechId == DispatchSystem.JaegerUnitId;
                jaegerMarker.bg.color = j.isShieldActive ? UITheme.AccentAmber : (jSel ? UITheme.AccentTeal : UITheme.AccentGreen);
                jaegerMarker.label.text = j.isShieldActive ? "ЕГЕРЬ [ЩИТ]" : "ЕГЕРЬ";
                UIBuilder.SetBar(jaegerMarker.fill, j.maxHp > 0f ? j.currentHp / j.maxHp : 1f);
            }

            UpdateBossBanner();

            int mechIdx = 0;
            if (hangar != null)
            {
                foreach (var m in hangar.Mechs)
                {
                    if (m == null || !m.isDeployed) continue;
                    var view = GetOrCreateMarker(mechPool, mechIdx++, true);
                    view.root.SetActive(true);
                    view.rt.anchoredPosition = RadarToUI(m.battlefieldPos);
                    view.bg.color = m.isShieldActive ? UITheme.AccentAmber : (dispatch.SelectedMechId == m.id ? UITheme.AccentTeal : UITheme.AccentGreen);
                    view.label.text = m.mechName.Split(' ')[0];
                    UIBuilder.SetBar(view.fill, m.GetTotalHpPercent());
                }
            }
            for (int i = mechIdx; i < mechPool.Count; i++) mechPool[i].root.SetActive(false);

            int enemyCount = dispatch.Enemies.Count;
            for (int i = 0; i < enemyCount; i++)
            {
                var e = dispatch.Enemies[i];
                var view = GetOrCreateMarker(enemyPool, i, false);
                view.root.SetActive(true);
                view.rt.anchoredPosition = RadarToUI(e.position);
                view.rt.sizeDelta = e.isBoss ? new Vector2(182f, 44f) : new Vector2(124f, 34f);
                view.bg.color = e.isBoss ? new Color(0.55f, 0.08f, 0.12f, 0.98f) : new Color(0.28f, 0.08f, 0.09f, 0.96f);
                view.label.text = e.isBoss ? $"{e.name}\n{e.hp:F0}/{e.maxHp:F0}" : $"{e.name}\n{e.hp:F0}  •  {e.weakAgainst.ToRu()}";
                UIBuilder.SetBar(view.fill, e.maxHp > 0f ? e.hp / e.maxHp : 1f);
            }
            for (int i = enemyCount; i < enemyPool.Count; i++) enemyPool[i].root.SetActive(false);
        }

        private void UpdateBossBanner()
        {
            if (radarArea == null) return;
            bool active = dispatch != null && dispatch.IsBossFightActive && dispatch.ActiveBoss != null;
            if (!active)
            {
                if (bossHudRoot != null) bossHudRoot.SetActive(false);
                return;
            }

            if (bossHudRoot == null)
            {
                Font f = UIBuilder.GetFont(13);
                bossHudRoot = UIBuilder.Panel(radarArea, "BossFightBanner", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(1140f, 38f), new Color(0.14f, 0.06f, 0.08f, 0.92f), UITheme.AccentRed);
                bossHudLabel = UIBuilder.Label(bossHudRoot.transform, "Txt_Boss", "КАЙДЗЮ", new Vector2(0f, 0.5f), new Vector2(190f, 0f), new Vector2(360f, 26f), 14, UITheme.AccentAmber, f, FontStyle.Bold, TextAnchor.MiddleLeft);
                bossHpFill = UIBuilder.BarFill(bossHudRoot.transform, "Bar_BossHp", new Vector2(0.5f, 0.5f), new Vector2(-10f, 0f), new Vector2(400f, 12f), UITheme.BgRecessed, UITheme.AccentRed);
                btnSelectJaeger = UIBuilder.Button(bossHudRoot.transform, "Btn_SelJaeger", "Вести Егеря", new Vector2(1f, 0.5f), new Vector2(-190f, 0f), new Vector2(150f, 26f), UITheme.AccentTeal, null, 13, f);
                btnSelectJaeger.onClick.AddListener(() =>
                {
                    if (dispatch?.JaegerAlly != null)
                    {
                        dispatch.SelectedMechId = DispatchSystem.JaegerUnitId;
                        dispatch.IsDeployMode = false;
                        game?.PlaySfx(Sfx.Click);
                        Refresh();
                    }
                });
                btnJaegerShield = UIBuilder.Button(bossHudRoot.transform, "Btn_JShield", "Щит Егеря", new Vector2(1f, 0.5f), new Vector2(-56f, 0f), new Vector2(104f, 26f), UITheme.AccentAmber, null, 13, f);
                btnJaegerShield.onClick.AddListener(() => dispatch?.ToggleMechShield(DispatchSystem.JaegerUnitId));
                txtJaegerShield = btnJaegerShield.GetComponentInChildren<Text>();
            }

            bossHudRoot.SetActive(true);
            var boss = dispatch.ActiveBoss;
            var j = dispatch.JaegerAlly;
            float jHpPct = j != null && j.maxHp > 0f ? (j.currentHp / j.maxHp) * 100f : 0f;
            float jEn = j != null ? j.currentEnergy : 0f;
            bossHudLabel.text = $"КАЙДЗЮ {boss.hp:F0}/{boss.maxHp:F0}  •  ЕГЕРЬ {jHpPct:F0}% (Эн {jEn:F0}%)";
            UIBuilder.SetBar(bossHpFill, boss.maxHp > 0f ? boss.hp / boss.maxHp : 0f);
            if (txtJaegerShield != null && j != null)
                txtJaegerShield.text = j.isShieldActive ? "Щит: ВКЛ" : "Щит";
        }

        private MarkerView GetOrCreateMarker(List<MarkerView> pool, int idx, bool isMech)
        {
            if (idx < pool.Count) return pool[idx];

            Vector2 size = isMech ? new Vector2(74f, 28f) : new Vector2(124f, 34f);
            Color bgCol = isMech ? UITheme.AccentTeal : new Color(0.28f, 0.08f, 0.09f, 0.96f);
            Color border = isMech ? UITheme.TextMain : UITheme.AccentRed;

            GameObject go = UIBuilder.Panel(markerContainer, isMech ? $"MechMarker_{idx}" : $"EnemyMarker_{idx}", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size, bgCol, border);
            go.GetComponent<Image>().raycastTarget = false;

            Text lbl = UIBuilder.Label(go.transform, "Txt", "", new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(size.x - 6f, isMech ? 16f : 24f), isMech ? 11 : 10, UITheme.TextMain, null, isMech ? FontStyle.Bold : FontStyle.Normal);
            Image fill = UIBuilder.BarFill(go.transform, "Hp", new Vector2(0.5f, 0f), new Vector2(0f, 3f), new Vector2(size.x - 10f, isMech ? 4f : 3f), UITheme.BgRecessed, isMech ? UITheme.AccentGreen : UITheme.AccentRed);

            var mv = new MarkerView { root = go, rt = go.GetComponent<RectTransform>(), bg = go.GetComponent<Image>(), fill = fill, label = lbl };
            pool.Add(mv);
            return mv;
        }
    }
}
