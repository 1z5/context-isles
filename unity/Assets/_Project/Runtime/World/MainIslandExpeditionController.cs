using System;
using System.Collections.Generic;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// M2 v0.0.5 expedition director on MainIsland: manages CampCasual <-> Compute Tide transitions,
    /// wave & elite spawning, guaranteed 3-mod progression, permanent Bridge repair + Victory Monument,
    /// Camp Partner NPC banter, and atomic idempotent save.json persistence.
    /// </summary>
    public sealed class MainIslandExpeditionController : MonoBehaviour
    {
        [Header("Scene Wiring")]
        [SerializeField] private CombatEncounterController _encounter;
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private CombatHudController _combatHud;
        [SerializeField] private TimeScaleManager _timeScale;
        [SerializeField] private ThirdPersonMover _mover;
        [SerializeField] private SimpleOrbitCameraRig _cameraRig;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private Light _sunLight;
        [SerializeField] private BossHallucinationController _summitBoss;
        [SerializeField] private CampPartnerNpc _campPartnerNpc;
        [SerializeField] private IslandAtmosphereController _atmosphere;
        [SerializeField] private IslandAudioDirector _audioDirector;

        [Header("World Evolution Objects")]
        [SerializeField] private GameObject _brokenBridgeVisual;
        [SerializeField] private GameObject _repairedBridgeRoot;
        [SerializeField] private GameObject _victoryMonumentRoot;

        [Header("Interactables & Anchors")]
        [SerializeField] private IslandWorldInteractable _tideAnchor;
        [SerializeField] private IslandWorldInteractable _campNpcInteractable;
        [SerializeField] private IslandWorldInteractable _towerShrine;
        [SerializeField] private IslandWorldInteractable[] _shards = Array.Empty<IslandWorldInteractable>();
        [SerializeField] private Transform _campSpawnAnchor;
        [SerializeField] private Transform _meadowSpawnAnchor;
        [SerializeField] private Transform _ruinsSpawnAnchor;

        private readonly ExpeditionRunState _runState = new ExpeditionRunState();
        private readonly List<IslandEnemyAgent> _meadowEnemies = new List<IslandEnemyAgent>(6);
        private readonly List<IslandEnemyAgent> _ruinsEnemies = new List<IslandEnemyAgent>(6);
        private readonly List<IslandEnemyAgent> _allActiveEnemies = new List<IslandEnemyAgent>(12);
        private readonly List<PromptModDefinition> _pendingModChoices = new List<PromptModDefinition>(3);

        private SaveData _saveData = new SaveData();
        private string _saveFilePath;
        private bool _saveWriteProtected;
        private string _saveWarningBanner = string.Empty;
        private string _lastSaveError = string.Empty;
        private bool _hasUnsavedSettlement;
        private int _nextEnemyEntityId = 2000;
        private bool _bossEngaged;
        private bool _isSettlementOpen;
        private IslandWorldInteractable _nearbyInteractable;

        public ExpeditionRunState RunState => _runState;
        public SaveData SaveData => _saveData;
        public IReadOnlyList<PromptModDefinition> PendingModChoices => _pendingModChoices;
        public bool IsModDraftOpen => _pendingModChoices.Count > 0;
        public bool IsSettlementOpen => _isSettlementOpen;
        public IslandWorldInteractable NearbyInteractable => _nearbyInteractable;
        public IReadOnlyList<IslandEnemyAgent> ActiveEnemies => _allActiveEnemies;
        public bool BossEngaged => _bossEngaged;
        public bool IsBurstCinematicPlaying => _encounter != null && _encounter.BurstCinematic != null && _encounter.BurstCinematic.IsPlaying;
        public bool IsSaveWriteProtected => _saveWriteProtected;
        public string SaveWarningBanner => _saveWarningBanner;
        public string LastSaveError => _lastSaveError;
        public bool HasUnsavedSettlement => _hasUnsavedSettlement;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            CombatEncounterController encounter,
            CombatEventBus eventBus,
            CombatHudController combatHud,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            SimpleOrbitCameraRig cameraRig,
            Camera mainCamera,
            Light sunLight,
            BossHallucinationController summitBoss,
            CampPartnerNpc campPartnerNpc,
            GameObject brokenBridgeVisual,
            GameObject repairedBridgeRoot,
            GameObject victoryMonumentRoot,
            IslandWorldInteractable tideAnchor,
            IslandWorldInteractable campNpcInteractable,
            IslandWorldInteractable towerShrine,
            IslandWorldInteractable[] shards,
            Transform campSpawnAnchor,
            Transform meadowSpawnAnchor,
            Transform ruinsSpawnAnchor,
            IslandAtmosphereController atmosphere = null,
            IslandAudioDirector audioDirector = null)
        {
            _encounter = encounter;
            _eventBus = eventBus;
            _combatHud = combatHud;
            _timeScale = timeScale;
            _mover = mover;
            _cameraRig = cameraRig;
            _mainCamera = mainCamera;
            _sunLight = sunLight;
            _summitBoss = summitBoss;
            _campPartnerNpc = campPartnerNpc;
            _atmosphere = atmosphere;
            _audioDirector = audioDirector;
            _brokenBridgeVisual = brokenBridgeVisual;
            _repairedBridgeRoot = repairedBridgeRoot;
            _victoryMonumentRoot = victoryMonumentRoot;
            _tideAnchor = tideAnchor;
            _campNpcInteractable = campNpcInteractable;
            _towerShrine = towerShrine;
            _shards = shards ?? Array.Empty<IslandWorldInteractable>();
            _campSpawnAnchor = campSpawnAnchor;
            _meadowSpawnAnchor = meadowSpawnAnchor;
            _ruinsSpawnAnchor = ruinsSpawnAnchor;
        }
#endif

        public void OverrideSavePathForTest(string path)
        {
            _saveFilePath = path;
            LoadSaveFromDisk();
            ApplyPersistentWorldVisuals();
        }

        private void Awake()
        {
            _saveFilePath = Path.Combine(Application.persistentDataPath, "contextisles_save.json");
            LoadSaveFromDisk();
        }

        private void LoadSaveFromDisk()
        {
            SaveLoadResult result = SaveService.LoadDetailed(_saveFilePath);
            _saveData = result.Data;
            _saveWriteProtected = result.IsWriteProtected;
            _lastSaveError = string.Empty;
            _hasUnsavedSettlement = false;

            if (result.Status == SaveLoadStatus.UnsupportedFutureVersion)
            {
                _saveWarningBanner = $"检测到更高版本存档 (v{result.FoundSchemaVersion})，已开启写保护避免覆盖原档";
            }
            else if (result.Status == SaveLoadStatus.CorruptedJson)
            {
                _saveWarningBanner = "检测到损坏存档文件，已保留原文件并开启写保护";
            }
            else
            {
                _saveWarningBanner = string.Empty;
            }
        }

        private bool TryPersistSave(out string error)
        {
            if (_saveWriteProtected)
            {
                error = string.IsNullOrEmpty(_saveWarningBanner) ? "存档当前处于写保护状态" : _saveWarningBanner;
                return false;
            }

            try
            {
                SaveService.SaveAtomic(_saveFilePath, _saveData);
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool RetrySaveSettlement()
        {
            if (TryPersistSave(out string err))
            {
                _lastSaveError = string.Empty;
                _hasUnsavedSettlement = false;
                PublishBanner("存档重试保存成功！");
                return true;
            }

            _lastSaveError = err;
            _hasUnsavedSettlement = true;
            PublishBanner($"存档保存仍失败：{err}");
            return false;
        }

        public bool BackupAndResetCorruptSave()
        {
            try
            {
                SaveService.BackupFile(_saveFilePath);
                _saveWriteProtected = false;
                _saveWarningBanner = string.Empty;
                _lastSaveError = string.Empty;
                _hasUnsavedSettlement = false;
                if (!TryPersistSave(out string err))
                {
                    _lastSaveError = err;
                    return false;
                }

                ApplyPersistentWorldVisuals();
                PublishBanner("已备份原存档并重置为新档");
                return true;
            }
            catch (Exception ex)
            {
                _lastSaveError = ex.Message;
                return false;
            }
        }

        private void OnEnable()
        {
            if (_encounter != null)
            {
                _encounter.DamageDealt += HandleDamageDealt;
                _encounter.GoldenHandoffRecorded += HandleGoldenHandoff;
                _encounter.PerfectDodgeRecorded += HandlePerfectDodge;
                _encounter.PlayerDownedEvent += HandlePlayerDowned;
            }

            if (_summitBoss != null) _summitBoss.BossDefeated += HandleSummitBossDefeated;
        }

        private void Start()
        {
            if (_encounter != null)
            {
                _encounter.BindPromptMods(_runState.Mods);
                _encounter.SetAutoReviveOnZeroHp(false);
            }

            EnterCampMode(publishReturnBanter: false);
        }

        private void OnDisable()
        {
            if (_encounter != null)
            {
                _encounter.DamageDealt -= HandleDamageDealt;
                _encounter.GoldenHandoffRecorded -= HandleGoldenHandoff;
                _encounter.PerfectDodgeRecorded -= HandlePerfectDodge;
                _encounter.PlayerDownedEvent -= HandlePlayerDowned;
            }

            if (_summitBoss != null) _summitBoss.BossDefeated -= HandleSummitBossDefeated;
        }

        public void StartComputeTide(string explicitExpeditionId = null)
        {
            if (_runState.Phase == ExpeditionPhase.TideActive) return;

            ClearSpawnedEnemies();
            _pendingModChoices.Clear();
            _isSettlementOpen = false;
            _bossEngaged = false;

            _runState.StartExpedition(explicitExpeditionId);
            if (_encounter != null)
            {
                _encounter.BindPromptMods(_runState.Mods);
                _encounter.SoftResetCombatState();
                _encounter.SetInputPausedForUi(false);
            }

            if (_campPartnerNpc != null) _campPartnerNpc.SetCampModeVisible(false);
            if (_campNpcInteractable != null) _campNpcInteractable.IsAvailable = false;
            if (_tideAnchor != null) _tideAnchor.SetPromptLabel("[F] 提前撤离潮汐（不保留未结算结晶）");
            if (_towerShrine != null)
            {
                _towerShrine.gameObject.SetActive(true);
                _towerShrine.IsAvailable = true;
            }

            SpawnNodeEnemies();
            if (_summitBoss != null)
            {
                _summitBoss.gameObject.SetActive(true);
                _summitBoss.ResetEncounter();
                _summitBoss.SetSleeping(true);
                _summitBoss.PauseAiForTest(true);
                _summitBoss.SetUiPaused(false);
                if (_encounter != null) _encounter.Targets.Register(_summitBoss);
            }

            ApplyAtmosphere(isTide: true);
            if (_combatHud != null) _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: true);
            PublishBanner("算力潮汐已开启！清据点选 3 件插件，登上栈顶击败 OOM 构造体！");
        }

        public bool SelectPromptMod(int choiceIndex)
        {
            if (choiceIndex < 0 || choiceIndex >= _pendingModChoices.Count) return false;
            PromptModDefinition picked = _pendingModChoices[choiceIndex];
            _runState.Mods.AddMod(picked.Id);
            _pendingModChoices.Clear();
            ResumeFromModal();
            if (_audioDirector != null) _audioDirector.PlayModPick();
            PublishBanner($"已装配插件【{picked.DisplayName}】({picked.ArchetypeLabel})！");
            return true;
        }

        public void ConfirmSettlementAndReturnToCamp()
        {
            if (!_isSettlementOpen) return;
            _isSettlementOpen = false;
            EnterCampMode(publishReturnBanter: true);
        }

        public void TriggerInteractable(IslandWorldInteractable target)
        {
            if (target == null || !target.IsAvailable) return;
            switch (target.Kind)
            {
                case WorldInteractableKind.TideAnchor:
                    if (_runState.Phase == ExpeditionPhase.CampCasual) StartComputeTide();
                    else if (_runState.Phase == ExpeditionPhase.TideActive) FinishExpedition(ExpeditionOutcome.Abandoned);
                    break;
                case WorldInteractableKind.CampPartnerNpc:
                    TriggerCampPartnerChat();
                    break;
                case WorldInteractableKind.TowerModShrine:
                    if (_runState.Phase == ExpeditionPhase.TideActive && _runState.RecordNodeCleared(ExpeditionNodeIds.TowerShrine, 20))
                    {
                        target.IsAvailable = false;
                        target.gameObject.SetActive(false);
                        OpenModDraft("塔前补给终端 · 保底插件三选一");
                    }
                    break;
                case WorldInteractableKind.ComputeShard:
                    if (SaveService.TryCollectShard(_saveData, target.InteractableId))
                    {
                        target.IsAvailable = false;
                        target.gameObject.SetActive(false);
                        if (_audioDirector != null) _audioDirector.PlayShardCollect();
                        CombatVfxPrimitives.SpawnExpandingRing(target.transform.position, new Color(0.25f, 0.90f, 1.0f, 1f), 0.4f, 4.0f, 0.35f);
                        if (TryPersistSave(out string err))
                        {
                            PublishBanner($"收集隐藏算力碎片！永久 +{SaveService.ShardCrystalReward} 结晶（总计 {_saveData.TotalCrystals}）");
                        }
                        else
                        {
                            PublishBanner($"已拾取碎片（+{SaveService.ShardCrystalReward}），暂未写入磁盘：{err}");
                        }
                    }
                    break;
            }
        }

        public string GetCurrentObjectiveText(out Vector3 targetPos)
        {
            targetPos = _tideAnchor != null ? _tideAnchor.transform.position : Vector3.zero;
            if (_runState.Phase == ExpeditionPhase.CampCasual)
            {
                return _saveData.BridgeRepaired
                    ? "断桥捷径已就绪！按 [F] 摸潮汐锚点再开一局，或和队友聊天"
                    : "按 [F] 与身旁 AI 娘聊天，或前往发光潮汐锚点开启出征";
            }

            if (_runState.Phase == ExpeditionPhase.Settled) return "出征已结算，返回营地查看世界变化";

            // Second-run shortcut guidance once the hard-light bridge is repaired.
            if (_saveData.BridgeRepaired)
            {
                if (_runState.IsNodeCleared(ExpeditionNodeIds.TowerShrine))
                {
                    targetPos = _summitBoss != null ? _summitBoss.transform.position : new Vector3(0f, 20f, 46f);
                    return "已领塔前补给！直上栈顶挑战《OOM 构造体》，或折返清据点补齐剩余插件";
                }

                if (!_runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack) && !_runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite))
                {
                    targetPos = _towerShrine != null ? _towerShrine.transform.position : new Vector3(0f, 9f, 22f);
                    return "双路线可选：过断桥直奔塔前补给速通 Boss（少 2 插件），或先下草原/废墟凑齐 3 插件";
                }
            }

            if (!_runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack))
            {
                targetPos = _meadowSpawnAnchor != null ? _meadowSpawnAnchor.position : new Vector3(0f, 0f, -4f);
                return $"据点 1/3：清理低语草原「404 史莱姆群」（剩余 {CountAlive(_meadowEnemies)}）";
            }

            if (!_runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite))
            {
                targetPos = _ruinsSpawnAnchor != null ? _ruinsSpawnAnchor.position : new Vector3(-22f, 6f, 18f);
                return $"据点 2/3：击败废墟精英修桥（剩余 {CountAlive(_ruinsEnemies)}）";
            }

            if (!_runState.IsNodeCleared(ExpeditionNodeIds.TowerShrine) && _towerShrine != null && _towerShrine.IsAvailable)
            {
                targetPos = _towerShrine.transform.position;
                return "据点 3/3：前往塔前补给终端按 [F] 领取第 3 件插件";
            }

            targetPos = _summitBoss != null ? _summitBoss.transform.position : new Vector3(0f, 20f, 46f);
            return "最终目标：登上栈顶祭坛，迎战《OOM 构造体》！";
        }

        private void Update()
        {
            if (_runState.Phase == ExpeditionPhase.TideActive && !IsModDraftOpen && !_isSettlementOpen)
            {
                _runState.AdvanceTime(Time.deltaTime);
                CheckBossSummitEngagement();
            }

            HandleModalHotkeys();
            if (!IsModDraftOpen && !_isSettlementOpen)
            {
                UpdateNearbyInteractable();
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.fKey.wasPressedThisFrame && _nearbyInteractable != null)
                {
                    TriggerInteractable(_nearbyInteractable);
                }
            }
        }

        private void HandleModalHotkeys()
        {
            if (IsBurstCinematicPlaying) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (IsModDraftOpen)
            {
                if (kb.digit1Key.wasPressedThisFrame) SelectPromptMod(0);
                else if (kb.digit2Key.wasPressedThisFrame) SelectPromptMod(1);
                else if (kb.digit3Key.wasPressedThisFrame) SelectPromptMod(2);
            }
            else if (_isSettlementOpen)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame)
                {
                    ConfirmSettlementAndReturnToCamp();
                }
            }
        }

        private void CheckBossSummitEngagement()
        {
            if (_bossEngaged || _summitBoss == null || !_summitBoss.IsAlive || _mover == null) return;
            float dist = CombatTargetRegistry.FlatDistance(_mover.transform.position, _summitBoss.transform.position);
            if (dist <= 22f && Mathf.Abs(_mover.transform.position.y - _summitBoss.transform.position.y) < 6f)
            {
                _bossEngaged = true;
                _summitBoss.SetSleeping(false);
                _summitBoss.PauseAiForTest(false);
                if (_combatHud != null) _combatHud.ConfigureVisibility(bossBarVisible: true, showF8Badge: true, compactModeForIsland: true, combatClusterVisible: true);
                PublishBanner("进入栈顶决战祭坛！死循环哨卫 · OOM 构造体 苏醒！");
            }
        }

        private void EnterCampMode(bool publishReturnBanter)
        {
            ClearSpawnedEnemies();
            _pendingModChoices.Clear();
            _bossEngaged = false;
            _runState.ReturnToCamp();

            if (_encounter != null)
            {
                _encounter.SoftResetCombatState();
                _encounter.SetInputPausedForUi(false);
            }

            if (_summitBoss != null)
            {
                _summitBoss.SetSleeping(true);
                _summitBoss.SetUiPaused(false);
                _summitBoss.PauseAiForTest(true);
                _summitBoss.gameObject.SetActive(false);
            }

            if (_mover != null && _campSpawnAnchor != null)
            {
                _mover.SetSpawnPoint(_campSpawnAnchor.position, _campSpawnAnchor.rotation);
                _mover.ResetToSpawn();
            }

            if (_campPartnerNpc != null) _campPartnerNpc.SetCampModeVisible(true);
            if (_campNpcInteractable != null) _campNpcInteractable.IsAvailable = true;
            if (_tideAnchor != null) _tideAnchor.SetPromptLabel("[F] 开启算力潮汐出征");
            if (_towerShrine != null) _towerShrine.gameObject.SetActive(false);

            ApplyPersistentWorldVisuals();
            ApplyAtmosphere(isTide: false);
            if (_combatHud != null) _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: false);
            if (_cameraRig != null && !Application.isBatchMode) _cameraRig.LockCursor();

            if (publishReturnBanter) TriggerCampPartnerChat();
            else PublishBanner("欢迎来到算力群岛营地！按 [F] 摸潮汐锚点开启肉鸽出征，或用 Space 滑翔探索");
        }

        private void TriggerCampPartnerChat()
        {
            if (_encounter == null) return;
            string partnerId = _campPartnerNpc != null ? _campPartnerNpc.CurrentPartnerId : CharacterIds.Claude;
            if (string.Equals(_saveData.LastOutcome, nameof(ExpeditionOutcome.Victory), StringComparison.Ordinal))
            {
                _encounter.TryPublishDialogue(DialogueTrigger.CampReturnVictory, _saveData.LastCrystalsAwarded, partnerId);
            }
            else if (string.Equals(_saveData.LastOutcome, nameof(ExpeditionOutcome.Defeat), StringComparison.Ordinal))
            {
                _encounter.TryPublishDialogue(DialogueTrigger.CampReturnDefeat, _saveData.LastCrystalsAwarded, partnerId);
            }
            else
            {
                _encounter.TryPublishDialogue(DialogueTrigger.CampIdleChat, 0, partnerId);
            }
        }

        private void SpawnNodeEnemies()
        {
            Vector3 meadow = _meadowSpawnAnchor != null ? _meadowSpawnAnchor.position : new Vector3(0f, 0f, -4f);
            Vector3[] slimeOffsets = { new Vector3(-3f, 0f, -2f), new Vector3(3f, 0f, -2f), new Vector3(-2.5f, 0f, 3f), new Vector3(2.5f, 0f, 3f) };
            for (int i = 0; i < slimeOffsets.Length; i++)
            {
                IslandEnemyAgent slime = SpawnEnemy(IslandEnemyKind.Slime404, meadow + slimeOffsets[i]);
                _meadowEnemies.Add(slime);
            }

            Vector3 ruins = _ruinsSpawnAnchor != null ? _ruinsSpawnAnchor.position : new Vector3(-22f, 6f, 18f);
            _ruinsEnemies.Add(SpawnEnemy(IslandEnemyKind.RuinElite, ruins));
            _ruinsEnemies.Add(SpawnEnemy(IslandEnemyKind.DriftDrone, ruins + new Vector3(-4.5f, 0f, -3.5f)));
            _ruinsEnemies.Add(SpawnEnemy(IslandEnemyKind.DriftDrone, ruins + new Vector3(4.5f, 0f, -3.5f)));
        }

        private IslandEnemyAgent SpawnEnemy(IslandEnemyKind kind, Vector3 pos)
        {
            IslandEnemyAgent agent = IslandEnemyAgent.Spawn(++_nextEnemyEntityId, kind, pos, _encounter, _mover != null ? _mover.transform : null);
            agent.Defeated += HandleEnemyDefeated;
            agent.ElitePhase2Triggered += HandleElitePhase2Triggered;
            _allActiveEnemies.Add(agent);
            if (_encounter != null) _encounter.Targets.Register(agent);
            return agent;
        }

        private void HandleElitePhase2Triggered(IslandEnemyAgent elite)
        {
            PublishBanner("★ 废墟精英金光蓄力！按 [E] 铺水核 → [R] 接力打断触发过载破防！");
        }

        private void HandleEnemyDefeated(IslandEnemyAgent enemy)
        {
            if (_runState.Phase != ExpeditionPhase.TideActive) return;

            if (!_runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack) && CountAlive(_meadowEnemies) == 0)
            {
                if (_runState.RecordNodeCleared(ExpeditionNodeIds.MeadowPack, 30))
                {
                    OpenModDraft("草原据点已清空 (+30 结晶) · 选择第 1 件提示词插件");
                }
            }
            else if (!_runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite) && CountAlive(_ruinsEnemies) == 0)
            {
                if (_runState.RecordNodeCleared(ExpeditionNodeIds.RuinsElite, 50))
                {
                    _saveData.BridgeRepaired = true;
                    TryPersistSave(out _);
                    ApplyPersistentWorldVisuals();
                    if (_audioDirector != null) _audioDirector.PlayBridgeRepaired();
                    if (_repairedBridgeRoot != null)
                    {
                        CombatVfxPrimitives.SpawnExpandingRing(_repairedBridgeRoot.transform.position + Vector3.up, new Color(0.24f, 0.90f, 1.0f, 1f), 1.0f, 12.0f, 0.6f);
                    }

                    OpenModDraft("废墟精英已击败 (+50 结晶 · 断桥已永久修复！) · 选择第 2 件插件");
                }
            }
        }

        private void OpenModDraft(string banner)
        {
            _pendingModChoices.Clear();
            List<PromptModDefinition> drafted = _runState.Mods.DraftChoices(3);
            if (drafted.Count == 0) return;

            _pendingModChoices.AddRange(drafted);
            if (_encounter != null) _encounter.SetInputPausedForUi(true);
            if (_cameraRig != null && !Application.isBatchMode) _cameraRig.UnlockCursor();
            PublishBanner(banner);
        }

        private void ResumeFromModal()
        {
            if (_encounter != null) _encounter.SetInputPausedForUi(false);
            if (_cameraRig != null && !Application.isBatchMode) _cameraRig.LockCursor();
        }

        private void FinishExpedition(ExpeditionOutcome outcome)
        {
            if (_runState.Phase != ExpeditionPhase.TideActive) return;

            ExpeditionSettlement settlement = _runState.CompleteRun(outcome);
            SaveService.TrySettleExpedition(_saveData, settlement);
            if (TryPersistSave(out string saveErr))
            {
                _lastSaveError = string.Empty;
                _hasUnsavedSettlement = false;
            }
            else
            {
                _lastSaveError = saveErr;
                _hasUnsavedSettlement = true;
            }

            ApplyPersistentWorldVisuals();

            _pendingModChoices.Clear();
            _isSettlementOpen = true;
            if (outcome == ExpeditionOutcome.Victory && _audioDirector != null) _audioDirector.PlayVictoryFanfare();
            if (_encounter != null) _encounter.SetInputPausedForUi(true);
            if (_cameraRig != null && !Application.isBatchMode) _cameraRig.UnlockCursor();
            if (_hasUnsavedSettlement)
            {
                PublishBanner($"⚠ 结算完成但存档写入失败：{saveErr}（可在结算界面点击重试）");
            }
        }

        private void ApplyPersistentWorldVisuals()
        {
            if (_brokenBridgeVisual != null) _brokenBridgeVisual.SetActive(!_saveData.BridgeRepaired);
            if (_repairedBridgeRoot != null) _repairedBridgeRoot.SetActive(_saveData.BridgeRepaired);
            if (_victoryMonumentRoot != null) _victoryMonumentRoot.SetActive(_saveData.BossMonumentUnlocked);

            for (int i = 0; i < _shards.Length; i++)
            {
                if (_shards[i] == null) continue;
                bool alreadyOwned = _saveData.CollectedShardIds != null && _saveData.CollectedShardIds.Contains(_shards[i].InteractableId);
                _shards[i].IsAvailable = !alreadyOwned;
                _shards[i].gameObject.SetActive(!alreadyOwned);
            }
        }

        private void ApplyAtmosphere(bool isTide)
        {
            if (_audioDirector != null) _audioDirector.SetTideMode(isTide);
            if (_atmosphere != null)
            {
                _atmosphere.SetTideMode(isTide);
                return;
            }

            if (_mainCamera != null)
            {
                _mainCamera.backgroundColor = isTide ? new Color(0.11f, 0.16f, 0.32f, 1f) : new Color(0.46f, 0.72f, 0.96f, 1f);
            }

            if (_sunLight != null)
            {
                _sunLight.color = isTide ? new Color(0.76f, 0.84f, 1.0f) : new Color(1.0f, 0.96f, 0.90f);
                _sunLight.intensity = isTide ? 0.95f : 1.25f;
            }
        }

        private void UpdateNearbyInteractable()
        {
            _nearbyInteractable = null;
            if (_mover == null) return;
            Vector3 p = _mover.transform.position;

            if (_tideAnchor != null && _tideAnchor.IsPlayerInRange(p)) { _nearbyInteractable = _tideAnchor; return; }
            if (_campNpcInteractable != null && _campNpcInteractable.IsPlayerInRange(p)) { _nearbyInteractable = _campNpcInteractable; return; }
            if (_towerShrine != null && _towerShrine.IsPlayerInRange(p)) { _nearbyInteractable = _towerShrine; return; }
            for (int i = 0; i < _shards.Length; i++)
            {
                if (_shards[i] != null && _shards[i].IsPlayerInRange(p)) { _nearbyInteractable = _shards[i]; return; }
            }
        }

        private void ClearSpawnedEnemies()
        {
            for (int i = 0; i < _allActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _allActiveEnemies[i];
                if (e != null)
                {
                    e.Defeated -= HandleEnemyDefeated;
                    e.ElitePhase2Triggered -= HandleElitePhase2Triggered;
                    if (_encounter != null) _encounter.Targets.Unregister(e);
                    Destroy(e.gameObject);
                }
            }

            _allActiveEnemies.Clear();
            _meadowEnemies.Clear();
            _ruinsEnemies.Clear();
        }

        private static int CountAlive(List<IslandEnemyAgent> list)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].IsAlive) n++;
            return n;
        }

        private void HandleDamageDealt(int dmg) => _runState.RecordDamage(dmg);
        private void HandleGoldenHandoff() => _runState.RecordGoldenHandoff();
        private void HandlePerfectDodge() => _runState.RecordPerfectDodge();
        private void HandlePlayerDowned() => FinishExpedition(ExpeditionOutcome.Defeat);

        private void HandleSummitBossDefeated()
        {
            if (_runState.Phase != ExpeditionPhase.TideActive) return;
            _runState.RecordNodeCleared(ExpeditionNodeIds.SummitBoss, 100);
            FinishExpedition(ExpeditionOutcome.Victory);
        }

        private void PublishBanner(string text)
        {
            if (_eventBus != null) _eventBus.PublishStatusBanner(text);
        }
    }
}
