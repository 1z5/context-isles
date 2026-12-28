# ContextIsles（暂定中文代号：《算力群岛》）

[![Domain CI](https://github.com/1z5/context-isles/actions/workflows/domain-ci.yml/badge.svg)](https://github.com/1z5/context-isles/actions/workflows/domain-ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

> **当前状态**：`M0` 地基已毕业 · `M1`/`M2` 已封源码 tag [`v0.0.5`](https://github.com/1z5/context-isles/releases/tag/v0.0.5) · `M3a`/`M3b`（脱灰盒 + 双 VRM `lilToon` + `VA-models / 02_Claude_V3` + Cinemachine 3/Timeline Q 大招）已完成 · **`M3.5`（暂停 M4 · 坡道/跨层隔离/输入锁/存档容错/节奏强化/营地净空 UI 与 `PublicMainIsland` 构建入口）已全绿通过**：Domain `51/51` / EditMode `12/12` / PlayMode `61/61`、`Public` 与 `PublicMainIsland` 均 `RestrictedAssets=0 / VRM=0 / Mixamo=0`、`MainIsland` 1080p Apple M5 Metal 基准 `238.20 FPS / P95 6.112ms / 1% low 133.40 FPS / 0 errorShader` 与 8 张实机图自检完成。**M4 暂保持冻结**，待完成两局真人试玩并填写 [docs/playtest/M1.md](docs/playtest/M1.md) 后解冻进入 **M4（12 插件流派构筑 + 多型号变身 + 纯 C# 无头数值模拟器）**。
>
> **授权说明**：`ContextIsles` 为当前开发代号（目录名与 C# 根命名空间），与未来正式对外产品名解耦。本仓库 [MIT License](LICENSE) **仅覆盖自有源码、脚本、着色器与原创规划文档**；社区 AI 娘角色形象与同人设定（如溟月 / `@上善无形`、`@ZipZipPipe`、`@ニケ` 等）及本地受限模型/动作**不随 MIT 授权**，详见 [NOTICE](NOTICE) 与 [ASSET_LEDGER.md](docs/ASSET_LEDGER.md)。

一款面向个人长期打磨、追求精品完成度的 **3D 开放箱庭 × 大模型机制动作战斗 × 无圣遗物爽快构筑 × 营地生活** 二次元动作 RPG，基于 **Unity 6 LTS（URP / C#）** 构建。

## 核心玩法一览

- **永久开放箱庭 + 算力潮汐**：150m × 150m 立体浮空主岛兼具日常休闲探索与动态潮汐出征，出征成果永久改变主岛与营地。
- **上下文接力（Context Handoff）**：全队共享 `TokenPool`，`R` 键改写当前载体（必要时自动切到队友），搭配 `E` 键长按调节 `EffortTier`（`Low / Medium / High / Max` 思考强度）。
- **无圣遗物三层成长**：局内机制改造型「提示词插件」+ 局外确定性成长（技能分支、常驻芯片槽、**`ModelVariant` 多型号形态解锁**）+ 世界成长里程碑。
- **首发双人组**：DeepSeek 蓝鲸娘 × Claude 大小姐。

## 仓库目录规划

```text
context-isles/
├── docs/                                # 5 份定稿立项规划文档
│   ├── 01-combat-design.md              # 核心战斗设计 v1.7
│   ├── 02-art-and-assets.md             # 美术与资产可行性方案 v1.2
│   ├── 03-gameplay-loop-and-progression.md # 15 分钟单局体验流与三层成长 v1.2
│   ├── 04-architecture-and-ai-workflow.md  # Unity 6 工程架构与 AI 结对规范 v2.2
│   └── 05-roadmap-and-milestones.md     # 质量门禁驱动路线图（M0–M5）v3.1
├── packages/com.contextisles.domain/    # 纯 C# 领域逻辑本地 UPM 包（零 UnityEngine 依赖，无 .csproj 防 bin/obj 污染）
├── tests/
│   ├── DomainCompat/                    # ContextIsles.Domain.csproj（netstandard2.1 + C# 9.0 编译门禁）
│   └── DomainTests/                     # net11.0（对齐本机 SDK 11.0.101），ProjectReference 引用 DomainCompat
├── unity/                               # Unity 6.7 LTS URP 工程根目录（含 EditMode & PlayMode 测试与双构建工具）
├── AGENTS.md                            # AI 与人类结对开发工程守则
├── .gitignore                           # 含三层授权硬隔离规则
└── .gitattributes                       # 统一 LF 换行
```

> **提示**：请勿手动提前创建 `unity/` 空目录——Unity Hub 创建新项目时会拒绝写入已存在的目录。

## 三层资产与授权隔离原则

1. **自有代码层（可公开）**：`packages/com.contextisles.domain/`、`tests/`、`unity/Assets/_Project/` 下的原创代码、Shader、配置与文档。
2. **开源/免费资产层（可公开）**：`unity/Assets/AssetsFree/`，仅存放 CC0 / MIT 等允许公开再分发的资产，并在该目录维护 `THIRD_PARTY_LICENSES.md`。
3. **受限资产层（强制 `.gitignore`，严禁入库）**：`unity/Assets/AssetsRestricted/`（含对应 `.meta`，内分 `CommunityNC/`、`PaidLicensed/`、`FreeLicensed/`）与临时工作区 `assets_staging/`：
   - `CommunityNC/`：CC BY-NC-SA 4.0 社区 AI 娘 VRM；
   - `PaidLicensed/`：Fab / Itch / BOOTH 付费许可资产；
   - `FreeLicensed/`：Mixamo / Sonniss 等成品可用但限制原始源素材再分发的免费资产。
   未来若商业化，须独立替换完整角色 IP 与授权链。

## macOS（Apple Silicon ARM64）M0 环境搭建

### 1. 安装基础工具

```bash
brew install --cask unity-hub dotnet-sdk blender
```

- **VRoid Studio**（免费，用于 M0–M2 快速捏制干净占位角色或走路线 B）：从 [VRoid 官网](https://vroid.com/en/studio) 下载 macOS 安装包。

### 2. 通过 Unity Hub 安装 Unity 6 LTS（ARM64 原生）

1. 打开 **Unity Hub** → **Installs** → **Install Editor**。
2. 选择最新的 **Unity 6 LTS**（优先 **Mac Apple Silicon / ARM64** 原生构建，避免 Rosetta 2）。
3. 创建新项目时选择 **Universal 3D（URP）** 模板：
   - Project name：`unity`
   - Location：`~/dev/context-isles`（最终工程路径为 `<your-workspace>/context-isles/unity`）。

### 3. 基础工程设置与核心包安装

1. **Git 友好设置**：`Edit > Project Settings > Version Control` 确认 **Mode = Visible Meta Files**；`Edit > Project Settings > Editor` 确认 **Asset Serialization Mode = Force Text**。
2. **Input System 与 Cinemachine 3**：在 Package Manager 安装 `Input System` 与 `Cinemachine`（3.x）。
3. **OpenUPM 安装二次元核心包**：
   - **UniVRM**（`com.vrmc.vrm`，注：`VRM 1.0` 指模型格式，实际安装的 UniVRM 包版本须单独记录并提交至 `manifest.json` / `packages-lock.json`）。安装兼容 Unity 6 / URP 17 的版本，先验证编译、描边与独立构建正常，再决定是否统一转用 `lilToon`（Unity 6.3 LTS 上旧兼容模式已默认关闭，6.4+ 含 6.7 LTS 已正式移除，两种 LTS 均不依赖旧开关）。
   - **lilToon**（`jp.lilxyzw.liltoon`，v2.3.2+ / 2.4.x，MIT，原生适配 Unity 6 URP 与 APV）。

### 4. 验证门禁与本地构建

- 一键本地全量门禁：`./tools/verify_all.sh`（Domain + EditMode + PlayMode + Public 零受限构建冒烟），加 `--metal` 或 `--metal-quick` 联动跑 1080p 真 Metal 基准、8 张实机截图采集与 JSON 指标自动断言。
- 纯 C# 领域测试：`dotnet build tests/DomainCompat/ContextIsles.Domain.csproj -c Release && dotnet test tests/DomainTests/DomainTests.csproj -c Release`（当前 **51/51**，含战斗数学、双轨破防倍率、回蓝/ID 唯一性、6 项提示词插件、出征状态机、幂等原子 `save.json` 存档及 `LoadDetailed` 故障状态/非覆盖备份回归与按在场角色匹配的 `LocalPresetDialogueProvider` 台词冷却/插值）
- Unity 无头测试（不带 `-quit`）：`-testPlatform EditMode`（当前 **12/12**，含 4 公开场景与 2 份 `TimelineAsset` 零缺失/零受限校验）与 `-testPlatform PlayMode`（当前 **61/61**，含 9 项 M0 回归、26 项 M1 战斗闭环/时序/双轨破防回归、3 项 M2 浮空岛端到端测试、2 项 M3b 大招运镜/无敌/复位回归及 21 项 M3.5 坡道/跨层隔离/输入锁/整卡弹窗/存档故障恢复回归）
- macOS 构建菜单（`ContextIsles/Build/`）：`Public` 与 `PublicMainIsland` 公开包强制校验零受限资源、零自有源码警告且默认关闭 `F6` 切场热键；`LocalDev`、`LocalDev CombatSandbox` 与 `LocalDev MainIsland`（直进 `MainIsland` 完整浮空岛闭环 Demo，支持 `--m2-verify` 1080p Metal 基准与 8 图视觉采集）临时注入本地覆盖表并在 `finally` 自动清理；独立包日志与 JSON 可用 `python3 tools/check_m0_player.py` 校验。
