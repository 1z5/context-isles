# 05 · 路线图与里程碑（v4.0 · Phase C 日常同伴世界 · 2026-12-31 修订）

> **战略转向（2026-12-31 正式定稿）**：本项目已从“以 ARPG 战斗为核心的 M4 扩建”正式切换至 **Phase C：「可以走进去的 AI 娘二次元同人世界」**（详见 [2026-12-31-contextisles-companion-world-design.md](superpowers/specs/2026-12-31-contextisles-companion-world-design.md)）。
>
> **M4 战斗扩展状态**：**无限期冻结（移除原“M3.10 战斗切片验收后自动解冻 M4”条件）**；何时恢复战斗插件、成长树或多型号变身扩展，由项目所有者另行决定。

## 一、当前主线：Phase C（DeepSeek × Claude 双人生活切片《顺风的下午》）

采用**小步迭代、尽早实机体验、持续自主推进**的节奏。每个有独立体验价值的小阶段均交付 4 样：① **可直接双击启动的 macOS 本地试玩包**；② 简明更新说明；③ 建议亲自体验的场景和操作；④ 当前已知问题及后续打算。**工程验证通过与真人审美体验验收分开记录。**

| 阶段 | 优先交付 | 核心工程验证 | 真人试玩与审美关注点 |
| --- | --- | --- | --- |
| **`C1a`**（最早可试玩） | 干净日常主岛（隐去战斗杂项、暂停结晶提示与自动战报）、双角色独立存在、无瞬移平滑切人（切至阅读态 Claude 保持阅读至主动移动）、基础邀请同行与 `CampCasual <-> TideActive` 快照恢复 | 领域单测 + 独立实体/阅读态保留/同行保留/潮汐恢复核心 PlayMode 回归 + 公开包零受限构建 | **单纯和她一起散步是否舒服、有趣** |
| **`C1b`**（**关键角色模型复审节点**） | ~20 秒无需按键的阅读偷看分享互动、注视微表情、自由观察模式（`[V]`）、基础摄影（`[P]` / `[H]` / `[T]` 黄昏预览）、日常动作接入、DeepSeek 发色微调、真实治愈 BGM 与风声/翻书/快门音效 | 自由观察与拍照 PNG 落盘回归 + 既有战斗回归 + 资产台账独立核权登记 | 能否感受到两人性格与生命感；**重点按 6 项标准评估 DeepSeek / Claude 模型质量，决定是否提前升级 Claude 模型** |
| **`C2`** | 纯 C# `Companion/` 领域层与 `SaveData` v2 兼容迁移、完整双视角邀请（`immediate` vs `finish_page`）、2～3 处可选地标拌嘴、草坡鲸鱼云 3D 番剧多机位小剧场、命名与留影停顿（取消不覆写记忆） | `dotnet test`（剧本分支、v1→v2 迁移、写保护、取消保护）+ 小剧场与自由同行 PlayMode 回归 | 是否出现值得记住、想要截图的瞬间 |
| **`C3`** | DeepSeek 2D 立绘对称补齐、《顺风的下午》专属 2D 共同回忆纪念插画（候选底稿挑选→精修）、观测站手账（`[J]`：3D 实拍相册 / 2D 纪念画 / 双角色档案）、营地桌摆件（未拍照不虚构）与跨次记忆回调台词 | 全量里程碑复核（Domain + EditMode + PlayMode + 公开包零受限 + 60 秒 1080p Metal 基准与关键画面复审） | **第二次打开游戏时，能否感到这个世界记得我** |

### 长期演进方向（Phase C 验证后按兴趣开启）
- 真实 LLM 自由对话与长期记忆（接入 `IDialogueProvider` 插槽）
- 迎入第 3～N 位社区 AI 娘（Gemini、GPT、Grok、Kimi 等）形成更热闹的群像小世界
- 更多营地短剧场合集与多时段生活（晴空午后 / 落日黄昏 / 极光夜空）
- 按 C1b 复审结果决定是否重做/升级 Claude 3D 模型、引入精品动作包或逐步推进换装/家园布置
- 可选战斗系统（M4）仅在项目所有者明确重启时解冻

---

## 二、已完成的工程与原型基线（`M0`–`M3.10d.1` · 基线提交 `5cacc4a`）

以下前期里程碑资产（Unity 6 URP 渲染、鲸潮观测站地形、纯 C# 领域层、双人 VRM/`lilToon` 与完整可选战斗闭环）全部保留为 Phase C 的坚实底座：

- [x] **M0 · 精品地基与双人形验证**（`1f4bd39`..`878fb04`）：Unity `6000.7.1f1` / URP `17.7.0` / `UniVRM 0.131.5` / `lilToon 2.4.1`；纯 C# `com.contextisles.domain` + `DomainCompat`（`netstandard2.1` / C# 9.0）；公开/本地受限物理隔离与 `1920×1080` Apple M5 Metal 60s 基准 **`414.38 FPS`**（`errorShader=0`）。
- [x] **M1 · `v0.0.1` 战斗原型与双轨破防**（`0ca47e5`..`6a0770f`）：`CombatSandbox.unity`、双向上下文接力、`2.8s` 默认金光预警、`Stagger / OverloadBreak` 双轨破防、局部顿帧与 `LocalPresetDialogueProvider`（`45/45` Domain、`35/35` PlayMode）。
- [x] **M2 · `v0.0.5` 浮空主岛闭环**（tag `v0.0.5`）：`MainIsland.unity` 5 层地形、6 件机制改造型插件、`SaveService` 幂等原子 `save.json`、断桥永久修复与 Metal 60s 基准 **`463.73 FPS`**（`50/50` Domain、`11/11` EditMode、`38/38` PlayMode）。
- [x] **M3（M3a / M3b / M3.5–M3.9）· 去灰盒、大招演出与 Blender 3D 资产**：原创 URP 17 HLSL 天空极光/地面/水体/全息/蓝鲸/月牙着色器、双角色 `lilToon` 迁移、Cinemachine 3 + Timeline Q 大招演出、可步行坡道与 3D 垂直战斗隔离、`[F7]` 实验工坊、29 份原创 MIT Blender 3D 网格与公开包二次元回退人偶。
- [x] **M3.10a · 首击可读性、敌人卡通受光与音画同步**（`38e52ca`、`4e31a18`）：细剑真刃尖拖尾与月牙剑气、流动水线与镂空波纹、`StylizedEnemyToon`、统一 `CombatActionPromptResolver` 及零卡顿延后静帧队列（黄金接力偏差收敛至 `+16.2ms / 0.49` 帧）。
- [x] **M3.10b · 「鲸潮观测站」构图与下坡跳跃修复**（`478dc60`、`ef08df1`）：`$0` 合入 Quaternius CC0 自然/营地道具 + 13 份原创 MIT 观测站/岩壁/破碎星环网格；`ThirdPersonMover` 根治 `26.6°` 下坡按 `Space` 误滑翔（30/60/120 Hz 全 `4/4`），60s Metal 基准 **`232.20 FPS`**。
- [x] **M3.10c · 营地见面表演、微表情与 2D/3D 双轨接口**（`291770a`）：`CharacterEmotion` 领域枚举、`lilToon` 深海/Claude 面容精修、独立于 HUD 的 `CharacterExpressionController` 表情/口型/切人防残留、手持手账 `0.45s` 错拍抬眼放书表演，60s Metal 基准 **`195.59 FPS`**。
- [x] **M3.10d.1 · Claude 营地 2D 半身立绘 A/B 对照与独立复审清零**（**已提交推送 `5cacc4a`**）：确认方案 B 立绘方向（保留 A 版回落）、松 `W` 同帧按 `F` 防滑行误关（30/60/120 Hz 全稳）、三宽度等比像素缩放（`1.000`）、主动交谈/自动返营彻底分流、击杀施法前移计数与多行向上增长紧凑字幕、零个人路径隐私清理与独立打包暂存；Domain **`69/69`**、EditMode **`21/21`**、PlayMode **`104/104`**（含 8/8 `Audit*`）、`Public` `RestrictedAssets=0`、`LocalDevMainIsland` 60s Metal 基准 **`261.83 FPS`（`P95 = 5.492ms / 1% low = 166.90 FPS / 0 掉落 / 0 errorShader`）**。
- [ ] *历史归档备注*：[docs/playtest/M1.md](playtest/M1.md) 战斗体验主观表随战斗退居可选模式而保留归档，不再阻塞 Phase C 推进；后续真人试玩重心转至 Phase C《顺风的下午》核心体验六问。
