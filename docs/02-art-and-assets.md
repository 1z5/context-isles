# 02 · 美术与资产可行性方案（v1.2 · Unity 6 URP 精品版 · 2026-12-26 修订）

## 一、社区现成 AI 娘 3D 资产核查清单

基于公开文档与实际二进制 VRM 元数据核验（2026-12）：

| 候选资产 | 格式与实测规格 | 可用性结论 | 授权 / 风险注意 |
| --- | --- | --- | --- |
| `tegnike/deepseek-chan-vrm`（蓝鲸娘） | VRM 1.0 + Blender 工程；**92,344 三角面**、**33,616,628 字节（33.6 MB）**、**10 材质**、**8 贴图**、**40 条弹簧链 / 167 关节**、**11 碰撞体**、**18 预设表情**（该模型自身配置） | **✅ 直接用于 M0 验证** | **CC BY-NC-SA 4.0**。必须完整保留三层署名链：原角色「溟月」`@上善无形` → 女仆设计 `@ZipZipPipe` → 3D 模型 `@ニケ`（禁商用、须署名、改作同协议） |
| `SkyeShark/eidoverse-video` 中轻量 `claude.vrm` | VRM | **❌ 已明确移出占位方案** | **元数据冲突**：仓库说明泛提 CC0，但文件内嵌 VRM 元数据标明 `avatarPermission: onlyAuthor`、`modification: prohibited`、`allowRedistribution: false` |
| `SkyeShark/eidoverse-video` 中 `claude_suit.vrm` | VRM（西装版 Claudesona） | **❌ 已明确移出备选** | **元数据冲突**：仓库 `CREDITS` 标注 `CC-BY`（署名 `digi`），但文件内嵌元数据标明 `avatarPermission: onlyAuthor`、`modification: prohibited`、`allowRedistribution: false`、`commercialUsage: personalNonProfit`，authors 标注 `commissioned for Aletheia / eidoverse` |
| `dora2114/ai-girls-3d`（16 款 AI 娘模型馆） | 静态未绑骨高模（481 万～500 万三角面） | **❌ 不可直接用于动作游戏** | 仅可作为造型比例参考，重拓扑绑骨成本远高于走 VRM 管线 |
| 模之屋（AplayBox）二创 Claude / AI 娘 | 多为 `.pmx`（MMD），少数 `.vrm` | **⚠️ 慎用，逐个核验** | PMX 转 Unity 需处理日文骨名与刚体裙摆；大量配布注明禁止改造/禁止用于游戏/禁二配，须逐一核对原 `README` |

## 二、统一画风的双轨策略（M0–M2 占位先行，M3 精雕精品）

**铁律**：M0–M2 核心玩法验证期绝不卡死在终版建模上。2 号角色（Claude）先用 **VRoid Studio 1 小时自捏干净占位 VRM**（使用自制或已核权的占位形象；VRoid 官方条款同样要求遵守所选第三方部件各自的授权），确认游戏循环真好玩后，再在 **M3** 按下面二选一精雕终版：

### 路线 A：`deepseek-chan-vrm` + `Charakuru 2.0` 同源生成 Claude 大小姐（还原社区原画度最高）
- `deepseek-chan-vrm` 本身由 **Charakuru（きゃらくる）** 管线制作，已升级至 **2.0.0**（支持 Claude Code / Codex + Tripo Studio MCP；其官方 2.0 发布说明作者自测数据为单角色流程缩至约 **1.5 小时**，不再占用旧版约 **5GB** 临时备份——属作者自测，尚非独立验收）。
- **必须注意的真实成本与隐私坑**：
  - **Tripo Studio 积分与 API 积分分开结算**（Charakuru 使用的是 Tripo Studio 积分，切勿充错）；
  - 含重抽实测约耗 **~1,280 积分**；
  - Tripo **免费版生成模型默认公开**，付费版默认仅分享可见且不用于训练（可见性随时可在模型设置中修改）；
  - **上传输入合规**：走路线 A 上传社区原画前，须先核对 [Tripo 服务条款](https://www.tripo3d.ai/terms) 对输入素材权利的要求。
- **动作防穿模造型原则**：Claude 为高速近战剑士，输入 Charakuru 时优先选择社区中**利落短裙 / 高开衩礼服 + 长靴**设定，避开拖地大长裙。
- **Blender 精修清单（人机结对教学项）**：抹平 AI 贴图烘焙死阴影、修补腋下/大腿权重拉扯、轻度减面与合并材质球（目标单角色 **≤ 5～8 万面 / ≤ 6 材质球**；蓝鲸娘 10 材质球可在多人同屏前择机合并）。

### 路线 B：双角色统一使用 **VRoid Studio + BOOTH 精品部件**（动作最稳、穿模最少、商业转型友好）
- 人体拓扑、UV、权重与弹簧骨为工业级标准，高速剑术连招穿模概率最低。
- 搭配少量 BOOTH 高品质眼妆/发丝/服饰贴图即可彻底摆脱“默认 VRoid 感”。

## 三、Unity 6 URP 精品视觉栈（冲真正二次元质感）

既然卸下“不敢进编辑器”的限制，直接对标行业正统精品管线：

1. **角色着色**：使用 **`lilToon`（v2.3.2+/2.4.x，MIT，原生兼容 Unity 6 URP & APV）** 统一两角色与环境明暗色阶、发丝天使环高光、边缘光（Rim Light）与柔和描边；M3 阶段进阶学习在 Blender 中做**面部法线平滑 / SDF 脸部阴影**（解决任意镜头角度“脏脸”问题）。
2. **物理与校准室**：使用 **`UniVRM 1.0`**，其 VRM 1.0 弹簧骨（`VRMC_springBone` 扩展）对应 **`Vrm10Instance`** 下的 **`VRM10SpringBoneJoint` / `VRM10SpringBoneCollider` / `VRM10SpringBoneColliderGroup`**（注意旧组件名 `VRMSpringBone` 仅属于 VRM 0.x）。工程内建专用 **`ScaleCalibration` 校准场景**，统一 **`1 单位 = 1 米`**、正朝向校验，暂定标准身高基准：**DeepSeek `1.56m`**、**Claude `1.65m`**，所有武器挂点与角色导入前先过校准室。
3. **动作与大招演出**：
   - 基础跑跳闪避：免费 Mixamo + Unity **Humanoid Avatar** 重定向（支持全员无缝复用，且支持 **Avatar Mask 上下半身骨骼遮罩**实现边跑边施法）。
   - 战斗挥剑升级：Mixamo 剑术偏写实笨重，M3 可按需采购 **Fab Standard License** 二次元动作包（候选示例：`Anime Katana Combat Animation Pack` 60 动作、`Katana Sword Animations Pack` 38 动作——为两款不同商品，M3 采购前按实机效果挑选；Fab 标准协议明确允许修改并导入 Unity/Godot 商用）。
   - 大招特写：用 Unity **`Timeline` + `Cinemachine 3` + VRM 表情同步**编排 Q 技能电影级运镜演出。
4. **敌人与 Boss 美术（彻底规避画风割裂）**：
   - 拒绝给精致美少女配写实低模哥布林。v0.1 所有敌人统一采用 **「赛博故障几何体 / 晶体史莱姆」**（果冻发光核「404 史莱姆」、全息故障环「内存泄漏精英」、多部件悬浮机械构造体「OOM 哨卫 Boss」），靠 Toon/发光 Shader 与展开变形撑出压迫感，零人形绑骨成本。
5. **场景与 VFX**：
   - 150m 立体主岛采用 **Unity Terrain 雕刻 + 风格化草海/水体 Shader + 氛围雾 + 晴空 ⇄ 数据极光双态天空盒**；前期用免费 CC0 套件（Kenney / Quaternius）跑灰盒，M3 再按需升级统一风格自然包。
   - VFX 使用 URP Particle System / VFX Graph 配合蓝白水墨（DeepSeek）与橙金几何刀光（Claude）强化战斗识别度。

## 四、极简音效与音乐清单（v0.1 必配，消除廉价感）

- **14 个基础 SFX**（前期优先 Sonniss GDC / Freesound 免费高质音效）：脚步、普通闪避、极限闪避低通变调、轻击命中、重击命中、水核蓄力嗡鸣、水核自然爆裂、断点刻录、重构截断爆响、Boss 红光预警、Boss 金光预警、破防崩裂、宝箱开启、UI 点击。
- **2 首免版税循环 BGM**：日常晴空探索曲 / 算力潮汐战斗曲（经 AudioMixer 联动子弹时间低通滤波）。

## 五、预算节奏与三层资产隔离红线

- **M0～M2 坚持 0 元验证**：只用免费开源资产与 VRoid 占位跑通完整闭环；确认值得长期投入后，M3 再按 ROI 排序考虑采购（① 二次元战斗动作包约 ¥100–¥250 → ② 风格化 VFX 包约 ¥40–¥150 → ③ Tripo 额度或 BOOTH 眼妆/发型部件约 ¥50–¥150 → ④ 风格化自然场景包约 ¥0–¥150）。
- **物理隔离红线与资产台账**：
  - `unity/Assets/AssetsRestricted/CommunityNC/`：CC BY-NC-SA 4.0 社区模型（含完整署名链与 `LICENSE`）。
  - `unity/Assets/AssetsRestricted/PaidLicensed/`：Fab / Asset Store / BOOTH 付费包。**BOOTH 常见禁止二次分发且要求防止贴图被直接提取**。
  - `unity/Assets/AssetsRestricted/FreeLicensed/`：免费但限制原始源素材再分发的资产（例如 **Mixamo 动画**与 **Sonniss GDC 音效**——成品可使用，原始源文件不应随公开仓库分发）。
  - 整个 `AssetsRestricted/`（含 `.meta`）强制写入 `.gitignore`；**公开工程 `CharacterBaseSO` 仅引用逻辑 ID 与 `AssetsFree/` 占位资源**，本机完整模型经私有覆盖表加载，确保干净克隆无缺失引用。
  - 维护三列资产台账：**「源码可公开 / 免费试玩包可用 / 商用包可用」**，逐项记录来源版本、署名、修改说明与许可依据；任何对外分享构建前须核对 `BuildReport` 资源路径并检查 `StreamingAssets` / `Resources/` 自动打包内容。
  - 未来若商业化，必须将角色设计、模型、图标、台词、衍生美术授权链全部替换为自有原创 IP。
