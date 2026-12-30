# 05 · 质量门禁驱动路线图（M0–M5 · v3.1 · 2026-12-28 修订）

> 本项目不设死板周数截止线，采用 **「质量门禁驱动 + 慢工出细活 + 人机结对教学」** 推进。只保留一条专业防返工纪律：**M0–M2 先用灰盒/占位验证玩法与手感，M3–M5 再放开手脚死磕精品美术与演出。**

## 一、三个可独立停靠的版本节点（降低体量压力）

| 版本节点 | 对应里程碑 | 可独立交付成果 |
| --- | --- | --- |
| **`v0.0.1` 战斗原型** | M0–M1 | 两位 AI 娘、一座竞技场、会金光蓄力与位移的 Boss、双向接力 + 几句黄金接力/战绩预设台词 |
| **`v0.0.5` 可玩 Demo** | M2 | 灰盒主岛、完整出征（最短路线保底 3 插件）、6 个核心插件、1 处永久断桥变化与回营战绩吐槽（可直接发朋友试玩） |
| **`v0.1` 个人代表作** | M3–M5 | 精品角色、正式立体主岛、营地生活、完整构筑、多型号变身与大招演出 |

## 二、人机结对总原则

- **AI 主导全包（高效产能）**：纯 C# 领域架构、战斗/构筑/存档逻辑、`dotnet test` 与 Unity EditMode 单测、控制器与 Bridge 脚本、基础 Shader、UI 逻辑、报错诊断与文档维护。
- **AI 手把手带教、人类亲手把关（突破品质上限 + 掌握新技术）**：Blender 清理与权重修补、面部法线平滑 / SDF 阴影、`lilToon` 调参、Animator 混合树与关键帧事件、Timeline 大招运镜、Terrain 雕刻与全局打光、最终手感验收。

## 三、M0–M5 质量门禁一览

| 里程碑 | AI 全包部分 | 人类亲手把关 / 带教学习部分 | 唯一过关标准（满意再进下一关） |
| --- | --- | --- | --- |
| **M0 · 精品地基与颜值验证** | 创建 `com.contextisles.domain`、`tests/DomainCompat/ContextIsles.Domain.csproj` 与 `tests/DomainTests`（跑通 `dotnet test`）；搭建 `TimeScaleManager`、第三人称控制器、`Input System`、防穿墙环绕镜头 `SimpleOrbitCameraRig`（`EventBus` 与 `Cinemachine 3` 战斗/锁敌镜头于 M1 接入）、公开/本机双构建工具与 EditMode/PlayMode 测试程序集 | ① 安装 Unity 6 LTS（ARM64，6.3 LTS 或 6.7 LTS）、OpenUPM 安装 `UniVRM` 与 `lilToon`；② 导入 `DeepSeek-chan.vrm`（走私有覆盖表）与 1 小时自捏 VRoid 占位 Claude 进 `ScaleCalibration` 校准室；③ 基础套用 `lilToon`、校验 **`Vrm10Instance` 下 `VRM10SpringBoneJoint` / `VRM10SpringBoneCollider`** 与 Humanoid 动作重定向 | **见下方 M0 客观退出清单**（勾满即进 M1；精调 `lilToon` 光影与面部 SDF 阴影统一押后至 M3！） |
| **M1 · 独门战斗与 Boss 博弈** | **首轮收窄**：1 间竞技场 + 双人双向接力 + `Low`/`Medium` + 1 个会金光蓄力与位移的敌人（`Max` 参数补全前移出首轮）+ 提前植入几句**黄金接力与战绩预设台词**（`IDialogueProvider` 本地预设）；随后扩展 `High`、完整 4 招两阶段 Boss 与全套 `dotnet test` | ① 配置 Animator 混合树、上下半身 `Avatar Mask` 遮罩及攻击关键帧事件（判定帧/局部顿帧/刀光）；② 对照测试 `2.5s` / `2.8s` 金光窗口，记录实机手感并微调 `ScriptableObject` 参数 | **零奖励情况下**，你愿意反复挑战 Boss，能清晰体会“自然爆 vs `R` 截断打断 vs 追踪弹幕”的策略爽感与角色个性 |
| **M2 · 最小完整闭环（`v0.0.5` 可玩 Demo）** | 营地潮汐双态切换、据点刷怪（据点 1/2 + 塔前固定保底 3 插件、可选精英第 4 插件，灰盒斜坡替代风场/宝箱）、6 核心插件、结算卡、带 `expedition_id` 幂等防重的原子 `save.json` 存档；**提前借用 M4 断桥修复变化 + M5 一句回营战绩反馈** | 完整体验两局 10～15 分钟流程，观察第二局从新断桥出发是否愿意主动再开一局 | **端到端跑通单局闭环并可交付朋友试玩**（过此门禁后再决定是否按需采购付费动作包/VFX 并全面升级美术） |
| **M3 · 高颜值主岛、终版角色 & 大招演出** | **M3a（先脱灰盒）**：滑翔与气流、地形/草海/水体/天空光影与风格化怪物轮廓、`lilToon` 双角色基础迁移、14 组真 SFX + 2 首 BGM + 子弹时间 AudioMixer 滤波（**绝不混入 M4 的 12 插件/多型号/成长树**）；**M3b**：大招 Timeline 触发桥接与 Cinemachine 3 运镜 | ① **M3a 完成后先做 10 分钟真人轻试玩**并补填 [M1.md](playtest/M1.md) 体验项（验证底盘手感无硬伤再进重美术）；② **M3b 学 Blender 核心 20%**：精修终版 Claude 大小姐模型（权重、面部法线平滑/SDF 阴影）与 Timeline Q 大招特写运镜 | M3a 脱灰盒后轻试玩通过且视觉舒适；M3b 逛岛拍照与释放 Q 大招特写都让你忍不住录屏分享 |
| **M4 · 流派构筑、多型号变身 & 世界成长** | 完整 12 插件三大流派 + `EffortTier` 协同插件、永久成长树、`ModelVariantSO` 多型号切换、4 项主岛世界成长持久化 | 亲手为解锁的第二型号（如 `DeepSeek-V3` / `Claude-Haiku`）搭配材质发光纹路与骨骼光环/武器挂件，做出真正的“变身质感” | 连续开 3 局构筑套路截然不同；解锁新型号有质变爽感；主岛肉眼可见随通关“长成自己的家” |
| **M5 · 营地灵魂与 v0.1 精品封版** | 营地 NPC 行为状态机、`IDialogueProvider` 本地预设吐槽与战绩语录、拍照模式 UI、设置页（含震屏开关）与 Profiler 性能排查 | 精选配置 14 组高质感 SFX + 2 首循环 BGM，调校 AudioMixer 子弹时间低通滤波，精修后处理 Bloom 与整体视听节奏 | 达到自己愿意作为**个人代表作门面**展示的完成度，正式封版 v0.1！（随后从容演进 v0.2：接真实 LLM、扩充新 AI 娘/新型号与新岛屿） |

## 四、M0 客观退出清单（防在 M0 过度打磨）

> **退出纪律**：精调 `lilToon` 细腻光影与面部 SDF 阴影统一押后至 **M3**；M0 勾选完下列条目后**立刻进入 M1 验证核心战斗手感**。

- [x] `DeepSeek-chan.vrm` 与自捏 VRoid 占位 `ClaudePlaceholder.vrm` 零报错导入（并确认公开工程干净克隆零缺失引用、公开包 `RestrictedAssets=0 / errorShaderCount=0`）
- [x] `Vrm10Instance` 下 `VRM10SpringBoneJoint` 与 `VRM10SpringBoneCollider` 接入通过（蓝鲸娘 167 关节 / 11 碰撞体；Claude 占位 182 关节 / 28 碰撞体）*(注：真机大幅跑跳下双衣物理细节仍随 M1 手感持续打磨)*
- [x] `ScaleCalibration` 校准 `1.56m / 1.65m` 身高与精确网格脚底贴地、正朝向通过
- [x] Humanoid 跑 / 跳 / 闪避与环绕镜头操作顺畅（双角色复用 Mixamo 5 动作、30/60/80/120Hz 闪避一致、连闪零滞后翻滚、防穿墙镜头与 `1`/`2` 键实时切人全部通过 PlayMode 回归）
- [x] 基础 `lilToon` 着色器零粉红验证通过（当前通过场景探针验证 URP 独立包无粉红，两位 VRM 暂保持原生 `MToon10`，精细材质迁移留待 M3）；**使用 macOS 本机开发独立构建（`ContextIslesLocalDev.app`）在 `1920×1080` 物理像素窗口、关闭 VSync（`targetFrameRate = -1`）、Apple M5 Metal 下预热 5 秒后按固定双人轮切路线（蓝鲸娘 30s + Claude 30s，0 次掉落复位，4 次切人峰值 6.114ms）连续运行 `60 秒`（24,863 帧），实测平均 `414.38 FPS`、`P95 = 3.740ms`（≤ 16.7ms）、`1% low = 97.81 FPS`（≥ 50fps）、累计 `errorShaderCount = 0`，并通过 `tools/check_m0_player.py` 双人形严检**
- [x] `tests/DomainCompat/ContextIsles.Domain.csproj`（`netstandard2.1` + `C# 9.0`）编译 + `tests/DomainTests/DomainTests.csproj` 战斗用例全绿（`37/37`），且 **EditMode（`9/9`）与 PlayMode（`9/9`）无头测试（不带 `-quit`、独立 XML、执行数 `> 0`、失败 `0`，覆盖覆盖表回落、双人形切人、连闪时序与 65 秒路线零掉落）** 通过
- [x] 提交 `unity/ProjectSettings/ProjectVersion.txt`、`unity/Packages/manifest.json`、`unity/Packages/packages-lock.json` 并记录实际 `UniVRM` 包版本（`com.vrmc.vrm 0.131.5`）

## 五、当前 M0 起步清单（✅ 已达 M0 退出门槛，准备进入 M1）

- [x] 选定代号 `ContextIsles` 与仓库位置 `~/dev/context-isles`
- [x] 完成 Git 初始化、三层授权 `.gitignore`、`.gitattributes`、`README.md`、`AGENTS.md` 与 5 份规划文档（含多轮评审修订冻结）
- [x] 安装 macOS 基础工具：`.NET SDK 11.0.101`、`Unity Hub 4.0.4`、`Blender 5.2.6 LTS`、`VRoid Studio`
- [x] 在 Unity Hub 安装 Unity 6 LTS（ARM64，`6000.7.1f1`）
- [x] 在 Unity Hub 创建 URP 工程至 `~/dev/context-isles/unity`
- [x] 安装 **`UniVRM` (`com.vrmc.vrm 0.131.5`)**、**`lilToon` (`jp.lilxyzw.liltoon 2.4.1`)**、**`Cinemachine 6.7.0`**、**`Timeline 6.7.0`**、**`Test Framework 1.9.0`**（`Input System 6.7.0` 随模板内置）
- [x] 创建 `packages/com.contextisles.domain/`、`tests/DomainCompat/ContextIsles.Domain.csproj` 与 `tests/DomainTests/` 并跑通 `dotnet test`（`37/37`，含计时、回蓝防重与同场 ID 唯一性回归）
- [x] `DeepSeek-chan.vrm`、`ClaudePlaceholder.vrm` 与 Mixamo 5 个基础移动动画（`Idle/Run/Jump/Fall/Dodge`）导入 `AssetsRestricted/` 私有覆盖层，搭建 `ScaleCalibration` / `M0Playground`、公开/本机双构建闸门并跑通 EditMode（`9/9`）、PlayMode（`9/9`）与双人形 1080p 60 秒 Metal 基准实测

## 六、M1（`v0.0.1` 战斗原型）首轮实施进度

- [x] 纯 C# 领域层扩展 `CombatDamageCalculator`（防 `Low → R → Q` 退化伤害阶梯）与 `IDialogueProvider` / `LocalPresetDialogueProvider`（`dotnet test` **41/41**）
- [x] 搭建 `CombatEventBus`、`CombatInputBuffer`（150ms 非缩放输入缓冲）、`CombatEncounterController` / `CombatActionExecutor` / `CombatOrbVisualTracker`、`BossHallucinationController`（红光重击 / 2.5s & 2.8s `F8` 对照金光蓄力 / 瞬移拉远 / 常规削韧破防）与中文 `CombatHudController`
- [x] 解绑左键普攻（战斗场进场自动锁鼠标、`Alt` 锁/放、`Tab` 锁定 Boss、中键保留自由视角、`F9` 震屏开关），生成公开场景 `CombatSandbox.unity`（含双掩体柱）并支持 `F6` 与 `M0Playground` 热切换
- [x] 跑通 **EditMode（10/10）**、**PlayMode（13/13，含 4 项 M1 战斗闭环测试）**、公开包（`RestrictedAssets=0`、`Warnings=3`）与直进战斗场的 **`ContextIslesCombatDemo.app`**
- [x] **M1 评审修复**：Claude E/Q 射程（8m/9m）与水核爆炸半径（4m）判定；Boss 瞬移改为相对玩家拉远；金光预警圈与真实伤害半径（13m）一致；DeepSeek Q 的领域推迟到 M2（不再抢占水核接力资格）；长按 E 改用真实时间并对齐领域层门槛（0.45s/1.0s）；F5 硬重置 Token；拆分战斗编排器（输入/受击/接力），掩体改为 `CombatCover` 组件，`dotnet test` **42/42**、EditMode **10/10**、PlayMode **23/23**
- [x] **战斗动作**：接入 Mixamo 三段近战（Claude）与单手/双手施法（DeepSeek），按手部峰值速度自动定位出招帧，出招在按键后约 0.11–0.18s 命中，移动可取消收招
- [x] **M1 帧级深审修复**：`R` 重构截断改为碰撞安全瞬移至 Boss 身前（解决 Boss 瞬移 `13m` 后 `R 破防 → Q` 放不出与隔空劈核）；普攻对齐出招帧（`0.11–0.14s`）落地伤害/刀光/局部顿帧并在命中帧复测吸附后距离，消除第 0 帧冻起手与 `4.5–6.0m` 空刀，支持命中后移动取消与 `1`/`2` 切人取消；`VFX` 碰撞体立即禁用消除相机单帧闪缩；`F5` 销毁在飞追踪导弹；追踪弹命中一次性返还小额 Token；切人取消 `E` 蓄力防串台；台词按在场角色匹配且修复黄金接力斩杀/破防覆盖；macOS 失焦后左键自动回锁鼠标；`MixamoCombatLayerBuilder` 改用独立 `PreviewScene` 采样；`dotnet test` **44/44**、EditMode **10/10**、PlayMode **29/29**
- [x] **M1 博弈重调、可读性升级与时序 Bug 清零**：修复局部顿帧期 `F5` 动画卡死、水核同帧到期与 `R` 顺序颠倒、精确 `0.45s/1.00s` 按 `E` 少计释放帧、Claude `E` 斩杀留标记及公开空缓存测试超时；Boss 调至 `3600 HP / 220 韧性`、新增距离感知闪现开场与**双轨破防**（常规破韧失衡 `2.5s / 1.25x` vs 金光打断过载破防 `5.0s / 1.55x`）；默认金光改为 `2.8s`（`F8` 切 `2.5s` 挑战）并解耦黄金接力与打断文案；预警圈升级为半透明填充 + 外框 + 扩展倒计时环、Boss 本体高对比配色、1080p 无裁切 HUD 与零依赖程序化黄金窗/破防提示音；`dotnet test` **45/45**、EditMode **10/10**、PlayMode **35/35**
- [x] **阻断级烟测（已完成 · 2026-12-27）**：由 45→50 项领域单测、35→38 项 PlayMode 与实机金光/黄金窗 1080p 截图核验替代，确认无卡死、无时序 Bug、预警清晰
- [ ] **体验与乐趣验收（2026-12-27 决定延期至 M3a 脱灰盒后）**：当前仍为灰盒表现，所有者决定先推进 M3a 换掉灰盒地形/材质/音效后，再一并填写 [docs/playtest/M1.md](playtest/M1.md) 中的 `2.8s`/`2.5s` 手感与 `Low → R → Q` 博弈反馈

## 七、M2（`v0.0.5` 浮空岛完整闭环 Demo）实施进度（✅ 已封版 `v0.0.5`）

- [x] **开源治理与工程收尾**：补齐 `NOTICE`（明确社区角色 IP 不随 MIT 授权）、`CONTRIBUTING.md`、`docs/CHANGELOG.md`、`docs/playtest/M1.md`、`ProjectSettings`（`1z5` / `ContextIsles`）及 GitHub topics；清理 `docs/01` §九回归纯规则真源；收口 `DevSceneHotSwap` 公开构建默认禁用 `F6`（仅编辑器/`Debug.isDebugBuild` 或 `--dev-hotkeys` 启用）
- [x] **纯 C# M2 领域层（`dotnet test` 50/50）**：新增 6 件机制改造型核心「提示词插件」（`PromptModSystem`：`超宽黄金窗`、`递归重构刃`、`深渊链式专注`、`蓝鲸返能核`、`双重断点`、`极限闪避留痕`）、营地 ⇄ 算力潮汐出征状态机（`ExpeditionRunState`：胜利 100% / 战败 50% 且保留已修断桥 / 撤离 0%）与零外部依赖的幂等原子存档 `SaveService`（`.tmp` 写入替换 + `expedition_id` 防重 + 隐藏碎片防重 + **缺失/截断 JSON/非法或旧 `schema_version` 严格回落默认**）
- [x] **`ICombatTarget` 多目标重构与大文件拆分**：抽象 `ICombatTarget` + `CombatTargetRegistry`，拆分 `BossArenaNavigation` 与 `CombatModEffectRunner`；DeepSeek `Q` 正式实装 7 秒减速+持续伤害「深渊领域（`FIELD_ZONE`）」，在不抢占已有水核的前提下支持 Claude `R` 触发**领域坍缩聚怪斩杀（`ZoneCollapse`）**；新增 3 类据点敌人（`404 史莱姆`、`漂移浮游炮`、`内存泄漏精英`）及按最近活体目标自动切换的 `Tab` 锁敌 *(注：`MainIslandExpeditionController` 与 `CombatEncounterController` 的进一步细拆按需留待 M4 扩展多型号/12 插件时实施，避免 M3 前过早猜测式重构)*
- [x] **立体浮空主岛 `MainIsland.unity` & 完整闭环**：搭建营地高台（`+8m`，含带待机动画的非控 AI 娘 NPC、潮汐锚点、通关纪念碑）→ 低语草原（`0m`，4 史莱姆据点）→ 数据废墟（`+4m`，首胜永久修复发光硬光断桥捷径）→ 塔前广场（`+9m`，第 3 件保底插件终端）→ 栈顶 Boss 祭坛（`+14m`，双掩体 OOM 构造体）+ 2 处隐藏算力碎片 + 空中按住 `Space` 滑翔 + 三选一插件弹窗 / 结算卡 UI（弹窗期间冻结敌人与切人键防误触）
- [x] **自动化门禁、1080p Metal 基准与 5 图视觉复验全绿（阻断级烟测通过 · 2026-12-27）**：
  - 测试门禁：`dotnet test` **50/50**、Unity EditMode **11/11**、Unity PlayMode **38/38**；`Public` 公开包 `RestrictedAssets=0 / VRM=0 / Mixamo=0` 且通过 `check_m0_player.py --smoke`
  - **MainIsland 1080p Metal 60 秒带怪基准**（`ContextIslesMainIslandDemo.app --m2-verify`，`1920×1080` 物理像素、Apple M5、关闭 VSync、开启算力潮汐 7 敌人+HUD+双 VRM 轮切）：27,825 帧，平均 **463.73 FPS**、`P95 = 2.890 ms`、`1% low = 292.76 FPS`、超 16.7ms 帧 `0.007%`、切人 `4` 次（蓝鲸娘 30.0s / Claude 30.0s，峰值 `1.999 ms`）、掉出地图 `0` 次、`errorShaderCount = 0`
  - **5 张 1080p 实机截图视觉复验**（存 `assets_staging/`，不入库）：营地全景、草原战斗 HUD、栈顶金光预警+黄金窗、三选一插件弹窗、通关结算弹窗；首轮识图即抓出并修复 6 处 UI/渲染问题（营地罗盘换行裁切、右上角 `[F8]` 重叠、弹窗与状态栏重影、岛上击败 Boss 仍提示 `[F5]`、URP 17 透明变体裁剪导致地面红圈不透明、非开发包显示 `F6`），重拍 5 张全数通过
  - **构建 Warning 归因记录**（自有源码 0 警告）：`Public`（2 条）均为 `lilToonSetting` 构建前后触发的只读包 immutable 提示；`LocalDevMainIsland`（7 条）= 上述 2 条 + 5 条 `UniVRM 0.131.5` 自带 `MToon10` 在 Metal/URP 17 下的着色器弃用/精度提示（M3a 迁至 `lilToon` 后将自然消退）
- [ ] **体验与乐趣验收（2026-12-27 决定延期至 M3a 脱灰盒后，作为 `v0.1` 预验收）**：M3a 已就绪，请先花 10 分钟亲手跑两局并填完 [docs/playtest/M1.md](playtest/M1.md)！

## 八、M3（M3a / M3b / M3.5 / M3.6 / M3.7 / M3.8 / M3.9 高颜值主岛、战斗博弈与真 3D 资产升级）实施进度（✅ M3 全部收官）

- [x] **4 份原创 URP 17 HLSL 二次元着色器（MIT 公开，零外部贴图依赖）**：`ContextIsles/AnimeSkyAurora`（3 段二次元天空 + 云海 + 繁星 + 视平线动态潮汐极光幕）、`ContextIsles/StylizedGround`（世界空间双色草地/石砖 + 自动悬崖岩面 + 实时阴影双色卡通阶梯）、`ContextIsles/StylizedWater`（流动波纹与焦散闪光天海/营地泉水）、`ContextIsles/HologramRunes`（扫描线 + 边缘 HDR 发光全息符文）
- [x] **URP HDR 后处理 & 立体浮空主岛去灰盒**：主相机开启 HDR + SMAA + 全局 `Volume`（ACES Tonemapping + Bloom + 柔和暗角与饱和度校准）与 `IslandAtmosphereController`（营地暖金晴天 ⇄ 潮汐冷蓝极光与雾效丝滑过渡）；为 5 座高台补全倒锥浮空岩底、6 座带樱花树的远景浮空岛、天海云水、营地泉水/樱花翡翠树/暖光灯柱/全息篝火终端/发光潮汐方尖碑、草原踏脚石与野花草丛、废墟石拱、雕塑掩体柱、空中漂浮光尘粒子
- [x] **风格化敌人轮廓升级**：`404 史莱姆`（半透明果冻穹顶 + 晶核 + 故障双目 + 弹跳动画）、`漂移浮游炮`（菱形机体 + 独眼 + 双稳态翼 + 悬浮摆动）、`内存泄漏精英`（装甲哨卫 + 胸核 + 符文光冠）、`OOM 构造体`（六棱浮游晶柱 + 光环王冠）
- [x] **双本地 VRM 迁移至 `lilToon`（`LocalVrmLilToonMigrationTool`）**：在 gitignored `AssetsRestricted/CommunityNC/LilToonVariants/` 生成保留全部骨骼/弹簧物理/表情的 `DeepSeek-chan_LilToon.prefab`（73 材质槽）与 `ClaudePlaceholder_LilToon.prefab`（17 材质槽）；面部/眼睛柔阴影无硬描边，头发与服饰启用彩色二次元描边与天光边缘光；**彻底消除 `LocalDev` 构建中原本的 5 条 `UniVRM MToon10` Metal 警告**
- [x] **完整零依赖音频与子弹时间滤波（`IslandAudioDirector` + `CombatAudioCuePlayer`）**：合成 2 首无缝循环 BGM（营地温暖五声天空岛风 + 潮汐 120 BPM 脉冲战斗风）并随营地 ⇄ 潮汐丝滑淡入淡出；挂载 `AudioLowPassFilter` 在极限闪避慢动作与破防顿帧期间实时将 BGM 压低至 `680 Hz` 闷音；补齐攻击命中、施法、普通/黄金接力、领域坍缩、选插件、拾碎片、修桥、凯旋号角等全套 SFX
- [x] **M3a 自动化门禁、1080p Metal 基准与 6 图视觉复验全绿**：
  - `dotnet test` **50/50** · EditMode **11/11** · PlayMode **38/38** · `Public` 公开包 `RestrictedAssets=0 / VRM=0 / Mixamo=0` 且通过 `check_m0_player.py --smoke`
  - **M3a 1080p Metal 60 秒带怪+后处理基准**（Apple M5 / 1920×1080 / 18,884 帧）：平均 **314.73 FPS**、`P95 = 3.992 ms`、`1% low = 221.96 FPS`、超 16.7ms 仅 `0.011%`、切人 4 次峰值 `3.350 ms`、掉出地图 `0` 次、`errorShaderCount = 0`
  - **6 张 1080p 截图复验**：逐张核验营地全景、双角色 `lilToon` 正面特写（蓝鲸娘与 Claude 面部/眼睛/描边均干净无瑕疵）、草原清怪、栈顶 Boss 与极光幕、三选一插件弹窗与结算卡
- [x] **M3b（Cinemachine 3 + Timeline 双角色 Q 大招特写 & 统一一键验证门禁）已完成**：
  - 新增统一本地验证入口 [tools/verify_all.sh](../tools/verify_all.sh)（支持默认快速门禁 / `--metal` 60 秒全量 / `--metal-quick` 10 秒快测）
  - 新增解耦大招演出管线 `IBurstCinematicPlayer` / `BurstCinematicDirector` / `BurstCinematicVfx` 与代码化生成器 `M3bBurstCinematicSetupTool`，产出公开 MIT 资产 `DeepSeek_BurstQ.playable` 与 `Claude_BurstQ.playable` 并接入 `MainIsland` & `CombatSandbox`
  - 大招期间（`0.95s` 无缩放真实时间）通过 `CinemachineBrain` + `CinemachineCamera` 接管特写运镜、隐藏常规 HUD 展示宽银幕黑边与大招字幕、播放蓝鲸跃空/金色重构斩击特效与大招和弦音效、严格守住 `Time.timeScale >= 0.05f` 并提供无敌帧，结束/重置无缝归还相机与 FOV；同步修复 `AnimeSkyAurora` 360° 极光接缝与 `Main Camera` URP 后处理组件挂载
  - **验证全绿**：`dotnet test` **50/50** · EditMode **12/12** · PlayMode **40/40** · 60 秒 1080p Metal 基准 **408.40 FPS / P95 3.292ms / 1% low 256.23 FPS / 0 errorShader** · 8 张 1080p 实机图（含双角色 Q 电影级特写）复验通过
- [x] **M3.5（暂停 M4 · 结构修复与节奏打磨已完成 · 2026-12-28）**：按外部实机与源码评审意见修复多车道可步行坡道、3D 垂直战斗隔离与防空场误伤、营地防传送至休眠 Boss、统一弹窗/大招输入锁与数字键释放守卫、整卡可点击三选一弹窗、纯 C# `SaveService.LoadDetailed` + 非覆盖备份 + 结算写盘失败恢复 UI、敌方节奏与二阶段强化、营地去底部战斗 HUD 与休憩凉亭/出征拱门/塔标地标、`BurstCinematicDirector` 防遮挡保护、以及 `BuildPublicMainIslandStandalone` 公开主岛 Demo 构建入口（Domain `51/51` / EditMode `12/12` / PlayMode `61/61`）。
- [x] **M3.6（大招零遮挡、环境美术升级、三流派均衡与 60 秒双角色基准已完成 · 2026-12-28）**：消除 `08` Claude Q 右侧 Boss 紫柱遮挡并改为正前 3/4 微笑特写、将 `07` 蓝鲸跃空移至左侧极光空域、移动营地凉亭避让全景镜头；升级 `StylizedGround.shader`（交错工字石砖/笔触草地与野花/层理岩面）并补充 30+ 草原与花坛布景；调柔 `Claude V3` 面容曝光；修复远坡悬空血条；`PromptModStack.DraftChoices` 优先输出三流派均衡选卡；拆分 `MainIslandExpeditionController` 出 `MainIslandSaveCoordinator` 与 `MainIslandWorldStatePresenter`；`tools/verify_all.sh` 强制校验双角色基准时长。全量验证通过：Domain **`52/52`** / EditMode **`12/12`** / PlayMode **`61/61`** / `Public` & `PublicMainIsland` 零受限（`packedAssets=4091`） / 60 秒双角色 1080p Apple M5 Metal（`deepseek 30.00s / claude 30.00s`）**`159.45 FPS, P95 10.401ms, 1% low 82.05 FPS, 0 掉落 / 0 错误着色器`**，8 张 1080p 实机图全部目检通过（详见 [CHANGELOG.md](CHANGELOG.md)）。
- [x] **M3.7（实机复审止血与 HUD 减噪已完成 · 2026-12-28）**：统一 `CombatHandoffExecutor.CountCollapsibleFieldZoneTargets` 与 HUD 空领域提示，彻底消除草原清场后在废墟按 `R` 倒退 ~22m 回跳；`CombatEncounterController` 演出期拦截早按 `R`/`E`/普攻防止 Claude 串入蓝鲸 Q 特写，同时保留最后 150ms 尾帧输入缓冲；`MainIslandSaveCoordinator` 与修桥/碎片流程区分可重试磁盘故障与版本写保护并诚实提示；`CombatActionExecutor` 为 DeepSeek `E` 增加 15m 射程校验与贴近目标落点（16m 拒发不扣蓝、14m 稳命静止 Boss）；`CombatHudController` / `ExpeditionHudOverlay` 在主岛默认将左上键位墙与 `[F8]` 调试条折叠至 `[H]`。新增 7 项真实输入 PlayMode 回归并修正旧用例，全量门禁全绿：Domain **`52/52`** / EditMode **`12/12`** / PlayMode **`68/68`** / `Public` 零受限（`packedAssets=4091`）+ 冒烟通过 / 60 秒双角色 1080p Apple M5 Metal（`deepseek 30.00s / claude 30.00s`, `18,312` 帧）**`305.20 FPS, P95 4.716ms, 1% low 185.96 FPS, 0.005% > 16.7ms, 4 次切人峰值 4.719ms, 0 掉落 / 0 错误着色器`**，8 张 1080p 实机图目检通过。
- [x] **M3.8（三场战斗分工、Boss 过载外壳、黄金接力高光、二周目精准吐槽 & `[F7]` 实验工坊已完成 · 2026-12-28）**：
  - **三场战斗与防纯平 A 站撸**：主岛栈顶 Boss 激活「过载外壳」（未破防期普攻仅 45% 伤害 / 35% 韧性且金光蓄力期具备普攻破韧霸体，技能/接力/大招保持 100% 穿透，过载破防后卸甲享 1.55× 易伤；同时修复局部顿帧误冻结 Boss 状态机的问题并强化未躲避红/金光伤害至 `195 / 360`，零插件零闪避纯普攻已被实测判负）；废墟精英首招改为 `2.8s` 金光蓄力，在登顶前自然引导第一次 `E → R` 打断。
  - **黄金接力专属高光与战绩记忆**：黄金接力追加镜头短促冲击推拉（`SimpleOrbitCameraRig.TriggerImpactZoom`）、金色光柱+双叉斩（`SpawnGoldenPillarBurst`）、三和弦谐波重击音效与屏幕金边/印章反馈；三选一插件文案全部改为“操作优先”；结算弹窗拆分 `打断金光 / 黄金接力 / 总接力 / 核心插件发挥` 并写入 `save.json`（兼容 v1 存档）；回营对话与二周目踩上修复断桥时根据上局打法精准吐槽（零接力纯平 A 会被搭档点名吐槽）。
  - **独立 `[F7]` 实验工坊（默认关闭，零污染主线）**：纯 C# `ExperimentalLabRules` + 运行时 `ExperimentalCombatLab`，按 `F7` 随时循环切换「关闭 → DeepSeek 长按 E 深度思考 0.22× 慢动作 → Claude 上下文记忆池满 1200 溢出清算 → 全开 + Boss 命中 4s 提示词注入（2× 耗蓝 / 2× 伤害）」。
  - **全量门禁全绿**：Domain **`57/57`**（0 警告 / 0 错误 / `33 ms`）· EditMode **`12/12`** · PlayMode **`73/73`**（新增 5 项 M3.8 回归含防纯普攻通关实测）· `Public` `packedAssets=4093, RestrictedAssets=0, VRM=0, Mixamo=0` + 冒烟通过 · 60 秒 1080p Apple M5 Metal（`deepseek 30.00s / claude 30.00s`, `18,828` 帧）**`313.79 FPS, P95 4.546ms, 1% low 199.22 FPS, 0.005% > 16.7ms, 4 次切人峰值 3.126ms, 0 掉落 / 0 错误着色器`**，8 张 1080p 截图目检通过。
- [x] **M3.9（真 3D 资产脱“积木感”、流光大招特效重做 & 公开包二次元人偶已完成 · 2026-12-28）**：
  - **29 份原创 MIT 风格化 3D `.fbx` 网格**：编写可复现无头 Blender 5.2.6 生成器 [generate_m39_stylized_assets.py](../tools/blender/generate_m39_stylized_assets.py)（总计 ~570 KB，登记至 [ASSET_LEDGER.md](ASSET_LEDGER.md)），输出至 `unity/Assets/AssetsFree/Models/M39/` 并经 `M39StylizedAssetBinder` 序列化进 `M39StylizedVisualLibrary.asset`（零 `Resources/` 自动打包、零受限依赖），全面替换主岛原生 Cube/Sphere：曲面根枝大树 + 分层云团树冠、飞檐翘角营地凉亭、双曲翼符文拱门、八角石灯笼、倒锥崎岖浮空岩底、花盆灌木、11 叶草丛与五瓣野花、沟槽神殿掩体柱、八角水晶方尖碑与星晶火坛。
  - **大招特效与运镜脱胎换骨**：新增 URP 17 HLSL 着色器 `ContextIsles/AbyssalWhaleVfx`（脊柱游动波、青蓝菲涅尔、流动星脉与圆点星光）与 `ContextIsles/AnimeSlashVfx`（加色 HDR 弧形斩光、尖端羽化与流动能量纹），替换原方块蓝鲸与黄色长方体斩击为雕塑曲体巨鲸 `AbyssalWhale_Mesh` + 弧形月牙斩 `SlashArc_Mesh` + 径向柔光粒子；重校 `BurstCinematicDirector` DeepSeek 机位让角色完整居于画面左下方不再贴底。
  - **敌人/Boss 与公开包升级**：替换 `404 史莱姆`（软萌水滴果冻体+呆毛）、`漂移浮游炮`（掠翼棱体）、`废墟精英`（翼肩护甲浮刃哨卫）与栈顶 `Boss_OOMConstruct`（倒角二十面体晶核 + 浑天仪光环 + 六棱晶柱）；为公开 `DeepSeek.asset` / `Claude.asset` 接入原创 MIT 二次元风格化回退人偶 `PublicFallback_DeepSeek/Claude.prefab`（URP 零报错），彻底告别公开构建蓝橙胶囊。
  - **全量门禁全绿**：Domain **`57/57`**（0 警告 / `33 ms`）· EditMode **`14/14`**（新增 `M39StylizedAssetsEditModeTests` 校验全网格/着色器与公开人偶零受限依赖）· PlayMode **`73/73`** · `Public` `packedAssets=3747, RestrictedAssets=0, VRM=0, Mixamo=0` + 冒烟通过 · `LocalDevMainIsland` `packedAssets=4822` · 60 秒 1080p Apple M5 Metal（`deepseek 30.01s / claude 30.00s`, `18,000` 帧）**`299.94 FPS, P95 4.659ms, 1% low 151.88 FPS, 0.022% > 16.7ms, 4 次切人峰值 3.165ms, 0 掉落 / 0 错误着色器`**，8 张 1080p 截图全部目检通过。
- [ ] **M3.10 30 秒垂直切片打磨（M4 继续冻结，美学验收驱动）**：
  - [ ] **M3.10a · 首击可读性、怪物受光、统一提示与音画同步收口**（第一、二段与终轮精修工程验证全绿，**已提交待用户最终审美与手感签收**）：
    - **武器挂点、拖尾与命中连接**：按 `Claude_Rapier_Blade.fbx` 真实包围盒（`Z = -0.08..-1.12m`）独立派生刃根/刃尖挂点（可见刃尖与挂点误差 `< 2cm`，程序回退剑 `+0.10..+1.12m` 同步对齐，保留原握持与暖金色温）；移除 `WeaponBladeTrail` 的 `0.65m` 跳变清空，改由角色根节点瞬移检测（`> 1.5m`）+ 高速挥砍插值补采样并在切人/闪避/取消时主动清尾；Claude `5.85m` 中距命中采用单道飞出金月牙（Option C，前摇末约 3 帧自真刃尖发出、恰好在扣血帧命中，闪避/切人/目标死亡立即取消且零提前伤害/音效）；贴身与中距命中火花升级为带暖琥珀外缘的方向性收尖钻石星芒（Boss 闪白期依然清晰），`6.15m` 挥空移除额外悬浮白弧仅保留真实剑尖拖尾；DeepSeek 保留原即时出伤与弧度，升级原创 URP 17 HLSL `ContextIsles/HydroStreamVfx` 流动液态纹理+尾随水珠+留空破碎水环（`HydroSplashCrown`）+双层外溅水珠与三段鲸尾浪峰；精修 `CombatAudioCuePlayer`（压低缩短三段 `880Hz` 铃尾、强化前两段金属切刃瞬态、增强破水瞬态）并补齐 `CuePlayed` 事件与 WAV 导出。
    - **怪物受光、受击形变与技能特效**：新增原创 URP 17 HLSL 2–3 阶卡通着色器 `ContextIsles/StylizedEnemyToon`（含实时投影、核心裂纹脉冲与保体积受击闪光）与 `ContextIsles/StylizedSkillVfx`（Mode 0 流纹水核球体 / Mode 1 镂空计时缩圈 / Mode 2 透明中心扩散波纹，`_Age` 驱动平滑淡出且不遮挡角色轮廓与红色预警圈），全部登记至 `M39StylizedVisualLibrary.asset` 与 [ASSET_LEDGER.md](ASSET_LEDGER.md)；`404 史莱姆`、`漂移浮游炮`、`内存泄漏精英` 与 `Boss_OOMConstruct` 切换卡通受光与贴地软接触影，实装独立 `HitDeformPivot` 定向受击压缩回弹与 Boss 外环受击偏转回弹。
    - **统一真实战斗提示与无裁切 HUD**：新增只读提示判定器 `CombatActionPromptResolver`，统一驱动 Boss 顶栏、精英金光顶栏与底栏行动提示，杜绝顶底冲突与误导按键（Claude 在场无水核提示 `[1] 切蓝鲸娘 → [E] 铺水核 → [R] 打断`、破防期仅在 `Token >= 60` 且 `Q` 就绪时提示 `[Q]`、移除全量缺字 `⚠` 豆腐块、精简 Boss 标题与精英头顶 `内存泄漏精英 · 金光` 标签、数据废墟隐藏栈顶 Boss 血条），`CombatHudController.DrawBanner` 动态测高在 `1280×720` / `1440×810` / `1920×1080` 均无裁切。
    - **独立录制与音画同步门禁（含尾项更正与修复）**：`M310CaptureHarness` 逐段重加载独立 `MainIsland` 场景、先触发登顶再暂停 Boss AI、段间清理悬浮跳字，新增常规机位黄金接力段、独立废墟精英段与 3 张 `1280×720` 提示实拍图；`M310RgbaClipRecorder` 逐帧记录 `.frame_times.json`（与 `.audio_events.json` 共享起点零全局拉伸），`tools/encode_mp4.swift` 按真实采集时间戳重采样输出恒定帧率 H.264 + 44.1kHz 立体声 AAC（事件混音）。*更正记录*：提交 `38e52ca` 实机像素逐帧复审检出常速 HUD 录像 19 个命中画面时刻中 18 处误差 `<= 16.8ms`，但栈顶黄金接力处因 `ExecuteHandoffR()` 前内联 `SaveStill` 引发 `WaitForEndOfFrame` 停顿导致音频提前 `+50.1ms`（`1.50` 帧）；后续尾项修复已改用零卡顿延后静帧队列（`QueueStillForNextFrame`），复录验证（`assets_staging/m310a_syncfix/combat_showcase_realtime.mp4`）栈顶黄金接力 `t_audio=10.3838s` 与成片 `F312`（`10.4000s`，实机换人并扣血 `5400→5056`）实测偏差收敛至 **`+16.2ms`（`0.49` 输出帧）**；同时补齐 `CombatActionPromptResolver` 低 Token（`<15` 提示 `普攻回 Token`）与 Claude 破防超 9m 越距（提示 `靠近再放 [Q]`）回归单测。
    - **全量自动化工程门禁全绿（2026-12-29，画面与手感最终审美签收仍归用户，M4 继续冻结）**：提交 `38e52ca` 通过 Domain **`57/57`** · EditMode **`14/14`** · PlayMode **`83/83`** · Public `packedAssets=3763, RestrictedAssets=0, VRM=0, Mixamo=0` + 冒烟通过 · 60 秒 1080p Apple M5 Metal 双角色基准（`14,359` 帧，`deepseek 30.00s / claude 30.00s`）**`239.30 FPS, P95 7.125ms, 1% low 119.17 FPS, 0.014% > 16.7ms, 0 掉落 / 0 errorShader`**。
  - [ ] **M3.10b · 「鲸潮观测站」营地到门外草地视觉地形、坡脚过渡与下坡跳跃修复**（`$0` 方案 A 工程验证全绿，**已提交待用户最终审美与手感签收**）：
    - **资产选型与零受限落地**：已完成 5 款第三方成熟场景包调研并执行 `$0` 精简方案 A——精选 **Quaternius CC0 1.0** `Stylized Nature MegaKit`（20 FBX + 11 PNG）与 `Fantasy Props MegaKit`（14 FBX + 3 PNG）合入 `unity/Assets/AssetsFree/ThirdParty/Quaternius/`，叠加无头 Blender 5.2.6 原创 MIT 13 份观测站/分层浮岛岩壁/破碎星环/云海网格（`unity/Assets/AssetsFree/Models/M310b/`）及原创 MIT URP 17 HLSL `ContextIsles/StylizedCloudBank` 着色器，全数登记 [ASSET_LEDGER.md](ASSET_LEDGER.md)（源码可公开 / 免费 / 商用全 `✅`）。
    - **可复现场景壳层、坡脚过渡与营地收束（100% 保留原有 5 平台/坡道/断桥碰撞）**：`M310bObservatoryBuilder` 替换全部深色对称倒锥岛底为浅色分层非对称岩壁与平台挡墙，移出穿插坡道 `(7.6, 0, -12.6)` 树木并强制清空 `Ramp_CampToMeadow` 树冠走廊；营地门廊改为蓝檐暖灯「鲸潮观测站」，并将讲台/书桌/手账/望远镜收束成紧凑前景色块、移走曾贴合角色头部的石灯为 M3.10c 留出干净背景；坡道浅砂岩石板嵌入路面，坡脚铺设羽化暖沙土路（`M310b_EarthTrailPatch.png`）零星压入暖砂岩碎石并在进入草原战斗中心前自然淡出，两侧硬切口与挡墙基部用高低错落岩块与低草遮挡；远景破碎星环添加克制夜空暖金微发光，潮汐夜空清晰可读且不顶 HUD。
    - **下坡跳跃误判滑翔根治（`ThirdPersonMover`）**：新增可行走下坡球形投射贴地（`TryComputeDownhillSlopeStick`，仅作用于 `<= slopeLimit + 1.5°` 下坡且绝不将玩家拉下真悬崖）、起跳优先与防空中二段跳土狼时间（`0.08s`）、以及滑翔门控（离地 `>= 0.10s` 且非起跳帧），彻底解决 `26.6°` 满速下坡按 `Space` 被误判滑翔的问题；新增 `M310bMovementPlayModeTests` 实测覆盖 `30Hz (4/4)` / `60Hz (4/4)` / `120Hz (4/4)` 直线下坡跳、斜切下坡、坡顶接缝、平地、真离崖滑翔与禁空中二段跳全绿。
    - **全量自动化工程门禁全绿（2026-12-30，画面与手感最终审美签收仍归用户，M4 继续冻结）**：`M2MainIslandSetupTool.BuildMainIslandScene` 100% 复现无报错；`./tools/verify_all.sh --metal` 60 秒全量全绿：Domain **`57/57`** · EditMode **`16/16`**（含 `M310bObservatoryEditModeTests` 零受限依赖与坡道净空走廊）· PlayMode **`88/88`**（含 `M310bMovementPlayModeTests` 全 4 项）· Public `packedAssets=4569, RestrictedAssets=0, VRM=0, Mixamo=0` + 冒烟通过 · 60 秒 1080p Apple M5 Metal 双角色基准（`13,936` 帧，`deepseek 30.02s / claude 29.99s`）**`232.20 FPS, P95 6.342ms, 1% low 129.50 FPS, 0.014% > 16.7ms, 4 次切人峰值 6.443ms, 0 掉落 / 0 errorShader`**；独立交付物存 `assets_staging/m310b_final/`（5 张锁定机位无 HUD 实拍 `world_01..05.png`，及从营地蓝色锚点 `[F]` 真实出征→出门→坡中实跳 `apex=1.183m, glide=False`→首击与黄金接力→回望门廊的 14.40s 一镜到底录像 `m310b_expedition_realtime.mp4`，含 AAC 事件混音）。
  - [ ] **M3.10c · 营地见面表演、角色微表情/材质精修与 2D/3D 双轨预留**（终轮精修与全量 60 秒工程验证全绿，**未提交，等待用户审阅 10 张多角度人像/双人图与双版本满波连续垂直切片录像并做最终审美签收**）：
    - **纯 C# 情绪领域层与 2D/3D 双轨接口**：`packages/com.contextisles.domain/Runtime/Dialogue/DialogueSystem.cs` 新增 `CharacterEmotion`（`Neutral..Teasing`）与向后兼容 `DialogueLine.Emotion`（默认 `Neutral`），首见营地对白改写为贴合阅读情境的 `「这一页我读第三遍了。你总算来了。」` 并移除全部台词内按键教学（`M310cDialogueEmotionTests`，Domain **`61/61`**）；新增公开零受限接口 `ICharacterPortraitProvider` + `CharacterPortraitSetSO` + `DefaultCharacterPortraitProvider`（纯 3D/公开模式下无空相框零报错）。
    - **`lilToon` 面容/发丝精修、切人防残留与 HUD 独立表情驱动**：修复 `LocalVrmLilToonMigrationTool`（补齐 `"head"` 使 DeepSeek `Material_head.001` 迁至无硬描边柔光 `lilToon`、收敛青发高光；平衡 Claude V3 晴日与潮汐夜空受光、暖玫红 `Mouth_shadow`）；`CharacterExpressionController` 直接经 `BindEventBus(CombatEventBus)` 独立响应台词情绪与口型（关闭 HUD 不再丢失玩家口型）、切人时归零前一位说话/临时情绪计时防止换人残留，并在 `LateUpdate` 视线更新后触发 `PostGazeApplied` 供持书同步（杜绝手腕与书本滑动）；`CombatHudController` / `ExpeditionHudOverlay` 在营地聊天期间隐藏重复底部 `[F]` 提示，并在切人时收起上一位营地旧气泡。
    - **营地见面 0.45s 错拍表演与干净多角度构图**：新增原创 MIT 手持半开皮面手账 `Observatory_HandheldBook.fbx`（登记 [ASSET_LEDGER.md](ASSET_LEDGER.md)）与 `CampPartnerPerformanceDirector`（仅营地 `LateUpdate` 叠加，不抢镜头）；`CampPartnerNpc` 置于观测桌旁 `(3.55, 8.05, -27.25)`，Claude 呈「低头阅读 → 走近先抬眼对视 `0.45s` 后再放低书本至双腕稳托（正面及左右 45° 无袖口穿模）→ `[F]` 暖笑对话」，DeepSeek 呈「歪头笑 + 挥手 + 鲸尾舒展」问候。
    - **全量 60 秒工程门禁与交付物（2026-12-30，未提交，待人工审美签收；M4 继续冻结）**：`M2MainIslandSetupTool.BuildMainIslandScene` 零附带场景改动；`./tools/verify_all.sh --metal` 60 秒全量全绿：Domain **`61/61`**（`35 ms`，0 警告）· EditMode **`16/16`** · PlayMode **`92/92`**（含 `M310cCharacterPerformancePlayModeTests`：`0.45s` 放书错拍、双向切人说话清零与旧气泡收起、重复 `[F]` 隐藏、HUD 关闭时玩家表情一致）· Public `packedAssets=4583, RestrictedAssets=0, VRM=0, Mixamo=0`（自有源码 0 警告）+ 冒烟通过 · 60 秒 1080p Apple M5 Metal 双角色基准（`11,736` 帧，`deepseek 30.00s / claude 30.00s`）**`195.59 FPS, P95 7.743ms, 1% low 116.59 FPS, 0.009% > 16.7ms, 4 次切人峰值 7.252ms, 0 掉落 / 0 errorShader`**；独立交付物存 `assets_staging/m310c_final/`（10 张无 HUD 实拍含左右 45° 持书 `portrait_claude_book_left45/right45.png`、优化机位夜景 `portrait_claude_tide_night.png` 与无遮挡双人构图 `camp_duo_showcase.png`，及全程虚拟键盘 `Key.F`/`Key.Digit1` 驱动、清完全部 4 只草原史莱姆并和平回望观测门廊的双版本录像 `m310c_30s_vertical_slice_realtime.mp4` `26.43s` / `clean.mp4` `24.60s`，均含 16 条 44.1kHz AAC 事件混音且 `meadowWaveCleared=true, modDraftSelected=true, everHitDuringLookback=false`）。
- [ ] **解冻 M4 门槛（已暂停，待 M3.10 30 秒切片通过审美验收后再评估）**：
  - 在「见面 → 出门 → 首战 → 收招」30 秒垂直切片获得人工审美验收前，维持 M4 冻结，停止扩充插件、角色与成长系统。
