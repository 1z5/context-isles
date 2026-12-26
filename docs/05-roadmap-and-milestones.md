# 05 · 质量门禁驱动路线图（M0–M5 · v2.0）

> 本项目不设死板周数截止线，采用 **「质量门禁驱动 + 慢工出细活 + 人机结对教学」** 推进。只保留一条专业防返工纪律：**M0–M2 先用灰盒/占位验证玩法与手感，M3–M5 再放开手脚死磕精品美术与演出。**

## 一、人机结对总原则

- **AI 主导全包（高效产能）**：纯 C# 领域架构、战斗/构筑/存档逻辑、`dotnet test` 与 Unity EditMode 单测、控制器与 Bridge 脚本、基础 Shader、UI 逻辑、报错诊断与文档维护。
- **AI 手把手带教、人类亲手把关（突破品质上限 + 掌握新技术）**：Blender 清理与权重修补、面部法线平滑 / SDF 阴影、`lilToon` 调参、Animator 混合树与关键帧事件、Timeline 大招运镜、Terrain 雕刻与全局打光、最终手感验收。

## 二、M0–M5 质量门禁一览

| 里程碑 | AI 全包部分 | 人类亲手把关 / 带教学习部分 | 唯一过关标准（满意再进下一关） |
| --- | --- | --- | --- |
| **M0 · 精品地基与颜值验证** | 创建 `com.contextisles.domain` 本地包与 `tests/DomainTests`（跑通首批 `dotnet test`）；搭建 `EventBus`、`TimeScaleManager`、第三人称控制器、`Input System` 与 `Cinemachine 3` 基础镜头脚本 | ① 安装 Unity 6 LTS（ARM64）、OpenUPM 安装 `UniVRM 1.0` 与 `lilToon`；② 导入 `DeepSeek-chan.vrm` 与 1 小时自捏 VRoid 占位 Claude 进 `ScaleCalibration` 校准室；③ 基础套用 `lilToon`、校验 **`Vrm10Instance` 下 `VRM10SpringBoneJoint` / `VRM10SpringBoneCollider`** 与 Humanoid 动作重定向 | **见下方 M0 客观 5 项退出清单**（勾满即进 M1；精调 `lilToon` 光影与面部 SDF 阴影统一押后至 M3！） |
| **M1 · 独门战斗与 Boss 博弈** | 完成纯 C# `TokenPool`、`ContextPayload`、零死锁 `R` 键、`EffortTier`（`Low/Med/High/Max`）及全套 `dotnet test`；完成两阶段 Boss（OOM 构造体）AI 状态机与伤害跳字 | ① 配置 Animator 混合树、上下半身 `Avatar Mask` 遮罩及攻击关键帧事件（判定帧/局部顿帧/刀光）；② 实机反复试玩并微调 `ScriptableObject` 手感与窗口参数 | **零奖励情况下**，你愿意反复挑战 Boss，能清晰体会“满蓄力 vs `R` 截断打断 vs 闪避攒蓝放 `Q`”的策略爽感 |
| **M2 · 最小完整闭环（灰盒）** | 营地潮汐双态切换、据点刷怪、三选一插件框架（先做 6 个核心）、结算卡、版本化原子 `save.json` 存档 | 完整体验一局 10～15 分钟流程，做独立制作人式节奏与卡手点评审 | **端到端完整跑通单局闭环**（过此门禁后确认核心乐趣成立，再决定是否按需采购付费动作包/VFX 并全面升级美术） |
| **M3 · 高颜值主岛、终版角色 & 大招演出** | 滑翔与上升气流物理、宝箱/隐藏碎片系统、VFX 与大招 Timeline 触发桥接代码 | ① **学 Blender 核心 20%**：精修终版 Claude 大小姐模型（权重、去死阴影、面部法线平滑/SDF 阴影）与蓝鲸娘材质优化；② **学 Unity Terrain 雕刻** + 风格化草海/水体/极光氛围打光构建 150m 立体主岛；③ **学 Timeline + Cinemachine 3** 编排 Q 大招电影级特写运镜 | 关掉战斗单纯在岛上逛街滑翔拍照、以及释放一次 Q 大招特写，都让你忍不住想录屏分享 |
| **M4 · 流派构筑、多型号变身 & 世界成长** | 完整 12 插件三大流派 + `EffortTier` 协同插件、永久成长树、`ModelVariantSO` 多型号切换、4 项主岛世界成长持久化 | 亲手为解锁的第二型号（如 `DeepSeek-V3` / `Claude-Haiku`）搭配材质发光纹路与骨骼光环/武器挂件，做出真正的“变身质感” | 连续开 3 局构筑套路截然不同；解锁新型号有质变爽感；主岛肉眼可见随通关“长成自己的家” |
| **M5 · 营地灵魂与 v0.1 精品封版** | 营地 NPC 行为状态机、`IDialogueProvider` 本地预设吐槽与战绩语录、拍照模式 UI、设置页（含震屏开关）与 Profiler 性能排查 | 精选配置 14 组高质感 SFX + 2 首循环 BGM，调校 AudioMixer 子弹时间低通滤波，精修后处理 Bloom 与整体视听节奏 | 达到自己愿意作为**个人代表作门面**展示的完成度，正式封版 v0.1！（随后从容演进 v0.2：接真实 LLM、扩充新 AI 娘/新型号与新岛屿） |

## 三、M0 客观退出清单（防在 M0 过度打磨）

> **退出纪律**：精调 `lilToon` 细腻光影与面部 SDF 阴影统一押后至 **M3**；M0 勾选完下列 5 项后**立刻进入 M1 验证核心战斗手感**。

- [ ] `DeepSeek-chan.vrm` 与自捏 VRoid 占位 Claude 零报错导入
- [ ] `Vrm10Instance` 下 `VRM10SpringBoneJoint` 与 `VRM10SpringBoneCollider` 正常摆动无剧烈炸飞
- [ ] `ScaleCalibration` 校准 `1.56m / 1.65m` 身高与正朝向通过
- [ ] Humanoid 跑 / 跳 / 闪避与 Cinemachine 3 跟随镜头操作顺畅
- [ ] 基础 `lilToon` 上色无粉红材质、初测帧率达标、且 `dotnet test` 首批战斗用例全绿

## 四、当前 M0 起步清单

- [x] 选定代号 `ContextIsles` 与仓库位置 `~/dev/context-isles`
- [x] 完成 Git 初始化、三层授权 `.gitignore`、`.gitattributes`、`README.md`、`AGENTS.md` 与 5 份规划文档
- [ ] 安装 macOS 环境：`Unity Hub` + `Unity 6 LTS (ARM64)` + `.NET SDK` + `Blender` + `VRoid Studio`
- [ ] 在 Unity Hub 创建 URP 工程至 `~/dev/context-isles/unity`
- [ ] 安装 `UniVRM 1.0`、`lilToon`、`Cinemachine 3`、`Input System`
- [ ] 创建 `packages/com.contextisles.domain/` 与 `tests/DomainTests/` 并跑通首批 `dotnet test`
