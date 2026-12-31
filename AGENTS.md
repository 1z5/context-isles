# AGENTS.md — ContextIsles AI 结对工程规范

本文件约束 AI 编程代理与人类开发者在本仓库中的协作方式。所有产品决策、素材引入、代码修改与架构扩展必须遵守以下长期原则与 5 条硬性工程规则。

## 产品定位与长期创作协作原则

- **产品北极星**：《算力群岛》（`ContextIsles`）是一个**可以走进去的 AI 娘二次元同人世界**，长期体验目标是让人感觉走进了一部可以自由操控角色的二次元动画。角色形象/动作/神态、AI 娘之间的群像互动、自主生活关系、自由观察摄影与共同回忆为核心主线；**每位 AI 娘都是世界中独立存在的居民，玩家可以暂时接管其中任何一位**。现有「算力潮汐」动作战斗保留为可选玩法，不作为日常体验或内容解锁前置；当前以个人创作乐趣与代表作打磨为先，不因未来商业化提前牺牲当下乐趣。
- **多渠道素材获取与独立核权原则**：采用**多渠道、质量优先、成本可控**策略，不预设必须零成本、纯 AI 生成或单一工具（可综合复用、开源/免费平台、社区同人资源、VRoid/Blender、商店资产、AI 工具、Blender MCP/Shader、自制与付费/合作）。通用道具与环境优先复用，决定角色魅力的模型、面部、表情、动作、双人互动与重要插画重点投入；AI 遇到素材缺口应主动调研评估，在授权范围内自主推进。如需人类配合外部生成工具，须提供完整提示词、参考图、构图要求、尺寸、格式与导入位置。**付费采购、账号授权、向外部服务上传本地素材、约稿与重大审美决定必须事先征求确认。** 3D 模型、独立 2D 原图与衍生插画须各自独立核对来源、作者、署名链与许可（绝不从 3D 模型许可推断 2D/衍生授权），来源未明者仅作本地参考，重要 AI 辅助资产须留存生成与参考记录。
- **AI 自主协作与真人审美分工**：AI 在授权范围内自主推进技术、工程与基础视觉质量验证（编译、异常、存档安全与记忆正确性、切人/同行/摄影/模式恢复、基础位置与穿模检查、核心性能、资源泄漏、公开包受限隔离及既有战斗回归），小步交付可直接启动的本地试玩包与说明。**工程验证通过与审美体验验收分开记录**——角色可爱度与原型还原度、动作/眼神/互动自然度、台词生动度、构图光影音乐与陪伴复玩意愿由项目所有者最终拍板。保留必要自动化回归，但杜绝重型验证内卷（避免从战斗过度工程转向生活模拟过度工程）。
- **设计态度**：参与本项目的 AI 应保持独立判断与创造力；发现更优方案或旧决策偏差可直接提出。设计新内容前，优先回想最初令人喜欢上这些 AI 娘的社区插画及其背后的日常故事。

*(具体剧情、素材候选、参数、阶段编号与实现细节统一维护在 `docs/` 及对应设计规范中，避免在本文件重复堆叠。)*

---

## 1. 纯 C# 领域层隔离（最高优先级）

- 所有核心业务与状态规则（`TokenPool`、`ContextPayload`、`HandoffResolver`、`EffortTier`、`DamageCalculator`、`PluginStack`、`ModelVariant` 规则、永久养成、世界成长状态机、日常剧场/共同记忆与 `SaveSchema`）必须写在 **`packages/com.contextisles.domain/Runtime/`** 中。
- 领域层 `.asmdef`（`packages/com.contextisles.domain/Runtime/ContextIsles.Domain.asmdef`）必须显式开启 **`"noEngineReferences": true`**，由 Unity 编译器直接拦截任何 `UnityEngine`、`UnityEditor`、MonoBehaviour 或 ScriptableObject 引用，保证可被独立 `.NET` 测试项目直接编译运行。
- **编译器与双 `.csproj` 测试结构（避免污染 UPM 包）**：
  - `packages/com.contextisles.domain/` 保持为**纯净 Unity UPM 包**（严禁在其中放置 `.csproj` 或生成 `bin/obj`，防止 `AssemblyInfo.cs` 导致 Unity `CS0579` 重复特性报错）。
  - 独立 **`tests/DomainCompat/ContextIsles.Domain.csproj`** 外部链接编译 `../../packages/com.contextisles.domain/Runtime/**/*.cs`，锁定 **`<TargetFramework>netstandard2.1</TargetFramework>`**、**`<LangVersion>9.0</LangVersion>`** 与 **`<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`**（对齐 Unity 6 默认编译环境；禁用 C# 10+ 语法，`record` / `init` 在 `netstandard2.1` 下缺少 `IsExternalInit`，建议领域层避免使用或提供内部垫片）。
  - **`tests/DomainTests/DomainTests.csproj`** 指向**可执行运行时**（`<TargetFramework>net11.0</TargetFramework>`，对齐本机 `.NET SDK 11.0.101`），通过 `<ProjectReference>` 引用 `../DomainCompat/ContextIsles.Domain.csproj`，绝不绕过 `DomainCompat` 直接编译源码，以防漏掉 Unity 不支持的 API。
- `unity/Assets/_Project/Runtime/` 仅负责表现桥接：物理移动、Animator、Cinemachine、Timeline、Hitbox、VFX、Audio、UI、日常演出/摄影与输入采样。

## 2. 强制自动化验证门禁

- **领域层每次改动后**必须先编译领域库，再执行测试：
  ```bash
  dotnet build tests/DomainCompat/ContextIsles.Domain.csproj && \
  dotnet test tests/DomainTests/DomainTests.csproj
  ```
  验证**实际执行用例数 > 0 且失败数 == 0**，不得跳过或忽略断言（热运行参考目标 `< 0.5s`，首次还原依赖单独计时）。
- **日常小步迭代与重要里程碑门禁**：日常开发保持快速领域层测试、受影响的核心 EditMode/PlayMode 回归及公开包零受限构建校验；**完整 60 秒 Metal 性能基准、全量重型测试与深度画面复审集中在重要里程碑或重大美术变更节点执行**，减少重复逐帧录制脚本。
- **运行时里程碑门禁**使用 Unity Headless CLI 执行专用 EditMode 与 PlayMode 测试程序集（**不要传 `-quit`**，Unity Test Framework 官方明确 `-runTests` 不支持同时使用 `-quit`）：
  ```bash
  TS="$(date +%Y%m%d-%H%M%S)"
  /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity \
    -batchmode -projectPath unity -runTests -testPlatform EditMode \
    -testResults "assets_staging/editmode-${TS}.xml"
  /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity \
    -batchmode -projectPath unity -runTests -testPlatform PlayMode \
    -testResults "assets_staging/playmode-${TS}.xml"
  ```
  每次使用独立 XML 文件名，校验**本次文件存在、实际执行数 > 0 且失败数为 0**。涉及核心环境或依赖升级时须同步提交 `unity/ProjectSettings/ProjectVersion.txt`、`unity/Packages/manifest.json`、`unity/Packages/packages-lock.json`，并单独记录 `UniVRM` 包版本。

## 3. 代码整洁与解耦纪律

- 显式类型标注优先，避免不必要的 `dynamic` / 隐式魔法字符串；标识符使用强类型常量、枚举或 `StringName`/ID。
- **严禁**使用 `GameObject.Find` 或脆弱的跨层级路径查找；依赖通过 `[SerializeField]` / 构造注入 / 事件总线连接。
- 单个 C# 文件尽量控制在 **~300 行以内**、职责单一；超过阈值应拆分为独立组件（如移动、输入、演出、摄影、UI 桥接分离）。
- 跨模块通信通过强类型事件/接口解耦；`IDialogueProvider` 预留 `v0.1` 本地预设与 `v0.2` 真实 LLM 插槽。

## 4. 时间基准与顿帧铁律

- **普通攻击 / 重击命中**：优先采用**局部顿帧**（仅冻结攻击者与受击者 `Animator.speed = 0f`），保持镜头、刀光粒子和背景流畅。
- **全局慢动作**（极限闪避子弹时间 / Boss 破防特写）：**只能**经由单一 `TimeScaleManager` 优先级通道控制（`HITSTOP > PERFECT_DODGE_SLOWMO > NORMAL`）。
  - `Time.timeScale` **严禁设为 `0f`**（防止除零与状态异常），最低值为 **`0.05f`**。
  - **非缩放真实时间**（`Time.unscaledTime` / `Time.unscaledDeltaTime` / `WaitForSecondsRealtime`）仅用于：输入缓冲（120–180ms）、顿帧与子弹时间的真实持续时长、UI 动画。
  - **缩放游戏时间**（`Time.deltaTime` / `Time.fixedDeltaTime`）用于：蓄力核成熟度、Boss 前摇/破防计时、无敌帧、冷却，保证慢动作期间判定基准一致，不会因极限闪避反而错过黄金接力窗。

## 5. 授权隔离与外部包安全红线

- Unity 必须保持 **`Visible Meta Files`**（`Project Settings > Version Control`）与 **`Force Text`**（`Project Settings > Editor`）。
- **公开工程与本地受限模型/2D 美术解耦**：公开的 `CharacterBaseSO` / `.asset` 只能存放**逻辑 ID** 与 `unity/Assets/AssetsFree/` 内可再分发的占位资源，保证干净克隆可打开、EditMode 零缺失引用；本机完整社区/付费 3D 模型、2D 立绘、纪念插画、动作与音频统一经由 `unity/Assets/AssetsRestricted/` 内的**私有覆盖配置表**按逻辑 ID 替换，不得改动公开场景、公开 `.asset` 或在公开代码/文档中写入个人本机路径。
- **严禁**修改 `.gitignore` 以提交 `unity/Assets/AssetsRestricted/`（含 `.meta`，内分 `CommunityNC/`、`PaidLicensed/`、`FreeLicensed/`）或 `assets_staging/`。
- 任何需要引入新外部资产的操作（3D 模型、独立 2D 原图、衍生插画、动画、音频分别核权），必须先核对其真实二进制元数据与 `LICENSE`/`README` 声明，在台账 `docs/ASSET_LEDGER.md` 中记录来源版本、署名链、AI 生成记录（如适用）、修改说明及“源码可公开 / 免费试玩包可用 / 商用包可用”三列结论；每次对外分享构建前须用 `BuildReport` 核对打包路径并排查 `StreamingAssets` / `Resources/` 自动打包内容。
- 面向未来社区的外部角色包（`Application.persistentDataPath/Packs/`）**严禁**加载不受信任的 C# DLL 或外部 AssetBundle；统一采用**纯数据协议：`manifest.json` + `Vrm10.LoadPathAsync()` 运行时解析 `.vrm` + PNG/OGG + 路径穿越校验**。

## 规划真源文档

改动定位、玩法规则、资产路线或架构边界前，先核对并同步更新 `docs/` 下对应文档：

- `docs/superpowers/specs/2026-12-31-contextisles-companion-world-design.md`（当前核心方向定稿）
- `docs/01-combat-design.md`（保留的可选「算力潮汐」战斗规则真源）
- `docs/02-art-and-assets.md`
- `docs/03-gameplay-loop-and-progression.md`
- `docs/04-architecture-and-ai-workflow.md`
- `docs/05-roadmap-and-milestones.md`
