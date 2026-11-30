using System;
using System.Collections.Generic;
using HangarGame.CameraControl;
using HangarGame.Core;
using HangarGame.Mechs;
using HangarGame.Repair;
using UnityEngine;

namespace HangarGame.Dispatch
{
    public class DispatchSystem : MonoBehaviour
    {
        [Header("Ссылки")]
        public GameManager game;
        public HangarMechManager hangar;
        public RepairWorkbench workbench;
        public RoomCamera roomCamera;
        public HangarAlarmLight alarmLight;

        [Header("Волны")]
        public float firstEnemyDelay = 9f;
        public float minSpawnInterval = 21f;
        public float maxSpawnInterval = 29f;
        public float workbenchTimerMultiplier = 0.65f;
        public int maxActiveEnemies = 5;

        [Header("Прорыв к базе")]
        public int breachCreditsPenalty = 45;
        public float breachBaseDamage = 20f;

        [Header("Дистанция боя на радаре")]
        public float combatEngageRange = 185f;
        public float holdToFightRange = 145f;
        public float enemyAggroRange = 210f;

        public const int JaegerUnitId = 99;

        public List<EnemyDot> Enemies { get; } = new List<EnemyDot>();
        public string LastBattleLog { get; private set; } = "Радар чист.";
        public int SelectedMechId { get; set; } = -1;
        public bool IsDeployMode { get; set; }
        public Vector2 BasePosition => basePos;
        public bool IsBossFightActive { get; private set; }
        public MechUnit JaegerAlly { get; private set; }
        public EnemyDot ActiveBoss
        {
            get
            {
                foreach (var e in Enemies)
                    if (e != null && e.isBoss) return e;
                return null;
            }
        }

        public event Action OnRadarChanged;

        private readonly Vector2 basePos = new Vector2(0f, -240f);
        private float spawnTimer;
        private float bossAddTimer = 14f;
        private int enemyCounter;
        private bool introCompleted;

        private static readonly string[] EnemyNames = { "Разведчик", "Огнемётчик", "Штурмовик", "Кислотник" };
        private static readonly DamageType[] DamageTypes = { DamageType.Physical, DamageType.Plasma, DamageType.Thermal, DamageType.Corrosive };

        private void Awake()
        {
            game ??= GetComponent<GameManager>() ?? FindAnyObjectByType<GameManager>();
            hangar ??= game?.hangar ?? FindAnyObjectByType<HangarMechManager>();
            workbench ??= game?.workbench ?? FindAnyObjectByType<RepairWorkbench>();
            roomCamera ??= game?.roomCamera ?? FindAnyObjectByType<RoomCamera>();
            alarmLight ??= GetComponent<HangarAlarmLight>() ?? FindAnyObjectByType<HangarAlarmLight>();

            spawnTimer = firstEnemyDelay;
        }

        private void Update()
        {
            if (game != null && (game.IsGameWon || game.IsGameLost)) return;

            StepWaveSpawner();
            StepEnemies();
            StepMechs();
        }

        private void StepWaveSpawner()
        {
            if (game != null && game.sfx != null && game.sfx.IsIntroPlaying)
                return;

            if (!introCompleted)
            {
                introCompleted = true;
                spawnTimer = Mathf.Min(spawnTimer, 2.2f);
            }

            if (IsBossFightActive)
            {
                bossAddTimer -= Time.deltaTime;
                if (bossAddTimer <= 0f)
                {
                    bossAddTimer = 15f;
                    if (Enemies.Count < maxActiveEnemies + 1)
                        SpawnEnemy();
                }
                return;
            }

            float tick = Time.deltaTime;
            if (game != null && game.CurrentView == RoomView.WorkbenchFocus)
                tick *= workbenchTimerMultiplier;

            spawnTimer -= tick;
            if (spawnTimer > 0f) return;

            float paceScale = Mathf.Max(0.70f, 1f - enemyCounter * 0.016f);
            spawnTimer = UnityEngine.Random.Range(minSpawnInterval, maxSpawnInterval) * paceScale;

            if (Enemies.Count >= maxActiveEnemies) return;
            SpawnEnemy();

            float pairChance = enemyCounter >= 14 ? 0.42f : (enemyCounter >= 7 ? 0.30f : 0f);
            if (pairChance > 0f && Enemies.Count < maxActiveEnemies && UnityEngine.Random.value < pairChance)
                SpawnEnemy();
        }

        public void StartJaegerBossFight()
        {
            if (IsBossFightActive) return;
            IsBossFightActive = true;
            bossAddTimer = 12f;

            if (JaegerAlly == null)
            {
                var go = new GameObject("Jaeger_Field_Ally");
                go.transform.SetParent(transform, false);
                JaegerAlly = go.AddComponent<MechUnit>();
                JaegerAlly.id = JaegerUnitId;
                JaegerAlly.mechName = "Егерь";
                JaegerAlly.maxHp = 520f;
                JaegerAlly.currentHp = 520f;
                JaegerAlly.attackPower = 54f;
                JaegerAlly.moveSpeed = 52f;
                JaegerAlly.maxEnergy = 100f;
                JaegerAlly.currentEnergy = 100f;
            }

            JaegerAlly.isDeployed = true;
            JaegerAlly.isReturning = false;
            JaegerAlly.isShieldActive = false;
            JaegerAlly.battlefieldPos = new Vector2(0f, -95f);
            JaegerAlly.targetPos = new Vector2(0f, -95f);
            SelectedMechId = JaegerUnitId;
            IsDeployMode = false;

            enemyCounter++;
            var boss = new EnemyDot
            {
                id = enemyCounter,
                name = "БОСС: Кайдзю «Омега»",
                position = new Vector2(0f, 195f),
                attackType = DamageType.Thermal,
                weakAgainst = DamageType.Physical,
                hp = 1350f,
                maxHp = 1350f,
                speed = 10.5f,
                attackPower = 26f,
                rewardCredits = 1000,
                isBoss = true
            };
            Enemies.Add(boss);
            alarmLight?.SetAlarm(true);
            game?.PlaySfx(Sfx.Alarm);
            game?.PlaySfx(Sfx.JaegerStage);
            LastBattleLog = "БОСС-ФАЙТ! Ведите Егеря по радару и поддерживайте его мехами!";
            OnRadarChanged?.Invoke();
        }

        public void SpawnEnemy()
        {
            enemyCounter++;
            int tier = Mathf.Min(5, (enemyCounter - 1) / 4);
            int typeIdx = UnityEngine.Random.Range(0, DamageTypes.Length);
            DamageType atk = DamageTypes[typeIdx];
            DamageType weak = DamageTypes[(typeIdx + 1) % DamageTypes.Length];

            var enemy = new EnemyDot
            {
                id = enemyCounter,
                name = $"{EnemyNames[UnityEngine.Random.Range(0, EnemyNames.Length)]} #{enemyCounter}",
                position = new Vector2(UnityEngine.Random.Range(-420f, 420f), 240f),
                attackType = atk,
                weakAgainst = weak,
                hp = UnityEngine.Random.Range(135f, 175f) + tier * 55f,
                speed = UnityEngine.Random.Range(12f, 18f) + tier * 1.4f,
                attackPower = UnityEngine.Random.Range(14f, 19f) + tier * 3.5f,
                rewardCredits = UnityEngine.Random.Range(75, 100) + tier * 15
            };
            enemy.maxHp = enemy.hp;

            Enemies.Add(enemy);
            alarmLight?.SetAlarm(true);
            LastBattleLog = $"{enemy.name} на подходе (уязв.: {weak.ToRu()}).";
            OnRadarChanged?.Invoke();
        }

        private void StepEnemies()
        {
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var enemy = Enemies[i];
                if (enemy.hp <= 0f)
                {
                    Enemies.RemoveAt(i);
                    game?.AddResources(enemy.rewardCredits);
                    if (enemy.isBoss)
                    {
                        Enemies.Clear();
                        IsBossFightActive = false;
                        alarmLight?.SetAlarm(false);
                        LastBattleLog = "БОСС ПОВЕРЖЕН! Егерь одержал победу!";
                        game?.PlaySfx(Sfx.Victory);
                        game?.TriggerVictory("Кайдзю «Омега» уничтожен! Егерь и база выстояли.");
                        OnRadarChanged?.Invoke();
                        return;
                    }
                    LastBattleLog = $"{enemy.name} уничтожен (+{enemy.rewardCredits} кр).";
                    game?.PlaySfx(Sfx.Success);
                    if (Enemies.Count == 0) alarmLight?.SetAlarm(false);
                    OnRadarChanged?.Invoke();
                    continue;
                }

                float aggro = enemy.isBoss ? 520f : enemyAggroRange;
                MechUnit targetMech = GetClosestMech(enemy.position, aggro);
                Vector2 target = targetMech != null ? targetMech.battlefieldPos : basePos;
                float spd = enemy.speed;
                if (enemy.isBoss && JaegerAlly != null && JaegerAlly.isDeployed && Vector2.Distance(enemy.position, JaegerAlly.battlefieldPos) <= holdToFightRange)
                    spd *= 0.25f;
                enemy.position = Vector2.MoveTowards(enemy.position, target, spd * Time.deltaTime);

                if (Vector2.Distance(enemy.position, basePos) < 15f)
                {
                    Enemies.RemoveAt(i);
                    HandleBreach(enemy);
                }
            }
        }

        private void HandleBreach(EnemyDot enemy)
        {
            int lostC = game != null
                ? game.ApplyBreachPenalty(breachCreditsPenalty, breachBaseDamage)
                : 0;

            roomCamera?.Shake(0.35f, 0.16f);
            game?.PlaySfx(Sfx.Alarm);
            float baseHp = game != null ? game.BaseHp : 0f;
            LastBattleLog = $"Прорыв {enemy.name}: база {baseHp:F0}%, -{lostC} кр";
            if (Enemies.Count == 0) alarmLight?.SetAlarm(false);
            OnRadarChanged?.Invoke();
        }

        private void StepMechs()
        {
            if (JaegerAlly != null && JaegerAlly.isDeployed)
                StepJaegerAlly();

            if (hangar == null) return;

            foreach (var mech in hangar.Mechs)
            {
                if (mech == null || !mech.isDeployed) continue;

                bool hasUpgradedShield = mech.equippedLeftWeaponId != Armory.ArmoryCatalog.DefaultShieldId;
                float shieldDrain = hasUpgradedShield ? 2.9f : 4.6f;
                float drain = (mech.isShieldActive ? shieldDrain : 1.5f) * Time.deltaTime;
                mech.currentEnergy = Mathf.Max(0f, mech.currentEnergy - drain);
                if (mech.currentEnergy <= 0f)
                {
                    mech.isShieldActive = false;
                    if (!mech.isReturning)
                    {
                        RecallMech(mech.id);
                        LastBattleLog = $"{mech.mechName}: разряд батареи, возврат.";
                        game?.PlaySfx(Sfx.Alarm);
                    }
                }

                EnemyDot enemy = GetClosestEnemy(mech.battlefieldPos, combatEngageRange);
                bool holdToFight = !mech.isReturning
                    && enemy != null
                    && Vector2.Distance(mech.battlefieldPos, enemy.position) <= holdToFightRange
                    && Vector2.Distance(mech.targetPos, enemy.position) <= 220f;

                if (!holdToFight && Vector2.Distance(mech.battlefieldPos, mech.targetPos) > 4f)
                    mech.battlefieldPos = Vector2.MoveTowards(mech.battlefieldPos, mech.targetPos, mech.moveSpeed * Time.deltaTime);

                if (mech.isReturning && Vector2.Distance(mech.battlefieldPos, basePos) < 15f)
                {
                    mech.SetDeployed(false, hangar);
                    mech.isReturning = false;
                    mech.SyncHpFromParts();
                    hangar.UpdatePodiumDisplay();
                    game?.PlaySfx(Sfx.Bolt);
                    LastBattleLog = $"{mech.mechName} в ангаре.";
                    OnRadarChanged?.Invoke();
                    continue;
                }

                if (enemy != null)
                    Engage(mech, enemy);
            }
        }

        private void Engage(MechUnit mech, EnemyDot enemy)
        {
            var right = mech.GetPartBySlot(PartSlot.RightArm);
            bool isStockWeapon = mech.equippedRightWeaponId == Armory.ArmoryCatalog.DefaultWeaponId;
            bool isWeakHit = right?.Data != null && right.Data.attackType == enemy.weakAgainst;
            float baseTypeMult = isWeakHit ? 1.80f : (isStockWeapon && enemy.maxHp > 200f ? 0.72f : 0.90f);
            float armorPierceBonus = isStockWeapon ? 1.0f : 1.18f;
            float atkMult = baseTypeMult * armorPierceBonus;

            var left = mech.GetPartBySlot(PartSlot.LeftArm);
            float defMult = (left?.Data != null && left.Data.defenseType == enemy.attackType) ? 0.52f : 1f;

            enemy.hp -= mech.attackPower * atkMult * Time.deltaTime;
            mech.ApplyDamage(enemy.attackPower * 0.45f * defMult * Time.deltaTime);

            if (mech.currentHp <= 6f && !mech.isReturning)
            {
                RecallMech(mech.id);
                LastBattleLog = $"{mech.mechName}: критический урон, отход.";
                game?.PlaySfx(Sfx.Alarm);
            }
        }

        public bool DeployMech(int mechId, Vector2 destination)
        {
            var mech = hangar?.GetMechById(mechId);
            if (mech == null || !mech.CanDeploy()) return false;
            if (workbench != null && workbench.CurrentPart != null && mech.parts.Contains(workbench.CurrentPart))
                return false;

            mech.SyncHpFromParts();
            mech.isReturning = false;
            mech.SetDeployed(true, hangar, basePos);
            mech.targetPos = destination;
            SelectedMechId = mechId;
            IsDeployMode = false;
            game?.PlaySfx(Sfx.Deploy);
            LastBattleLog = $"{mech.mechName} высажен.";
            OnRadarChanged?.Invoke();
            return true;
        }

        public void RecallMech(int mechId)
        {
            var mech = hangar?.GetMechById(mechId);
            if (mech == null || !mech.isDeployed || mech.isReturning) return;

            mech.isReturning = true;
            mech.targetPos = basePos;
            game?.PlaySfx(Sfx.Recall);
            LastBattleLog = $"{mech.mechName} отходит на базу.";
            OnRadarChanged?.Invoke();
        }

        private void StepJaegerAlly()
        {
            if (JaegerAlly.isShieldActive)
            {
                JaegerAlly.currentEnergy = Mathf.Max(0f, JaegerAlly.currentEnergy - 5.5f * Time.deltaTime);
                if (JaegerAlly.currentEnergy <= 0f)
                    JaegerAlly.isShieldActive = false;
            }
            else
            {
                JaegerAlly.currentEnergy = Mathf.Min(JaegerAlly.maxEnergy, JaegerAlly.currentEnergy + 4.5f * Time.deltaTime);
            }

            EnemyDot enemy = GetClosestEnemy(JaegerAlly.battlefieldPos, combatEngageRange + 25f);
            bool holdToFight = enemy != null
                && Vector2.Distance(JaegerAlly.battlefieldPos, enemy.position) <= holdToFightRange
                && Vector2.Distance(JaegerAlly.targetPos, enemy.position) <= 220f;

            if (!holdToFight && Vector2.Distance(JaegerAlly.battlefieldPos, JaegerAlly.targetPos) > 4f)
                JaegerAlly.battlefieldPos = Vector2.MoveTowards(JaegerAlly.battlefieldPos, JaegerAlly.targetPos, JaegerAlly.moveSpeed * Time.deltaTime);

            if (enemy != null)
            {
                int alliesNear = CountSupportingMechs(JaegerAlly.battlefieldPos, 220f);
                float dmgMult = 1f + alliesNear * 0.25f;
                float defMult = Mathf.Max(0.45f, 1f - alliesNear * 0.15f) * (JaegerAlly.isShieldActive ? 0.35f : 1f);

                enemy.hp -= JaegerAlly.attackPower * dmgMult * Time.deltaTime;
                JaegerAlly.currentHp = Mathf.Max(0f, JaegerAlly.currentHp - enemy.attackPower * 0.60f * defMult * Time.deltaTime);

                if (JaegerAlly.currentHp <= 0f)
                {
                    JaegerAlly.isDeployed = false;
                    game?.PlaySfx(Sfx.Alarm);
                    game?.TriggerDefeat("Егерь уничтожен в бою с Кайдзю.");
                }
            }
        }

        private int CountSupportingMechs(Vector2 center, float radius)
        {
            if (hangar == null) return 0;
            int count = 0;
            foreach (var m in hangar.Mechs)
            {
                if (m != null && m.isDeployed && Vector2.Distance(center, m.battlefieldPos) <= radius)
                    count++;
            }
            return count;
        }

        private MechUnit ResolveMechUnit(int mechId)
        {
            if (mechId == JaegerUnitId) return JaegerAlly;
            return hangar?.GetMechById(mechId);
        }

        public void ToggleMechShield(int mechId)
        {
            var mech = ResolveMechUnit(mechId);
            if (mech == null || !mech.isDeployed) return;

            mech.ToggleShield();
            game?.PlaySfx(Sfx.Shield);
            LastBattleLog = mech.isShieldActive ? $"{mech.mechName}: щит включен." : $"{mech.mechName}: щит выключен.";
            OnRadarChanged?.Invoke();
        }

        public void OrderMechMove(int mechId, Vector2 radarPos)
        {
            var mech = ResolveMechUnit(mechId);
            if (mech == null || !mech.isDeployed) return;

            mech.isReturning = false;
            mech.targetPos = radarPos;
            game?.PlaySfx(Sfx.Click);
            LastBattleLog = mech.id == JaegerUnitId
                ? "Егерь выдвигается на новую позицию."
                : $"{mech.mechName} меняет позицию.";
            OnRadarChanged?.Invoke();
        }

        public EnemyDot GetClosestEnemy(Vector2 pos, float maxRange)
        {
            EnemyDot best = null;
            float minDist = maxRange;
            foreach (var e in Enemies)
            {
                float d = Vector2.Distance(pos, e.position);
                if (d < minDist) { minDist = d; best = e; }
            }
            return best;
        }

        public MechUnit GetClosestMech(Vector2 pos, float maxRange)
        {
            MechUnit best = null;
            float minDist = maxRange;
            if (JaegerAlly != null && JaegerAlly.isDeployed)
            {
                float d = Vector2.Distance(pos, JaegerAlly.battlefieldPos);
                if (d < minDist) { minDist = d; best = JaegerAlly; }
            }
            if (hangar == null) return best;
            foreach (var m in hangar.Mechs)
            {
                if (m == null || !m.isDeployed) continue;
                float d = Vector2.Distance(pos, m.battlefieldPos);
                if (d < minDist) { minDist = d; best = m; }
            }
            return best;
        }
    }
}
