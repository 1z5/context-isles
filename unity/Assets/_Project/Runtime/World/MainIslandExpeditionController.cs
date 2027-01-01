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
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.Photo;
using ContextIsles.Runtime.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// M2–M3.6 expedition orchestrator on MainIsland: coordinates CampCasual <-> Compute Tide transitions,
    /// wave & elite spawning, 3-choice Prompt Mod modals, Boss engagement, and interactables.
    /// Delegates persistence to MainIslandSaveCoordinator and world visuals/objectives to MainIslandWorldStatePresenter.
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
        [SerializeField] private CombatAudioCuePlayer _audioCues;
        [SerializeField] private DailyModeCoordinator _dailyCoordinator;
        [SerializeField] private PartyCharacterSwitcher _switcher;
        [SerializeField] private FreeObservePhotoController _photoController;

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
        private readonly MainIslandSaveCoordinator _save = new MainIslandSaveCoordinator();
        private readonly LocalPresetDialogueProvider _campDialogueProvider = new LocalPresetDialogueProvider();
        private readonly List<IslandEnemyAgent> _meadowEnemies = new List<IslandEnemyAgent>(6);
        private readonly List<IslandEnemyAgent> _ruinsEnemies = new List<IslandEnemyAgent>(6);
        private readonly List<IslandEnemyAgent> _allActiveEnemies = new List<IslandEnemyAgent>(12);
        private readonly List<PromptModDefinition> _pendingModChoices = new List<PromptModDefinition>(3);

        private int _nextEnemyEntityId = 2000;
        private int _runSkillCastCount;
        private bool _bossEngaged;
        private bool _isSettlementOpen;
        private bool _bridgeBanterPlayedThisRun;
        private IslandWorldInteractable _nearbyInteractable;

        private Func<ThirdPersonMover> _dailyActiveMoverProvider;
        private Func<string> _dailyActiveCharacterIdProvider;
        private Func<string> _dailyActivePartnerIdProvider;
        private Func<Transform> _dailyActivePartnerTransformProvider;
        private Func<IslandWorldInteractable> _dailyPartnerInteractableProvider;
        private Action<string, float> _dailyPartnerChatStartedHandler;
        private Func<string, DailyChatSituation> _dailyPartnerSituationProvider;
        private bool _hasEnteredCampOnce;

        public void BindDailyActorAccessors(
            Func<ThirdPersonMover> activeMoverProvider,
            Func<string> activePartnerIdProvider,
            Func<Transform> activePartnerTransformProvider,
            Func<IslandWorldInteractable> partnerInteractableProvider,
            Action<string, float> partnerChatStartedHandler,
            Func<string> activeCharacterIdProvider = null,
            Func<string, DailyChatSituation> partnerSituationProvider = null)
        {
            _dailyActiveMoverProvider = activeMoverProvider;
            _dailyActiveCharacterIdProvider = activeCharacterIdProvider;
            _dailyActivePartnerIdProvider = activePartnerIdProvider;
            _dailyActivePartnerTransformProvider = activePartnerTransformProvider;
            _dailyPartnerInteractableProvider = partnerInteractableProvider;
            _dailyPartnerChatStartedHandler = partnerChatStartedHandler;
            _dailyPartnerSituationProvider = partnerSituationProvider;
        }

        public bool IsDailyModeActive => _dailyCoordinator != null && _dailyCoordinator.IsDailyMode;
        public bool IsFreeObserveActive => _photoController != null && _photoController.IsActive;
        public bool IsPhotoHudHidden => _photoController != null && _photoController.IsActive && _photoController.IsHudHidden;
        public DailyModeCoordinator DailyCoordinator => _dailyCoordinator;
        public void SetFreeObservePhotoController(FreeObservePhotoController photo) => _photoController = photo;
        public ThirdPersonMover CombatMover => _mover;
        public PartyCharacterSwitcher CombatSwitcher => _switcher != null ? _switcher : (_mover != null ? _mover.GetComponent<PartyCharacterSwitcher>() : null);
        public ThirdPersonMover ActiveMover
        {
            get
            {
                if (IsDailyModeActive && _dailyActiveMoverProvider != null)
                {
                    ThirdPersonMover daily = _dailyActiveMoverProvider();
                    if (daily != null) return daily;
                }

                return _mover;
            }
        }
        public Transform ActivePlayerTransform => ActiveMover != null ? ActiveMover.transform : null;
        public string ActiveCharacterId
        {
            get
            {
                if (IsDailyModeActive && _dailyActiveCharacterIdProvider != null)
                {
                    string dailyId = _dailyActiveCharacterIdProvider();
                    if (!string.IsNullOrEmpty(dailyId)) return dailyId;
                }

                return _encounter != null ? _encounter.ActiveCharacterId : CharacterIds.DeepSeek;
            }
        }
        public Transform ActivePartnerTransform =>
            IsDailyModeActive && _dailyActivePartnerTransformProvider != null
                ? _dailyActivePartnerTransformProvider()
                : (_campPartnerNpc != null ? _campPartnerNpc.transform : null);
        public bool HasCustomDailyInteractPrompt { get; set; }
        public void SetDailyCoordinatorForTest(DailyModeCoordinator coordinator) => _dailyCoordinator = coordinator;
        public void SetCombatSwitcherForTest(PartyCharacterSwitcher switcher) => _switcher = switcher;

        public ExpeditionRunState RunState => _runState;
        public SaveData SaveData => _save.Data;
        public IReadOnlyList<PromptModDefinition> PendingModChoices => _pendingModChoices;
        public bool IsModDraftOpen => _pendingModChoices.Count > 0;
        public bool IsSettlementOpen => _isSettlementOpen;
        public IslandWorldInteractable NearbyInteractable => _nearbyInteractable;
        public IReadOnlyList<IslandEnemyAgent> ActiveEnemies => _allActiveEnemies;
        public bool BossEngaged => _bossEngaged;
        public bool IsBurstCinematicPlaying => _encounter != null && _encounter.BurstCinematic != null && _encounter.BurstCinematic.IsPlaying;
        public bool IsSaveWriteProtected => _save.IsWriteProtected;
        public string SaveWarningBanner => _save.WarningBanner;
        public string LastSaveError => _save.LastError;
        public bool HasUnsavedSettlement => _save.HasUnsavedSettlement;
        public bool HasPendingUnsavedProgress => _save.HasPendingUnsavedProgress;
        public bool CanRetrySave => _save.CanRetrySave;
        public CombatHudController CombatHud => _combatHud;
        public Vector3? RepairedBridgePosition => _repairedBridgeRoot != null ? _repairedBridgeRoot.transform.position : (Vector3?)null;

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
            _save.SetSavePathAndLoad(path);
            ApplyPersistentWorldVisuals();
        }

        public bool RetrySaveSettlement()
        {
            if (_save.RetryPersistSettlement(out string err))
            {
                PublishBanner("存档重试保存成功！");
                return true;
            }

            PublishBanner($"存档保存仍失败：{err}");
            return false;
        }

        public bool BackupAndResetCorruptSave()
        {
            if (!_save.BackupAndReset(out _)) return false;
            ApplyPersistentWorldVisuals();
            PublishBanner("已备份原存档并重置为新档");
            return true;
        }

        private void Awake()
        {
            _save.SetSavePathAndLoad(Path.Combine(Application.persistentDataPath, "contextisles_save.json"));
        }

        private void OnEnable()
        {
            if (_encounter != null)
            {
                _encounter.DamageDealt += HandleDamageDealt;
                _encounter.GoldenHandoffRecorded += HandleGoldenHandoff;
                _encounter.HandoffRecorded += HandleHandoffRecorded;
                _encounter.ModTriggered += HandleModTriggered;
                _encounter.PerfectDodgeRecorded += HandlePerfectDodge;
                _encounter.PlayerDownedEvent += HandlePlayerDowned;
            }

            if (_summitBoss != null) _summitBoss.BossDefeated += HandleSummitBossDefeated;
            if (_eventBus != null) _eventBus.SkillCastSucceeded += HandleSkillCastSucceeded;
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
                _encounter.HandoffRecorded -= HandleHandoffRecorded;
                _encounter.ModTriggered -= HandleModTriggered;
                _encounter.PerfectDodgeRecorded -= HandlePerfectDodge;
                _encounter.PlayerDownedEvent -= HandlePlayerDowned;
            }

            if (_summitBoss != null) _summitBoss.BossDefeated -= HandleSummitBossDefeated;
            if (_eventBus != null) _eventBus.SkillCastSucceeded -= HandleSkillCastSucceeded;
        }

        public void StartComputeTide(string explicitExpeditionId = null)
        {
            if (_runState.Phase == ExpeditionPhase.TideActive) return;
            if (_photoController != null && _photoController.IsActive) _photoController.Exit();

            ClearSpawnedEnemies();
            _pendingModChoices.Clear();
            _isSettlementOpen = false;
            _bossEngaged = false;
            _bridgeBanterPlayedThisRun = false;
            _runSkillCastCount = 0;

            _runState.StartExpedition(explicitExpeditionId);
            if (_encounter != null)
            {
                _encounter.BindPromptMods(_runState.Mods);
                _encounter.SoftResetCombatState();
                _encounter.SetInputPausedForUi(false);
            }

            if (_campPartnerNpc != null) _campPartnerNpc.SetCampModeVisible(false);
            if (_campNpcInteractable != null) _campNpcInteractable.IsAvailable = false;
            if (_dailyCoordinator != null)
            {
                _dailyCoordinator.PrepareTideTransition(out string activeId, out Vector3 activePos, out Quaternion activeRot);
                if (_mover != null)
                {
                    _mover.gameObject.SetActive(true);
                    PartyCharacterSwitcher sw = CombatSwitcher;
                    if (sw != null && !string.IsNullOrEmpty(activeId))
                    {
                        int targetIdx = string.Equals(activeId, CharacterIds.Claude, StringComparison.Ordinal) ? 1 : 0;
                        sw.SwitchToIndex(targetIdx);
                    }

                    Vector3 faceDir = activeRot * Vector3.forward;
                    _mover.SetSpawnPoint(activePos, activeRot);
                    _mover.TeleportTo(activePos, faceDir.sqrMagnitude > 0.001f ? faceDir : Vector3.forward);
                    _mover.SetUiInputPaused(false);
                    _mover.SetAttackMovementPaused(false);
                    if (_cameraRig != null) _cameraRig.SetTargetImmediate(_mover.transform);
                }

                if (_encounter != null) _encounter.SetCombatInputEnabled(true);
            }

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

            ApplyPersistentWorldVisuals();
            ApplyAtmosphere(isTide: true);
            if (_combatHud != null) _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: true);
            ResolveAudioCuePlayer()?.PlayTideLaunchCue();
            PublishBanner("算力潮汐已开启！清据点选 3 件插件，登上栈顶击败 OOM 构造体！");
        }

        public bool SelectPromptMod(int choiceIndex)
        {
            if (choiceIndex < 0 || choiceIndex >= _pendingModChoices.Count) return false;
            PromptModDefinition picked = _pendingModChoices[choiceIndex];
            _runState.Mods.AddMod(picked.Id);
            _pendingModChoices.Clear();
            ResumeFromModal();
            CombatAudioCuePlayer cues = ResolveAudioCuePlayer();
            if (cues != null) cues.PlayModSelectCue();
            else if (_audioDirector != null) _audioDirector.PlayModPick();
            PublishBanner($"已装配插件【{picked.DisplayName}】({picked.ArchetypeLabel})！");
            return true;
        }

        public void ConfirmSettlementAndReturnToCamp()
        {
            if (!_isSettlementOpen) return;
            _isSettlementOpen = false;
            bool fHeld = Keyboard.current != null && Keyboard.current.fKey.isPressed;
            if (_dailyCoordinator != null) _dailyCoordinator.MarkModalDismissedThisFrame(fHeld);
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
                    TriggerManualCampPartnerChat();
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
                    if (_runState.Phase != ExpeditionPhase.TideActive) return;
                    if (SaveService.TryCollectShard(_save.Data, target.InteractableId))
                    {
                        target.IsAvailable = false;
                        target.gameObject.SetActive(false);
                        if (_audioDirector != null) _audioDirector.PlayShardCollect();
                        CombatVfxPrimitives.SpawnExpandingRing(target.transform.position, new Color(0.25f, 0.90f, 1.0f, 1f), 0.4f, 4.0f, 0.35f);
                        if (_save.TryPersistWorldChange(out string err))
                        {
                            PublishBanner($"收集隐藏算力碎片！永久 +{SaveService.ShardCrystalReward} 结晶（总计 {_save.Data.TotalCrystals}）");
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
            => MainIslandWorldStatePresenter.BuildObjectiveText(
                _runState, _save.Data, _tideAnchor, _towerShrine, _summitBoss,
                _meadowSpawnAnchor, _ruinsSpawnAnchor, _meadowEnemies, _ruinsEnemies, out targetPos);

        private void Update()
        {
            if (_runState.Phase == ExpeditionPhase.TideActive && !IsModDraftOpen && !_isSettlementOpen)
            {
                _runState.AdvanceTime(Time.deltaTime);
                CheckBossSummitEngagement();
                CheckRepairedBridgeBanter();
            }

            bool modalWasOpen = IsModDraftOpen || _isSettlementOpen;
            if (modalWasOpen)
            {
                HandleModalHotkeys();
                return;
            }

            if (IsFreeObserveActive)
            {
                _nearbyInteractable = null;
                return;
            }

            UpdateNearbyInteractable();
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                bool interactAllowed = _dailyCoordinator == null || _dailyCoordinator.ConsumeWorldInteractAllowed(kb.fKey.isPressed);
                if (interactAllowed && kb.fKey.wasPressedThisFrame && _nearbyInteractable != null)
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
            _runSkillCastCount = 0;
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

            if (_dailyCoordinator != null)
            {
                if (_encounter != null) _encounter.SetCombatInputEnabled(false);
                if (_mover != null) _mover.gameObject.SetActive(false);
                if (_hasEnteredCampOnce) _dailyCoordinator.RestoreAfterTideReturn();
                else _dailyCoordinator.EnterDailyMode();
                _hasEnteredCampOnce = true;

                if (_tideAnchor != null) _tideAnchor.SetPromptLabel("[F] 开启算力潮汐冒险（可选）");
                if (_towerShrine != null) _towerShrine.gameObject.SetActive(false);

                ApplyPersistentWorldVisuals();
                ApplyAtmosphere(isTide: false);
                if (_combatHud != null)
                {
                    _combatHud.ClearBannerAndDialogue();
                    _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: false);
                }
                if (_cameraRig != null && !Application.isBatchMode) _cameraRig.LockCursor();
                return;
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

            if (publishReturnBanter) PublishAutoCampReturnFeedback();
            else PublishBanner("欢迎来到算力群岛营地！按 [F] 摸潮汐锚点开启肉鸽出征，或用 Space 滑翔探索");
        }

        private void CheckRepairedBridgeBanter()
        {
            if (_bridgeBanterPlayedThisRun || !_save.Data.BridgeRepaired || _save.Data.TotalExpeditions <= 0) return;
            if (_mover == null || _encounter == null || _repairedBridgeRoot == null || !_repairedBridgeRoot.activeSelf) return;

            Vector3 bridgePos = _repairedBridgeRoot.transform.position;
            if (CombatTargetRegistry.FlatDistance(_mover.transform.position, bridgePos) <= 6.5f
                && Mathf.Abs(_mover.transform.position.y - bridgePos.y) <= 2.8f)
            {
                _bridgeBanterPlayedThisRun = true;
                DialogueContext ctx = BuildSavedRunDialogueContext(_encounter.ActiveCharacterId);
                _encounter.TryPublishDialogue(DialogueTrigger.BridgeShortcutBanter, ctx);
            }
        }

        private void TriggerManualCampPartnerChat()
        {
            if (_eventBus == null) return;
            string partnerId = (IsDailyModeActive && _dailyActivePartnerIdProvider != null)
                ? _dailyActivePartnerIdProvider()
                : (_campPartnerNpc != null ? _campPartnerNpc.CurrentPartnerId : CharacterIds.Claude);
            if (string.IsNullOrEmpty(partnerId)) partnerId = CharacterIds.Claude;
            DialogueContext ctx = BuildSavedRunDialogueContext(partnerId);
            ctx.DailySituation = (IsDailyModeActive && _dailyPartnerSituationProvider != null)
                ? _dailyPartnerSituationProvider(partnerId)
                : DailyChatSituation.CampDefault;
            DialogueLine line = _campDialogueProvider.TryProduceLine(DialogueTrigger.CampIdleChat, ctx, Time.unscaledTimeAsDouble);
            if (line == null) return;
            _eventBus.PublishDialogueLine(line.WithExplicitCampChat(true));
            if (IsDailyModeActive) _dailyPartnerChatStartedHandler?.Invoke(partnerId, Mathf.Max(1.6f, line.DisplaySeconds));
            ResolveAudioCuePlayer()?.PlayCampChatCue();
        }

        private void PublishAutoCampReturnFeedback()
        {
            if (_eventBus == null) return;
            string partnerId = _campPartnerNpc != null ? _campPartnerNpc.CurrentPartnerId : CharacterIds.Claude;
            DialogueContext ctx = BuildSavedRunDialogueContext(partnerId);
            DialogueLine line;
            if (string.Equals(_save.Data.LastOutcome, nameof(ExpeditionOutcome.Victory), StringComparison.Ordinal))
            {
                line = _campDialogueProvider.TryProduceLine(DialogueTrigger.CampReturnVictory, ctx, Time.unscaledTimeAsDouble);
            }
            else if (string.Equals(_save.Data.LastOutcome, nameof(ExpeditionOutcome.Defeat), StringComparison.Ordinal))
            {
                line = _campDialogueProvider.TryProduceLine(DialogueTrigger.CampReturnDefeat, ctx, Time.unscaledTimeAsDouble);
            }
            else if (string.Equals(_save.Data.LastOutcome, nameof(ExpeditionOutcome.Abandoned), StringComparison.Ordinal))
            {
                bool isDeepSeek = string.Equals(partnerId, CharacterIds.DeepSeek, StringComparison.Ordinal);
                string speakerName = isDeepSeek ? "DeepSeek 蓝鲸娘" : "Claude 大小姐";
                string text = isDeepSeek
                    ? "先回营地喘口气吧，随时可以再出发~"
                    : "先回营地整顿一下吧，随时可以再出发。";
                line = new DialogueLine(partnerId, speakerName, text, 3.2f, CharacterEmotion.Relaxed, isExplicitCampChat: false);
            }
            else
            {
                return;
            }

            if (line != null) _eventBus.PublishDialogueLine(line.WithExplicitCampChat(false));
        }

        private DialogueContext BuildSavedRunDialogueContext(string speakerId)
        {
            PromptModDefinition topMod = !string.IsNullOrEmpty(_save.Data.LastTopModId)
                ? PromptModCatalog.GetById(_save.Data.LastTopModId)
                : null;
            return new DialogueContext
            {
                ActiveCharacterId = speakerId,
                ExecutorCharacterId = speakerId,
                MaxSingleHit = _save.Data.LastMaxSingleHit,
                GoldenHandoffCount = _save.Data.LastGoldenHandoffCount,
                GoldInterruptCount = _save.Data.LastGoldInterruptCount,
                TotalHandoffCount = _save.Data.LastTotalHandoffCount,
                CrystalsAwarded = _save.Data.LastCrystalsAwarded,
                ClearSeconds = _save.Data.LastClearSeconds,
                TopModName = topMod != null ? topMod.DisplayName : string.Empty,
                TopModTriggerCount = _save.Data.LastTopModTriggerCount,
                BridgeRepaired = _save.Data.BridgeRepaired,
                LastRunWasVictory = string.Equals(_save.Data.LastOutcome, nameof(ExpeditionOutcome.Victory), StringComparison.Ordinal),
                LastRunSkillCastCount = _save.Data.LastRunSkillCastCount
            };
        }

        private void SpawnNodeEnemies()
        {
            Vector3 meadow = _meadowSpawnAnchor != null ? _meadowSpawnAnchor.position : new Vector3(0f, 0f, -4f);
            Vector3[] slimeOffsets = { new Vector3(-3f, 0f, -2f), new Vector3(3f, 0f, -2f), new Vector3(-2.5f, 0f, 3f), new Vector3(2.5f, 0f, 3f) };
            for (int i = 0; i < slimeOffsets.Length; i++) _meadowEnemies.Add(SpawnEnemy(IslandEnemyKind.Slime404, meadow + slimeOffsets[i]));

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
            // ExpeditionHudOverlay renders the live CombatActionPromptResolver gold-charge callout bar at top-center;
            // omit a static one-shot status banner beneath it so keys never duplicate or go stale on character switch.
        }

        private void HandleEnemyDefeated(IslandEnemyAgent enemy)
        {
            if (_runState.Phase != ExpeditionPhase.TideActive) return;

            if (!_runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack) && MainIslandWorldStatePresenter.CountAlive(_meadowEnemies) == 0)
            {
                if (_runState.RecordNodeCleared(ExpeditionNodeIds.MeadowPack, 30))
                {
                    OpenModDraft("草原据点已清空 (+30 结晶) · 选择第 1 件提示词插件");
                }
            }
            else if (!_runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite) && MainIslandWorldStatePresenter.CountAlive(_ruinsEnemies) == 0)
            {
                if (_runState.RecordNodeCleared(ExpeditionNodeIds.RuinsElite, 50))
                {
                    _save.Data.BridgeRepaired = true;
                    bool bridgeSaved = _save.TryPersistWorldChange(out string bridgeSaveErr);
                    ApplyPersistentWorldVisuals();
                    if (_audioDirector != null) _audioDirector.PlayBridgeRepaired();
                    if (_repairedBridgeRoot != null)
                    {
                        CombatVfxPrimitives.SpawnExpandingRing(_repairedBridgeRoot.transform.position + Vector3.up, new Color(0.24f, 0.90f, 1.0f, 1f), 1.0f, 12.0f, 0.6f);
                    }

                    string bridgeStatus = bridgeSaved
                        ? "断桥已永久修复！"
                        : (_save.IsWriteProtected
                            ? "断桥本局已通，原档写保护未覆盖"
                            : $"断桥本局已通，但尚未写入磁盘（{bridgeSaveErr}）");
                    OpenModDraft($"废墟精英已击败 (+50 结晶 · {bridgeStatus}) · 选择第 2 件插件");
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
            bool savedOk = _save.TrySettleAndPersist(settlement, out string saveErr, _runSkillCastCount);
            ApplyPersistentWorldVisuals();

            _pendingModChoices.Clear();
            _isSettlementOpen = true;
            if (outcome == ExpeditionOutcome.Victory && _audioDirector != null) _audioDirector.PlayVictoryFanfare();
            if (_encounter != null) _encounter.SetInputPausedForUi(true);
            if (_cameraRig != null && !Application.isBatchMode) _cameraRig.UnlockCursor();
            if (!savedOk) PublishBanner($"[保存失败] 结算完成但存档写入失败：{saveErr}（可在结算界面点击重试）");
        }

        private void ApplyPersistentWorldVisuals()
            => MainIslandWorldStatePresenter.ApplyPersistentVisuals(
                _save.Data,
                _brokenBridgeVisual,
                _repairedBridgeRoot,
                _victoryMonumentRoot,
                _shards,
                allowShardsActive: _dailyCoordinator == null || _dailyCoordinator.AreShardsActive);

        private void ApplyAtmosphere(bool isTide)
            => MainIslandWorldStatePresenter.ApplyAtmosphere(isTide, _audioDirector, _atmosphere, _mainCamera, _sunLight);

        private void UpdateNearbyInteractable()
        {
            _nearbyInteractable = null;
            ThirdPersonMover activeMover = ActiveMover;
            if (activeMover == null) return;
            Vector3 p = activeMover.transform.position;

            // Blue TideAnchor ALWAYS has highest priority so a following partner never blocks Tide launch.
            if (_tideAnchor != null && _tideAnchor.IsPlayerInRange(p)) { _nearbyInteractable = _tideAnchor; return; }

            if (IsDailyModeActive)
            {
                if (_dailyPartnerInteractableProvider != null)
                {
                    IslandWorldInteractable partnerInteract = _dailyPartnerInteractableProvider();
                    if (partnerInteract != null && partnerInteract.IsPlayerInRange(p)) _nearbyInteractable = partnerInteract;
                }
                else if (_campNpcInteractable != null && _campNpcInteractable.IsPlayerInRange(p))
                {
                    _nearbyInteractable = _campNpcInteractable;
                }

                return;
            }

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

        private void HandleDamageDealt(int dmg) => _runState.RecordDamage(dmg);
        private void HandleGoldenHandoff() => _runState.RecordGoldenHandoff();
        private void HandleHandoffRecorded(HandoffResult result)
        {
            if (result == null || !result.Succeeded) return;
            _runState.RecordHandoffExecuted();
            if (result.InterruptedBoss) _runState.RecordGoldInterrupt();
        }

        private void HandleModTriggered(string modId) => _runState.RecordModTriggered(modId);
        private void HandlePerfectDodge() => _runState.RecordPerfectDodge();
        private void HandlePlayerDowned() => FinishExpedition(ExpeditionOutcome.Defeat);

        private void HandleSummitBossDefeated()
        {
            if (_runState.Phase != ExpeditionPhase.TideActive) return;
            _runState.RecordNodeCleared(ExpeditionNodeIds.SummitBoss, 100);
            FinishExpedition(ExpeditionOutcome.Victory);
        }

        private void HandleSkillCastSucceeded(string _)
        {
            if (_runState.Phase == ExpeditionPhase.TideActive) _runSkillCastCount++;
        }

        private CombatAudioCuePlayer ResolveAudioCuePlayer()
        {
            if (_audioCues == null) _audioCues = GetComponent<CombatAudioCuePlayer>();
            if (_audioCues == null) _audioCues = FindAnyObjectByType<CombatAudioCuePlayer>();
            return _audioCues;
        }

        private void PublishBanner(string text)
        {
            if (_eventBus != null) _eventBus.PublishStatusBanner(text);
        }
    }
}
