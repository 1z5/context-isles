# AGENTS.md — ContextIsles AI 结对工程规范

本文件约束 AI 编程代理与人类开发者在本仓库中的协作方式。所有代码修改、架构扩展与资产引入必须遵守以下 5 条硬性规则。

## 1. 纯 C# 领域层隔离（最高优先级）

- 所有核心业务与战斗规则（`TokenPool`、`ContextPayload`、`HandoffResolver`、`EffortTier`、`DamageCalculator`、`PluginStack`、`ModelVariant` 规则、永久养成、世界成长状态机、`SaveSchema`）必须写在 **`packages/com.contextisles.domain/Runtime/`** 中。
- 领域层 `.asmdef`（`packages/com.contextisles.domain/Runtime/ContextIsles.Domain.asmdef`）必须显式开启 **`"noEngineReferences": true`**，由 Unity 编译器直接拦截任何 `UnityEngine`、`UnityEditor`、MonoBehaviour 或 ScriptableObject 引用，保证可被独立 `.NET` 测试项目直接编译运行。
- **编译器与双 `.csproj` 测试结构（避免污染 UPM 包）**：
  - `packages/com.contextisles.domain/` 保持为**纯净 Unity UPM 包**（严禁在其中放置 `.csproj` 或生成 `bin/obj`，防止 `AssemblyInfo.cs` 导致 Unity `CS0579` 重复特性报错）。
  - 独立 **`tests/DomainCompat/ContextIsles.Domain.csproj`** 外部链接编译 `../../packages/com.contextisles.domain/Runtime/**/*.cs`，锁定 **`<TargetFramework>netstandard2.1</TargetFramework>`**、**`<LangVersion>9.0</LangVersion>`** 与 **`<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`**（对齐 Unity 6 默认编译环境；禁用 C# 10+ 语法，`record` / `init` 在 `netstandard2.1` 下缺少 `IsExternalInit`，建议领域层避免使用或提供内部垫片）。
  - **`tests/DomainTests/DomainTests.csproj`** 指向**可执行运行时**（`<TargetFramework>net11.0</TargetFramework>`，对齐本机 `.NET SDK 11.0.101`），通过 `<ProjectReference>` 引用 `../DomainCompat/ContextIsles.Domain.csproj`，绝不绕过 `DomainCompat` 直接编译源码，以防漏掉 Unity 不支持的 API。
- `unity/Assets/_Project/Runtime/` 仅负责表现桥接：物理移动、Animator、Cinemachine、Timeline、Hitbox、VFX、Audio、UI 与输入采样。

## 2. 强制自动化验证门禁

- **领域层每次改动后**必须先编译领域库，再执行测试：
  ```bash
  dotnet build tests/DomainCompat/ContextIsles.Domain.csproj && \
  dotnet test tests/DomainTests/DomainTests.csproj
  ```
  验证**实际执行用例数 > 0 且失败数 == 0**，不得跳过或忽略断言（热运行参考目标 `< 0.5s`，首次还原依赖单独计时）。
- **运行时集成里程碑（M0/M1/M2…）**使用 Unity Headless CLI 执行专用 EditMode 与 PlayMode 测试程序集（**不要传 `-quit`**，Unity Test Framework 官方明确 `-runTests` 不支持同时使用 `-quit`）：
  ```bash
  TS="$(date +%Y%m%d-%H%M%S)"
  /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity \
    -batchmode -projectPath unity -runTests -testPlatform EditMode \
    -testResults "assets_staging/editmode-${TS}.xml"
  /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity \
    -batchmode -projectPath unity -runTests -testPlatform PlayMode \
    -testResults "assets_staging/playmode-${TS}.xml"
  ```
  每次使用独立 XML 文件名，校验**本次文件存在、实际执行数 > 0 且失败数为 0**（首次配置时应故意写入一条失败断言验证门禁确能报错，避免误读旧结果）。M0 测试须覆盖：**私有覆盖表缺项或受限文件不存在时自动回落公开占位模型且零报错、受限目录无残留 `Resources/`、移动跳落、跨帧率（含整除步长如 80Hz）闪避距离一致、镜头防穿墙、跌落复位以及脚底贴地与动画驱动**。M0 跑通后必须提交 `unity/ProjectSettings/ProjectVersion.txt`、`unity/Packages/manifest.json`、`unity/Packages/packages-lock.json`，并单独记录 `UniVRM` 包版本。

## 3. 代码整洁与解耦纪律

- 显式类型标注优先，避免不必要的 `dynamic` / 隐式魔法字符串；标识符使用强类型常量、枚举或 `StringName`/ID。
- **严禁**使用 `GameObject.Find` 或脆弱的跨层级路径查找；依赖通过 `[SerializeField]` / 构造注入 / 事件总线连接。
- 单个 C# 文件尽量控制在 **~300 行以内**、职责单一；超过阈值应拆分为独立组件（如移动、输入、受击、VFX 桥接分离）。
- 跨模块通信通过强类型事件/接口解耦；`IDialogueProvider` 预留 `v0.1` 本地预设与 `v0.2` 真实 LLM 插槽。

## 4. 时间基准与顿帧铁律

- **普通攻击 / 重击命中**：优先采用**局部顿帧**（仅冻结攻击者与受击者 `Animator.speed = 0f`），保持镜头、刀光粒子和背景流畅。
- **全局慢动作**（极限闪避子弹时间 / Boss 破防特写）：**只能**经由单一 `TimeScaleManager` 优先级通道控制（`HITSTOP > PERFECT_DODGE_SLOWMO > NORMAL`）。
  - `Time.timeScale` **严禁设为 `0f`**（防止除零与状态异常），最低值为 **`0.05f`**。
  - **非缩放真实时间**（`Time.unscaledTime` / `Time.unscaledDeltaTime` / `WaitForSecondsRealtime`）仅用于：输入缓冲（120–180ms）、顿帧与子弹时间的真实持续时长、UI 动画。
  - **缩放游戏时间**（`Time.deltaTime` / `Time.fixedDeltaTime`）用于：蓄力核成熟度、Boss 前摇/破防计时、无敌帧、冷却，保证慢动作期间判定基准一致，不会因极限闪避反而错过黄金接力窗。

## 5. 授权隔离与外部包安全红线

- Unity 必须保持 **`Visible Meta Files`**（`Project Settings > Version Control`）与 **`Force Text`**（`Project Settings > Editor`）。
- **公开工程与本地受限模型解耦**：公开的 `CharacterBaseSO` / `.asset` 只能存放**逻辑 ID** 与 `unity/Assets/AssetsFree/` 内可再分发的占位资源，保证干净克隆可打开、EditMode 零缺失引用；本机完整社区/付费模型、动作与材质统一经由 `unity/Assets/AssetsRestricted/` 内的**私有覆盖配置表**按逻辑 ID 替换，不得改动公开场景或公开 `.asset`。
- **严禁**修改 `.gitignore` 以提交 `unity/Assets/AssetsRestricted/`（含 `.meta`，内分 `CommunityNC/`、`PaidLicensed/`、`FreeLicensed/`）或 `assets_staging/`。
- 任何需要引入新外部资产的操作，必须先核对其真实二进制元数据与 `LICENSE`/`README` 声明，在台账中记录来源版本、署名链、修改说明及“源码可公开 / 免费试玩包可用 / 商用包可用”三列结论；每次对外分享构建前须用 `BuildReport` 核对打包路径并排查 `StreamingAssets` / `Resources/` 自动打包内容。
- 面向未来社区的外部角色包（`Application.persistentDataPath/Packs/`）**严禁**加载不受信任的 C# DLL 或外部 AssetBundle；统一采用**纯数据协议：`manifest.json` + `Vrm10.LoadPathAsync()` 运行时解析 `.vrm` + PNG/OGG + 路径穿越校验**。

## 规划真源文档

改动玩法数值、资产路线或架构边界前，先核对并同步更新 `docs/` 下对应文档：

- `docs/01-combat-design.md`
- `docs/02-art-and-assets.md`
- `docs/03-gameplay-loop-and-progression.md`
- `docs/04-architecture-and-ai-workflow.md`
- `docs/05-roadmap-and-milestones.md`
