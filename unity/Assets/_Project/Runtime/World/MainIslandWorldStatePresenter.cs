using System.Collections.Generic;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Stateless visual/objective helper extracted from MainIslandExpeditionController:
    /// toggles persistent world landmarks (bridge, victory monument, shards), switches Camp <-> Tide
    /// atmosphere/audio, and formats the active compass objective text.
    /// </summary>
    internal static class MainIslandWorldStatePresenter
    {
        public static void ApplyPersistentVisuals(
            SaveData saveData,
            GameObject brokenBridgeVisual,
            GameObject repairedBridgeRoot,
            GameObject victoryMonumentRoot,
            IslandWorldInteractable[] shards,
            bool allowShardsActive = true)
        {
            if (saveData == null) return;
            if (brokenBridgeVisual != null) brokenBridgeVisual.SetActive(!saveData.BridgeRepaired);
            if (repairedBridgeRoot != null) repairedBridgeRoot.SetActive(saveData.BridgeRepaired);
            if (victoryMonumentRoot != null) victoryMonumentRoot.SetActive(saveData.BossMonumentUnlocked);

            if (shards == null) return;
            for (int i = 0; i < shards.Length; i++)
            {
                if (shards[i] == null) continue;
                bool alreadyOwned = saveData.CollectedShardIds != null
                    && saveData.CollectedShardIds.Contains(shards[i].InteractableId);
                bool active = allowShardsActive && !alreadyOwned;
                shards[i].IsAvailable = active;
                shards[i].gameObject.SetActive(active);
            }
        }

        public static void ApplyAtmosphere(
            bool isTide,
            IslandAudioDirector audioDirector,
            IslandAtmosphereController atmosphere,
            Camera mainCamera,
            Light sunLight)
        {
            if (audioDirector != null) audioDirector.SetTideMode(isTide);
            if (atmosphere != null)
            {
                atmosphere.SetTideMode(isTide);
                return;
            }

            if (mainCamera != null)
            {
                mainCamera.backgroundColor = isTide ? new Color(0.11f, 0.16f, 0.32f, 1f) : new Color(0.46f, 0.72f, 0.96f, 1f);
            }

            if (sunLight != null)
            {
                sunLight.color = isTide ? new Color(0.76f, 0.84f, 1.0f) : new Color(1.0f, 0.96f, 0.90f);
                sunLight.intensity = isTide ? 0.95f : 1.14f;
            }
        }

        public static string BuildObjectiveText(
            ExpeditionRunState runState,
            SaveData saveData,
            IslandWorldInteractable tideAnchor,
            IslandWorldInteractable towerShrine,
            BossHallucinationController summitBoss,
            Transform meadowSpawnAnchor,
            Transform ruinsSpawnAnchor,
            IReadOnlyList<IslandEnemyAgent> meadowEnemies,
            IReadOnlyList<IslandEnemyAgent> ruinsEnemies,
            out Vector3 targetPos)
        {
            targetPos = tideAnchor != null ? tideAnchor.transform.position : Vector3.zero;
            if (runState.Phase == ExpeditionPhase.CampCasual)
            {
                return saveData.BridgeRepaired
                    ? "断桥捷径已就绪！按 [F] 摸潮汐锚点再开一局，或和队友聊天"
                    : "按 [F] 与身旁 AI 娘聊天，或前往发光潮汐锚点开启出征";
            }

            if (runState.Phase == ExpeditionPhase.Settled) return "出征已结算，返回营地查看世界变化";

            if (saveData.BridgeRepaired)
            {
                if (runState.IsNodeCleared(ExpeditionNodeIds.TowerShrine))
                {
                    targetPos = summitBoss != null ? summitBoss.transform.position : new Vector3(0f, 20f, 46f);
                    return "已领塔前补给！直上栈顶挑战《OOM 构造体》，或折返清据点补齐剩余插件";
                }

                if (!runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack) && !runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite))
                {
                    targetPos = towerShrine != null ? towerShrine.transform.position : new Vector3(0f, 9f, 22f);
                    return "双路线可选：过断桥直奔塔前补给速通 Boss（少 2 插件），或先下草原/废墟凑齐 3 插件";
                }
            }

            if (!runState.IsNodeCleared(ExpeditionNodeIds.MeadowPack))
            {
                targetPos = meadowSpawnAnchor != null ? meadowSpawnAnchor.position : new Vector3(0f, 0f, -4f);
                return $"据点 1/3：清理低语草原「404 史莱姆群」（剩余 {CountAlive(meadowEnemies)}）";
            }

            if (!runState.IsNodeCleared(ExpeditionNodeIds.RuinsElite))
            {
                targetPos = ruinsSpawnAnchor != null ? ruinsSpawnAnchor.position : new Vector3(-22f, 6f, 18f);
                return $"据点 2/3：击败废墟精英修桥（剩余 {CountAlive(ruinsEnemies)}）";
            }

            if (!runState.IsNodeCleared(ExpeditionNodeIds.TowerShrine) && towerShrine != null && towerShrine.IsAvailable)
            {
                targetPos = towerShrine.transform.position;
                return "据点 3/3：前往塔前补给终端按 [F] 领取第 3 件插件";
            }

            targetPos = summitBoss != null ? summitBoss.transform.position : new Vector3(0f, 20f, 46f);
            return "最终目标：登上栈顶祭坛，迎战《OOM 构造体》！";
        }

        public static int CountAlive(IReadOnlyList<IslandEnemyAgent> list)
        {
            if (list == null) return 0;
            int n = 0;
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].IsAlive) n++;
            return n;
        }
    }
}
