# AGENTS.md — ContextIsles AI 结对工程规范

本文件约束 AI 编程代理与人类开发者在本仓库中的协作方式。所有代码修改、架构扩展与资产引入必须遵守以下 5 条硬性规则。

## 1. 纯 C# 领域层隔离（最高优先级）

- 所有核心业务与战斗规则（`TokenPool`、`ContextPayload`、`HandoffResolver`、`EffortTier`、`DamageCalculator`、`PluginStack`、`ModelVariant` 规则、永久养成、世界成长状态机、`SaveSchema`）必须写在 **`packages/com.contextisles.domain/Runtime/`** 中。
- 领域层 `.asmdef`（`packages/com.contextisles.domain/Runtime/ContextIsles.Domain.asmdef`）必须显式开启 **`"noEngineReferences": true`**，由 Unity 编译器直接拦截任何 `UnityEngine`、`UnityEditor`、MonoBehaviour 或 ScriptableObject 引用，保证可被独立 `.NET` 测试项目直接编译运行。
- **编译器与目标框架对齐**：领域层代码须兼容 Unity 6 默认的 **`netstandard2.1` + `LangVersion 9.0`**（禁用 C# 10+ 语法；`record` / `init` 属性在 `netstandard2.1` 下缺少 `IsExternalInit`，建议在领域层避免使用或统一提供内部垫片），并在 `Domain` / `DomainTests` 编译目标中强制校验，防止出现“`dotnet test` 通过、Unity 编译报错”。
- `unity/Assets/_Project/Runtime/` 仅负责表现桥接：物理移动、Animator、Cinemachine、Timeline、Hitbox、VFX、Audio、UI 与输入采样。

## 2. 强制自动化验证门禁

- **领域层每次改动后**必须执行：
  ```bash
  dotnet test tests/DomainTests/DomainTests.csproj
  ```
  要求毫秒级通过、**实际执行用例数 > 0 且失败数 == 0**，不得跳过或忽略断言。
- **运行时集成里程碑（M0/M1/M2…）**使用 Unity Headless CLI 执行 EditMode 验证：
  ```bash
  /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity \
    -batchmode -projectPath unity -runTests -testPlatform EditMode \
    -testResults test-results-editmode.xml -quit
  ```
  验证 `ScriptableObject` 配置完整性、引用非空与场景加载无报错。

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

- Unity 必须保持 **`Visible Meta Files`** 与 **`Force Text`**。
- **严禁**修改 `.gitignore` 以提交 `unity/Assets/AssetsRestricted/`（含 `.meta`）或 `assets_staging/` 中的任何社区 NC / 付费授权资产。
- 任何需要引入新外部资产的操作，必须先核对其真实二进制元数据与 `LICENSE`/`README` 声明，在对应目录记录来源与署名链。
- 面向未来社区的外部角色包（`Application.persistentDataPath/Packs/`）**严禁**加载不受信任的 C# DLL 或外部 AssetBundle；统一采用**纯数据协议：`manifest.json` + `Vrm10.LoadPathAsync()` 运行时解析 `.vrm` + PNG/OGG + 路径穿越校验**。

## 规划真源文档

改动玩法数值、资产路线或架构边界前，先核对并同步更新 `docs/` 下对应文档：

- `docs/01-combat-design.md`
- `docs/02-art-and-assets.md`
- `docs/03-gameplay-loop-and-progression.md`
- `docs/04-architecture-and-ai-workflow.md`
- `docs/05-roadmap-and-milestones.md`
