# 04 · Unity 6 LTS + URP 长期工程架构与 AI 结对规范（v2.2 · 2026-12-27 修订）

## 一、核心技术栈（业界二次元主流标准）

| 层级 | 选型方案 | 关键说明与已知注意点 |
| --- | --- | --- |
| 引擎与渲染管线 | **Unity 6 LTS**（macOS Apple Silicon ARM64 原生）+ **URP** | Unity 6 已取消 Runtime Fee；ARM64 原生编辑器避开 Rosetta 2 |
| VRM 与弹簧物理 | 官方 **`UniVRM` (`com.vrmc.vrm`)**（经 OpenUPM 安装） | 注：`VRM 1.0` 指模型格式，实际安装的 UniVRM 包版本须单独记录并提交至 `manifest.json` / `packages-lock.json`。原生支持 VRM 1.0 骨骼、表情（BlendShape/Expression；如“18 预设表情”为 `DeepSeek-chan.vrm` 模型自身配置，非 UniVRM 特性）与 **`Vrm10Instance` 下的 `VRM10SpringBoneJoint` / `VRM10SpringBoneCollider`**（`VRMC_springBone` 扩展；`VRMSpringBone` 为 VRM 0.x 旧名）。<br>**注意点**：Unity **6.3 LTS** 上 URP 自定义渲染通道旧兼容模式已默认关闭，Unity **6.4+（含当前最新 6.7 LTS）**已正式移除旧开关，两种 LTS 均不依赖旧兼容模式；安装兼容 URP 17 的 UniVRM 后，先验证编译、描边与独立构建正常，再决定是否统一迁移至 `lilToon` |
| 三渲二着色器 | **`lilToon`（v2.3.2+ / 2.4.x，MIT，OpenUPM）** | 已原生适配 Unity 6 URP 与 APV 光照；M3 进阶接入面部法线平滑 / SDF 脸部阴影 |
| 骨骼与动画 | **Unity Humanoid Avatar + Animator + Avatar Mask** | Mixamo / Fab 动作全员重定向复用；支持上下半身骨骼遮罩与精确动画事件帧 |
| 镜头与演出 | **`Cinemachine 3`** + **`Timeline`** + **`Input System`** | 原神式丝滑跟随镜头、硬锁 Boss、Q 大招电影感特写运镜与表情同步 |
| 特效与音频 | **URP Particle System / VFX Graph** + **AudioMixer** | 支持 GPU 粒子与子弹时间低通滤波 |

## 二、仓库与程序集物理分层（让 AI 跑出毫秒级自检）

将纯 C# 领域逻辑独立为本地 UPM 包，彻底避开“改一行等 Unity 域重载”的效率瓶颈：

```text
context-isles/
├── packages/com.contextisles.domain/      # 【纯 C# · noEngineReferences: true · 严禁放 .csproj 避免 bin/obj 污染 UPM】
│   ├── package.json
│   └── Runtime/
│       ├── ContextIsles.Domain.asmdef     # 显式开启 "noEngineReferences": true
│       ├── Combat/                        # TokenPool, ContextPayload, HandoffResolver,
│       │                                  # EffortTier, DamageCalculator, PluginStack
│       ├── Progression/                   # ModelVariant 规则, 永久成长, 世界成长状态机
│       └── Save/                          # SaveSchema (schema_version, expedition_id, 原子JSON)
├── tests/
│   ├── DomainCompat/                      # 【编译门禁】外部引用编译 UPM Runtime/**/*.cs
│   │   └── ContextIsles.Domain.csproj     # 锁 netstandard2.1 + LangVersion 9.0 + TreatWarningsAsErrors
│   └── DomainTests/                       # 【可执行运行时（net11.0，对齐本机 SDK 11.0.101）】
│       ├── DomainTests.csproj             # ProjectReference 引用 ../DomainCompat/ContextIsles.Domain.csproj
│       └── CombatDomainTests.cs
├── tools/
│   └── check_m0_player.py                 # 独立构建日志与性能 JSON 一致性校验脚本（公开 smoke / 双人形严检）
└── unity/                                 # 【Unity 6 LTS URP 工程（由 Unity Hub 创建）】
    ├── Assets/
    │   ├── _Project/
    │   │   ├── Runtime/                   # ContextIsles.Runtime.asmdef（表现桥接层）
    │   │   │   ├── Characters/            # 角色控制器, Animator/VRM/SpringBone 桥接, 切人
    │   │   │   ├── Combat/                # Hitbox, 局部顿帧/TimeScaleManager, EventBus, VFX 触发
    │   │   │   ├── Camera/                # 轨道防穿墙镜头, Cinemachine 3 & Timeline 演出驱动
    │   │   │   ├── Diagnostics/           # CLI 门控独立包 1080p 基准压测器与 JSON 报告写入器
    │   │   │   ├── World/                 # 算力潮汐控制器, 据点刷新, 营地 NPC 行为
    │   │   │   ├── Dialogue/              # IDialogueProvider (v0.1本地预设 / v0.2 LLM)
    │   │   │   ├── Modding/               # 外部纯数据角色包安全加载器
    │   │   │   └── UI/                    # HUD, 三选一面板, 营地养成与拍照 UI
    │   │   ├── Editor/                    # ContextIsles.Editor.asmdef（校准/验证/构建工具）
    │   │   ├── Tests/
    │   │   │   ├── EditMode/              # 专用 EditMode 测试程序集（独立 XML 输出校验）
    │   │   │   └── PlayMode/              # 专用 PlayMode 实机行为回归测试程序集
    │   │   ├── Data/                      # 公开 SO：仅存逻辑 ID 与 AssetsFree 占位引用
    │   │   ├── Shaders/                   # 水面 / 极光 / 故障几何敌人自定义 Shader
    │   │   └── Scenes/                    # ScaleCalibration, CombatSandbox, MainIsland
    │   ├── AssetsFree/                    # 【可公开入库】CC0 / MIT 开源资产 + THIRD_PARTY_LICENSES.md
    │   └── AssetsRestricted/              # 【.gitignore 强制忽略（含 .meta）】
    │       ├── CommunityNC/               # CC BY-NC-SA 4.0 社区模型 + 私有覆盖配置表
    │       ├── PaidLicensed/              # Fab / Itch / BOOTH 付费许可资产
    │       └── FreeLicensed/              # Mixamo / Sonniss 等限制源素材再分发的免费资产
    └── Packages/manifest.json             # 本地 file: 引用 ../../packages/com.contextisles.domain
```

## 三、核心数据模型设计

### 1. 角色与多型号解耦（`CharacterBaseSO` × `ModelVariantSO`）
- **`CharacterBaseSO`**（公开工程）：仅保存 `CharacterId` 逻辑 ID、`AssetsFree/` 内可再分发占位模型引用、标准身高校准参数、占位动画集与预设台词表引用，确保**干净克隆工程可运行、EditMode 零缺失引用**。本机完整模型、动作与材质经由 **`AssetsRestricted/` 内的私有覆盖配置表**按 `CharacterId` 动态绑定替换，无需修改公开场景或公开 `.asset`。
- **`ModelVariantSO`**（100% 复用所属角色的骨骼与基础动画）：
  - `VariantId`（如 `deepseek_r1` / `deepseek_v3` / `claude_sonnet` / `claude_haiku` / `claude_opus`）
  - 外观覆写：材质发光纹路/配色参数 + 骨骼挂点配饰 Prefab（光环、光翼、武器特效）
  - `AllowedEffortTiers`：可用思考强度列表（如 `[Low, Medium, High, Max]`）
  - `SkillEConfig` / `SkillQConfig`：各档位 Token 消耗、蓄力时长、产出的 `ContextPayload` 模板
  - `TransformerRules`：接手 `CHARGE_ORB` / `FIELD_ZONE` / `TARGET_MARK` 时的改写策略 ID

### 2. `ContextPayload` 纯 C# 运行时数据结构
```text
ContextPayload
├── Id: int                       # 同场遭遇内必须单调递增且严禁复用（供 TokenPool 返蓝去重与 CombatContextManager 校验）
├── Type: PayloadType             # ChargeOrb | FieldZone | TargetMark
├── OwnerId: string               # 产出角色 ID（用于 R 键零死锁双分支判定与 CP 彩蛋）
├── VariantId: string             # 产出型号 ID
├── EffortTier: EffortTier        # Low | Medium | High | Max
├── Maturity: float               # 0.0 ~ 1.0（随缩放游戏时间推进）
├── RecordedHits: int             # Claude 标记命中计数（上限受插件影响）
├── RemainingTime: float          # 归零触发自然结算
├── HandoffEligible: bool         # 全场同时最多仅 1 个为 true
└── TargetEntityIds: List<int>    # 仅存逻辑实体 ID，严禁直接持有裸 GameObject（防空引用崩溃）
```

> **运行时 ID 契约**：`CombatContextManager` 会在单场遭遇内记录所有已登记过的 `Id` 并拒绝复用，以防止与 `TokenPool` 的单核返蓝去重表冲突。M1+ 战斗桥接层必须使用**单调递增的 ID 分配器**生成每次施法的 `ContextPayload.Id`，并在新遭遇开始时同步调用 `CombatContextManager.ResetForNewEncounter()` 与 `TokenPool.ResetForNewEncounter()`。

## 四、五条精品防坑工程铁律

1. **分层时间与局部顿帧**：普通/重击命中采用 **局部顿帧**（冻结双方 `Animator.speed = 0f`），镜头与粒子依然流畅；仅极限闪避子弹时间与 Boss 破防特写通过单一 `TimeScaleManager` 调整 `Time.timeScale`（最低 `0.05f`，严禁 `0f`）。输入缓冲与真实时长用 `unscaled` 时间，战斗成熟度/前摇/无敌帧用缩放时间。
2. **外部社区角色包安全红线**：`Application.persistentDataPath/Packs/` 下严禁加载不受信任的 C# DLL 或 AssetBundle。统一走 **纯数据 `manifest.json` + UniVRM 官方 `Vrm10.LoadPathAsync()` 运行时安全载入 `.vrm` + PNG/OGG + 路径穿越校验**。
3. **版本化原子与幂等存档**：存档为人类可读的 `save.json`（含 `schema_version` 支持无痛迁移），写入时采用 **先写 `.tmp` 再原子重命名** 防崩溃坏档。出征结算绑定唯一 **`expedition_id` 幂等防重发奖**（奖励与已结算标记同一次写盘）；隐藏碎片按唯一 ID 集合持久化防重复拾取。仅保存确定性成长：算力结晶、已解锁型号/技能分支、系统提示词槽位（装配常驻芯片）、世界成长里程碑布尔值与统计成就。
4. **对话系统插槽化**：统一抽象 `IDialogueProvider`。v0.1 接入本地预设（支持概率、长冷却与 `{max_damage}` 等战绩插值）；v0.2 实现 HTTP LLM Provider 热替换，UI 与营地逻辑零改动。
5. **Git 卫生、编译器对齐与三层测试门禁**：强制 `Visible Meta Files`（`Project Settings > Version Control`）+ `Force Text`（`Project Settings > Editor`）；`AssetsRestricted` 及其 `.meta` 严禁入库。领域层 `.asmdef` 开启 `noEngineReferences: true`，将独立 **`tests/DomainCompat/ContextIsles.Domain.csproj`** 置于 UPM 包外（锁 `netstandard2.1` + `LangVersion 9.0` + `TreatWarningsAsErrors`，避免 `bin/obj` 污染 Unity UPM 导入），再由可执行目标 **`tests/DomainTests/DomainTests.csproj`**（`net11.0`）通过 `ProjectReference` 运行 `dotnet test`（热运行参考 `< 0.5s`，覆盖 **各 `EffortTier` Token/接 `Q` 期望表**、**各档位黄金窗 × Boss `2.5s`/`2.8s` 金光重叠与 `5.0s` 破防窗**、零死锁 `R` 键双分支、回蓝命中防重、同场 ID 唯一性与存档迁移/幂等）。每个里程碑节点补跑专用 **EditMode + PlayMode** 测试程序集（**`-runTests` 不传 `-quit`**，使用独立 XML 文件名并校验执行数 `> 0` 且失败为 `0`，覆盖公开资产隔离、覆盖表回落、移动/跳落/闪避跨帧率一致性、镜头防穿墙、跌落复位与动画驱动），并提交 `ProjectVersion.txt`、`manifest.json`、`packages-lock.json`；任何对外分享构建前核对 `BuildReport` 与 `StreamingAssets` / `Resources/` 自动打包内容。
