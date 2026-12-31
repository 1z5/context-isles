# 04 · Unity 6 LTS + URP 长期工程架构与 AI 结对规范（v2.3 · 2026-12-31 修订）

## 一、核心技术栈

| 层级 | 选型方案 | 关键说明与已知注意点 |
| --- | --- | --- |
| 引擎与渲染管线 | **Unity 6 LTS**（macOS Apple Silicon ARM64 原生，`6000.7.1f1`）+ **URP `17.7.0`** | Unity 6 已取消 Runtime Fee；ARM64 原生编辑器避开 Rosetta 2 |
| VRM 与弹簧物理 | 官方 **`UniVRM` (`com.vrmc.vrm 0.131.5`)**（OpenUPM） | `Vrm10Instance` 下使用 `VRM10SpringBoneJoint` / `VRM10SpringBoneCollider`；实际版本锁在 `manifest.json` / `packages-lock.json` |
| 三渲二着色器 | **`lilToon`（`2.4.1`，MIT，OpenUPM）** | 原生适配 Unity 6 URP 与 APV 光照；搭配原创 URP 17 HLSL 环境/云海/特效着色器 |
| 骨骼与动画 | **Unity Humanoid Avatar + Animator + `LateUpdate` 叠加表演** | 通用动作重定向复用，支持微表情、视线追踪、手持道具与双人互动姿态叠加 |
| 镜头与演出 | **`SimpleOrbitCameraRig`** + **`Cinemachine 3`** + **`Timeline`** + **`Input System`** | 日常平滑切目标与自由观察运镜、3D 番剧多机位小剧场、可选战斗 Q 大招特写 |
| 特效与音频 | **URP Particle System** + **`IslandAudioDirector` / `CombatAudioCuePlayer`** | 音频优先加载外部治愈系 BGM 与自然环境音，缺失时回退程序合成以保公开包零报错 |

## 二、仓库与程序集物理分层

```text
context-isles/
├── packages/com.contextisles.domain/      # 【纯 C# · noEngineReferences: true · 严禁放 .csproj】
│   ├── package.json
│   └── Runtime/
│       ├── ContextIsles.Domain.asmdef     # 显式开启 "noEngineReferences": true
│       ├── Combat/                        # 保留的可选战斗规则（TokenPool, ContextPayload, Handoff 等）
│       ├── Companion/                     # [Phase C] 共同记忆、数据驱动多人小剧场状态机与《顺风的下午》剧本
│       ├── Dialogue/                      # IDialogueProvider (本地预设 / 未来 LLM 插槽), CharacterEmotion
│       ├── Progression/                   # 可选潮汐出征状态机与既有 6 件提示词插件
│       └── Save/                          # SaveSchema v2 (原子 JSON, v1 兼容升级, 写保护, 幂等与记忆)
├── tests/
│   ├── DomainCompat/                      # ContextIsles.Domain.csproj（netstandard2.1 + C# 9.0 + 警告即错误）
│   └── DomainTests/                       # net11.0，通过 ProjectReference 引用 DomainCompat
├── tools/
│   ├── verify_all.sh                      # 统一验证入口（日常快检 / 重要里程碑 --metal）
│   └── check_m0_player.py                 # 独立构建日志与性能 JSON 一致性校验
└── unity/
    ├── Assets/
    │   ├── _Project/
    │   │   ├── Runtime/
    │   │   │   ├── Characters/            # 角色控制器, VRM/lilToon 桥接, 表情视线, 战斗切人
    │   │   │   ├── Companion/             # [Phase C] 独立居民实体, 控制权转移, 同行大脑, 阅读互动, 3D 小剧场导演
    │   │   │   ├── Photo/                 # [Phase C] 自由观察相机与轻量 PNG 相册落盘
    │   │   │   ├── Combat/                # 保留的可选潮汐战斗桥接
    │   │   │   ├── Camera/                # SimpleOrbitCameraRig（含平滑切换跟随目标 & 演出接管）
    │   │   │   ├── Audio/                 # IslandAudioDirector（外部治愈音轨优先 + 程序回退）
    │   │   │   ├── World/                 # 主岛氛围（晴空/黄昏/极光夜）, 交互物, 潮汐协调器
    │   │   │   ├── UI/                    # 日常洁净提示, 2D 立绘双轨, 番剧字幕, 观测站手账, 战斗 HUD
    │   │   │   ├── Cinematics/            # Q 大招 Timeline 运镜
    │   │   │   ├── Core/                  # TimeScaleManager, StylizedVisualLibrarySO
    │   │   │   └── Diagnostics/           # 基准压测与既有采集工具（M310CaptureHarness 冻结不扩容）
    │   │   ├── Editor/                    # 场景重建, 本地覆盖表导入（零个人路径）, 公开/本地双构建工具
    │   │   ├── Tests/                     # EditMode & PlayMode 测试程序集
    │   │   ├── Data/                      # 公开 SO：仅存逻辑 ID 与 AssetsFree 占位引用
    │   │   ├── Shaders/                   # 原创 MIT URP 17 HLSL 着色器
    │   │   └── Scenes/                    # MainIsland（日常与可选战斗共用的唯一主岛）, CombatSandbox, M0Playground, ScaleCalibration
    │   ├── AssetsFree/                    # 【可公开入库】CC0 / MIT 开源资产 + 台账
    │   └── AssetsRestricted/              # 【.gitignore 强制忽略（含 .meta）】
    │       ├── CommunityNC/               # 社区 AI 娘 3D 模型, 2D 立绘, 纪念插画 CG + 私有覆盖表
    │       ├── PaidLicensed/              # 付费许可资产（需事先确认采购）
    │       └── FreeLicensed/              # Mixamo 等限制源素材再分发的免费资产
    └── Packages/manifest.json             # 本地 file: 引用 ../../packages/com.contextisles.domain
```

## 三、核心数据与运行模型

### 1. 角色与多型号解耦（`CharacterBaseSO`）
- 公开 `CharacterBaseSO` 仅保存逻辑 `CharacterId`、`AssetsFree/` 占位回退模型与基础校准参数，确保干净克隆零缺失引用；本机完整 VRM / `lilToon` 变体、2D 立绘与纪念 CG 经 `AssetsRestricted/` 私有覆盖表按逻辑 ID 替换。

### 2. `ContextPayload`（可选潮汐战斗载体）
- 纯 C# 结构（`Id` 单调递增防复蓝冲突、`Type`、`OwnerId`、`Maturity`、`RecordedHits`、`RemainingTime`、`HandoffEligible`、`TargetEntityIds`），继续完整服务于可选「算力潮汐」战斗。

### 3. 日常独立角色实体、控制权分离与双模交接（Phase C 核心架构）
采用**方案 A（渐进式演进）+ 方案 B 核心思想（角色独立存在、控制权与实体分离）**，在唯一主岛 `MainIsland.unity` 中以最小完整能力支持双角色，同时保留向 Gemini、GPT、Grok、Kimi 等未来角色平滑扩展的数据结构：

- **`IslandResidentRegistry`**：以稳定 `CharacterId` 维护有序常驻角色列表 `IReadOnlyList<IslandCharacterActor>`，核心逻辑不写死角色数量为 2。
- **`IslandCharacterActor`**：每位 AI 娘拥有独立场景 `GameObject` 与真实世界位置；模型在启动时加载一次并缓存（**切人绝不销毁重建或原地换皮**）；持有 `CompanionBehaviorMode`：`PlayerControlled | AutonomousCamp | FollowingPartner | VignetteDirected`。
- **`DailyPossessionController`**：持有 `PossessedCharacterId`（`null` 表示自由观察模式）。
  - **切人（`1`/`2`…）**：仅转移输入控制权与 `SimpleOrbitCameraRig.SetTargetSmooth()` 跟随目标；若原角色正在同行，无缝转为 `FollowingPartner` 跟随新领队；**若切入正在阅读的 Claude，保持其阅读姿态直到玩家产生主动移动输入才自然合书起身**。
  - **自由观察（`[V]`）**：释放全部常驻角色进入自主行为，切换自由观景/摄影相机，随时可按 `[V]` 恢复原操控角色或按 `1`/`2` 直接接管任意角色；**期间完整保留同行关系、邀约选择与本次出行进度**。
- **`CampCasual <-> TideActive` 交接（`DailyModeCoordinator`）**：
  - 进入可选潮汐前快照日常操控 `CharacterId`、各实体世界位置、行为态及 `FollowingPartner` 状态；隐藏日常实体并同步当前角色与位置至既有战斗 `PlayerRoot`。
  - 结算或撤离返营后隐藏 `PlayerRoot`，完整恢复战前日常实体位置、操控权与同行状态。
  - 日常态暂停 `ComputeShard` 拾取与提示，且返营不自动弹出带数值的战报横幅（保留单局结算弹窗）。
- **轻量边界**：当前不提前建设复杂实体池、通用 AI 调度框架或大规模生活模拟系统；允许对角色控制、相机、存档与模式交接等共用模块做必要修改。

### 4. 共同记忆与摄影持久化（`SaveData` v2）
- `SaveData.CurrentSchemaVersion` 升级为 **`2`**，继续采用零外部依赖的纯 C# JSON 与 `.tmp` 原子替换写入：
  - `schema_version == 1`：平滑读取并自动补全空 `CompanionMemory`（既有结晶、断桥、碎片、战绩零丢失）；
  - `schema_version > 2`：严格写保护，禁止覆盖；`schema_version < 1` 或截断 JSON：判定损坏并支持非覆盖备份重置。
- **`CompanionMemoryData`**：
  - `CompletedVignetteIds`（首次完成幂等写入）、`FirstCompletedUtc`（首次完成纪念日期）、`UnlockedCgIds`（永久解锁不回收）；
  - `StoryChoices`（如 `invite_initiator`、`invite_pace`、`whale_cloud_name`，仅在完整通关一次演出时覆盖最新选择，**中途取消绝不覆盖**）；
  - `VisitedLandmarkIds` 与 `AlbumPhotos`（元数据指向 `Application.persistentDataPath/Album/<photo_id>.png`，旧照保留拍摄记录；**未拍照时摆件使用纪念插画或观测记录，严禁虚构**）。

## 四、五条工程铁律与验证分工

1. **分层时间与局部顿帧**：普通命中用局部顿帧；全局慢动作仅经 `TimeScaleManager` 且最低 `0.05f`。
2. **外部社区角色包安全红线**：`Application.persistentDataPath/Packs/` 严禁加载不受信任 DLL 或 AssetBundle，仅走纯数据 `manifest.json` + `Vrm10.LoadPathAsync()` + PNG/OGG + 路径穿越校验。
3. **版本化原子与幂等存档**：`save.json` `.tmp` 原子替换、`expedition_id` 幂等防重发奖、v1→v2 向下兼容与写保护。
4. **对话系统插槽化**：统一 `IDialogueProvider`（当前本地预设与数据驱动剧本；未来可接 HTTP LLM Provider，UI 与营地逻辑零改动）。
5. **Git 卫生与适度验证分工**：强制 `Visible Meta Files` + `Force Text`；`AssetsRestricted/`（含 `.meta`）与个人本机路径严禁入库。
   - **AI 负责工程验证**：编译、异常、基础视觉错误、存档兼容与共同记忆正确性、切人/同行/摄影/模式恢复、位置/穿模基础检查、核心性能、资源泄漏、公开包零受限隔离与既有战斗回归。
   - **所有者负责审美验收**：角色还原与可爱度、动作/眼神/互动自然度、台词生动度、构图/光影/音乐舒适度、陪伴感与复玩/截图意愿。
   - 日常小步迭代跑快检与受影响核心回归，减少重型逐帧录制脚本；完整 60 秒 1080p Metal 基准与深度画面复审集中在关键里程碑或重大美术变化节点。
