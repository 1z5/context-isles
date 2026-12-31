# ContextIsles（暂定中文代号：《算力群岛》）

[![Domain CI](https://github.com/1z5/context-isles/actions/workflows/domain-ci.yml/badge.svg)](https://github.com/1z5/context-isles/actions/workflows/domain-ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

> **当前状态**：基础工程与可选战斗闭环 `M0–M3.10d.1` 已就绪（基线提交 `5cacc4a`：Domain `69/69`、EditMode `21/21`、PlayMode `104/104`、`Public` `RestrictedAssets=0 / VRM=0 / Mixamo=0`、`MainIsland` 60 秒双角色 1080p Apple M5 Metal 基准 **`261.83 FPS / P95 5.492ms / 1% low 166.90 FPS / 0 掉落 / 0 errorShader`**）。2026-12-31 起正式进入 **Phase C《鲸潮观测站 · 顺风的下午》**（先从最早可试玩的 `C1a` 起步），原 **M4 战斗扩展无限期冻结**（详见 [docs/05-roadmap-and-milestones.md](docs/05-roadmap-and-milestones.md)）。
>
> **授权说明**：`ContextIsles` 为当前开发代号（目录名与 C# 根命名空间），与未来正式对外产品名解耦。本仓库 [MIT License](LICENSE) **仅覆盖自有源码、脚本、着色器与原创规划文档**；社区 AI 娘角色形象与同人设定（如溟月 / `@上善无形`、`@ZipZipPipe`、`@ニケ` 等）及本地受限模型/立绘/动作**不随 MIT 授权**，详见 [NOTICE](NOTICE) 与 [ASSET_LEDGER.md](docs/ASSET_LEDGER.md)。

一个面向个人长期打磨、基于 **Unity 6 LTS（URP / C#）** 构建的 **「可以走进去的 AI 娘二次元同人世界」**——长期体验目标是让人感觉走进了一部可以自由操控角色的二次元动画。

## 核心体验一览

- **独立居民与自由操控**：每位 AI 娘都是岛上独立存在的居民；默认第三人称自由操控（跑、跳、滑翔），可无瞬移转移控制权与镜头、邀她结伴散步，或随时切入「自由观察模式」欣赏她们的自主生活与摄影。
- **3D 实机番剧 + 2D 精选收藏**：双人日常与小剧场以 3D 实机演出、微表情与编排镜头为主舞台；2D 半身立绘服务单人营地交谈，高质量 2D 插画聚焦于共同回忆纪念 CG、角色档案与手账相册。
- **首发双人组**：DeepSeek 蓝鲸娘 × Claude 大小姐（架构支持未来继续邀请更多社区 AI 娘入住）。
- **保留的可选冒险玩法**：完整保留既有「算力潮汐」动作战斗闭环（`TokenPool`、上下文接力 `R`、`EffortTier` 蓄力、`OOM 构造体` Boss 与 6 件提示词插件），位于营地蓝柱锚点按需开启，不绑架日常体验与内容解锁。

## 仓库目录规划

```text
context-isles/
├── docs/                                # 规划与设计规范
│   ├── superpowers/specs/               # 2026-12-31 companion-world 正式设计定稿
│   ├── superpowers/plans/               # Phase C 实施计划（C1a → C1b → C2 → C3）
│   ├── 01-combat-design.md              # 保留的可选战斗规则 v1.7
│   ├── 02-art-and-assets.md             # 美术、角色与素材方案 v2.0
│   ├── 03-gameplay-loop-and-progression.md # 主体验循环、日常世界与可选冒险 v2.0
│   ├── 04-architecture-and-ai-workflow.md  # Unity 6 工程架构与 AI 结对规范 v2.3
│   └── 05-roadmap-and-milestones.md     # 路线图与里程碑（Phase C）v4.0
├── packages/com.contextisles.domain/    # 纯 C# 领域逻辑本地 UPM 包（零 UnityEngine 依赖，无 .csproj）
├── tests/
│   ├── DomainCompat/                    # ContextIsles.Domain.csproj（netstandard2.1 + C# 9.0 编译门禁）
│   └── DomainTests/                     # net11.0，ProjectReference 引用 DomainCompat
├── unity/                               # Unity 6.7 LTS URP 工程根目录
├── AGENTS.md                            # 产品北极星、多渠道素材原则与工程硬性守则
├── .gitignore                           # 三层授权硬隔离规则
└── .gitattributes                       # 统一 LF 换行
```

## 三层资产与授权隔离原则

1. **自有代码层（可公开）**：`packages/com.contextisles.domain/`、`tests/`、`unity/Assets/_Project/` 下的原创代码、Shader、配置与文档。
2. **开源/免费资产层（可公开）**：`unity/Assets/AssetsFree/`，仅存放 CC0 / MIT 等允许公开再分发的资产（含 Quaternius 精选自然/营地道具及原创 Blender 网格）。
3. **受限资产层（强制 `.gitignore`，严禁入库）**：`unity/Assets/AssetsRestricted/`（含对应 `.meta`，内分 `CommunityNC/`、`PaidLicensed/`、`FreeLicensed/`）与临时工作区 `assets_staging/`。3D 模型、独立 2D 立绘与衍生插画均须分别独立核权并登记 `docs/ASSET_LEDGER.md`。未来若商业化，须独立替换完整角色 IP 与授权链。

## macOS（Apple Silicon ARM64）环境与验证命令

- 基础工具：`brew install --cask unity-hub dotnet-sdk blender`，通过 Unity Hub 安装 **Unity 6 LTS（`6000.7.1f1`，ARM64）**，OpenUPM 已锁定 `com.vrmc.vrm 0.131.5` 与 `jp.lilxyzw.liltoon 2.4.1`。
- 保持 `Visible Meta Files`（`Project Settings > Version Control`）与 `Force Text`（`Project Settings > Editor`）。
- 一键全量门禁：`./tools/verify_all.sh`（加 `--metal` 跑 60s 1080p 真 Metal 基准；日常小步迭代优先跑快速回归，完整 Metal 基准集中在关键里程碑或重大美术变更节点）。
- 纯 C# 领域测试：`dotnet build tests/DomainCompat/ContextIsles.Domain.csproj && dotnet test tests/DomainTests/DomainTests.csproj`（当前 **`69/69`**）。
- Unity 无头测试（不带 `-quit`）：`-testPlatform EditMode`（当前 **`21/21`**）与 `-testPlatform PlayMode`（当前 **`104/104`**）。
- macOS 构建菜单（`ContextIsles/Build/`）：`Public` / `PublicMainIsland`（强制零受限资产）；`LocalDev MainIsland`（注入本地模型/立绘覆盖表并在 `finally` 自动清理暂存目录）。
