using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Isolated opt-in M3.8 Experimental Lab runner (OFF by default, live-cycled via [F7]):
    /// 1. DeepThinkSlowMo: holding DeepSeek E dilates world time to 0.22x via TimeScaleManager while unscaled hold ticks normally.
    /// 2. ContextOverflow: Claude accumulates 25% of damage dealt (up to 1,200 cap); at 100%, next R/Q detonates all stored damage.
    /// 3. PromptInjection: Boss hits inject 4s corruption flipping skill/burst Token cost 2x & damage 2x.
    /// </summary>
    public sealed class ExperimentalCombatLab
    {
        private readonly CombatEncounterController _host;
        private readonly TimeScaleManager _timeScale;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly CombatEventBus _bus;
        private readonly ContextOverflowBuffer _overflow = new ContextOverflowBuffer();
        private readonly PromptInjectionState _injection = new PromptInjectionState();

        private ExperimentalLabMode _mode = ExperimentalLabMode.Off;
        private bool _deepThinkActive;
        private bool _overflowReadyAnnounced;

        public ExperimentalCombatLab(
            CombatEncounterController host,
            TimeScaleManager timeScale,
            SimpleOrbitCameraRig cameraRig,
            CombatEventBus bus)
        {
            _host = host;
            _timeScale = timeScale;
            _cameraRig = cameraRig;
            _bus = bus;
        }

        public ExperimentalLabMode Mode => _mode;
        public bool IsEnabled => _mode != ExperimentalLabMode.Off;
        public bool IsDeepThinkActive => _deepThinkActive;
        public ContextOverflowBuffer Overflow => _overflow;
        public PromptInjectionState PromptInjection => _injection;

        public ExperimentalLabMode CycleMode()
        {
            SetMode(ExperimentalLabCatalog.NextMode(_mode));
            return _mode;
        }

        public void SetMode(ExperimentalLabMode mode)
        {
            _mode = mode;
            ResetEncounterState();
            if (_bus != null) _bus.PublishStatusBanner($"[F7] {ExperimentalLabCatalog.GetDisplayLabel(_mode)}");
        }

        public void ResetEncounterState()
        {
            _overflow.Reset();
            _injection.Reset();
            _deepThinkActive = false;
            _overflowReadyAnnounced = false;
        }

        public void Tick(float scaledDt, bool isDeepSeekHoldingE, bool cinematicPlaying)
        {
            if (_mode == ExperimentalLabMode.Off)
            {
                _deepThinkActive = false;
                return;
            }

            if (ExperimentalLabCatalog.UsesDeepThinkSlowMo(_mode) && isDeepSeekHoldingE && !cinematicPlaying)
            {
                _deepThinkActive = true;
                if (_timeScale != null) _timeScale.TriggerPerfectDodgeSlowMo(0.22f, 0.14f);
            }
            else
            {
                _deepThinkActive = false;
            }

            if (ExperimentalLabCatalog.UsesContextOverflow(_mode))
            {
                _overflow.TickDecay(scaledDt);
                if (!_overflow.IsReady) _overflowReadyAnnounced = false;
            }

            if (ExperimentalLabCatalog.UsesPromptInjection(_mode))
            {
                _injection.Tick(scaledDt);
            }
        }

        public void OnDamageDealt(string activeCharacterId, int damage)
        {
            if (!ExperimentalLabCatalog.UsesContextOverflow(_mode)) return;
            if (!string.Equals(activeCharacterId, CharacterIds.Claude, StringComparison.Ordinal)) return;

            bool wasReady = _overflow.IsReady;
            _overflow.RecordDamageDealt(damage);
            if (!wasReady && _overflow.IsReady && !_overflowReadyAnnounced)
            {
                _overflowReadyAnnounced = true;
                if (_bus != null) _bus.PublishStatusBanner("★ Claude 上下文窗口已满（1200）！下次 [R] 或 [Q] 触发全额溢出清算！");
            }
        }

        public void OnPlayerHitByBoss()
        {
            if (!ExperimentalLabCatalog.UsesPromptInjection(_mode)) return;
            _injection.Trigger(PromptInjectionState.DefaultDurationSeconds);
            if (_bus != null) _bus.PublishStatusBanner("[提示词注入] Boss 提示词注入！4s 内技能耗蓝 2x · 伤害 2x！");
        }

        public int ScaleSkillTokenCost(int baseCost)
            => ExperimentalLabCatalog.UsesPromptInjection(_mode) ? _injection.ScaleSkillCost(baseCost) : baseCost;

        public int ScaleSkillDamage(int baseDamage)
            => ExperimentalLabCatalog.UsesPromptInjection(_mode) ? _injection.ScaleSkillDamage(baseDamage) : baseDamage;

        public int TryConsumeClaudeOverflowBurst(ICombatTarget primaryTarget)
        {
            if (!ExperimentalLabCatalog.UsesContextOverflow(_mode) || primaryTarget == null || !primaryTarget.IsAlive)
            {
                return 0;
            }

            if (!_overflow.TryConsumeDetonation(out int bonusDamage)) return 0;
            _overflowReadyAnnounced = false;

            _host.ApplyDamageToTarget(
                primaryTarget,
                bonusDamage,
                40f,
                primaryTarget.IsInGoldTelegraph,
                DamagePopKind.GoldenHandoff,
                primaryTarget.Position + Vector3.up * 2.1f);
            CombatVfxPrimitives.SpawnGoldenPillarBurst(primaryTarget.Position, 0.44f);
            if (_cameraRig != null)
            {
                _cameraRig.TriggerShake(0.32f, 0.22f);
                _cameraRig.TriggerImpactZoom(-11f, 0.34f);
            }

            if (_bus != null) _bus.PublishStatusBanner($"★ CONTEXT OVERFLOW · 上下文溢出清算！(+{bonusDamage})");
            return bonusDamage;
        }
    }
}
