# ContextIsles 资产与包授权台账

> 每次引入新外部资产或依赖包前，必须先核对真实元数据与许可证，并更新下表三列结论。

| 资产 / 依赖包 | 来源与版本 | 存放位置 / 隔离方式 | 许可证与署名要求 | 源码可公开 | 免费试玩包可用 | 商用包可用 | 修改说明 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `com.vrmc.vrm` (UniVRM) | OpenUPM `0.131.5` | `unity/Packages/manifest.json`（UPM 引用） | MIT License（VRM Consortium） | ✅ 是 | ✅ 是 | ✅ 是 | 无修改 |
| `jp.lilxyzw.liltoon` (lilToon) | OpenUPM `2.4.1` | `unity/Packages/manifest.json`（UPM 引用） | MIT License（`lilxyzw`） | ✅ 是 | ✅ 是 | ✅ 是 | 无修改 |
| `com.unity.cinemachine` | Unity `6.7.0` 内置 | `unity/Packages/manifest.json` | Unity Companion License | ✅ 是（仅引用） | ✅ 是（随构建） | ✅ 是（遵循 Unity 许可） | 无修改 |
| `com.unity.timeline` | Unity `6.7.0` 内置 | `unity/Packages/manifest.json` | Unity Companion License | ✅ 是（仅引用） | ✅ 是（随构建） | ✅ 是（遵循 Unity 许可） | 无修改 |
| `com.unity.test-framework` | Unity `1.9.0` 内置 | `unity/Packages/manifest.json` | Unity Companion License | ✅ 是（仅引用） | —（仅编辑器测试） | —（仅编辑器测试） | 无修改 |
| `DeepSeek-chan.vrm` | `tegnike/deepseek-chan-vrm` (`main`, `33,616,628` B) | `unity/Assets/AssetsRestricted/CommunityNC/DeepSeekChan/`（`.gitignore` 强制隔离） | **CC BY-NC-SA 4.0**：原角色「溟月」`@上善无形` → 女仆设计 `@ZipZipPipe` → 3D 模型 `@ニケ` | ❌ 否（禁入公开库） | ⚠️ 仅非商用且须完整署名、同协议声明 | ❌ 否（禁商用） | M0 原样本地导入验证 |
| `ClaudeOfficial_CCBY.fbx`（`Claude · 成年`） | `ningfangtianwai-pixel/ai-girls-3d` (`v1.0.0`, `claude-adult.zip`) | `unity/Assets/AssetsRestricted/CommunityNC/ClaudeOfficial/`（`.gitignore` 强制隔离） | **CC BY 4.0**：角色模型 `Manny / ningfangtianwai-pixel`，AI Girls 3D（`https://github.com/ningfangtianwai-pixel/ai-girls-3d`，同人拟人角色名称不代表品牌官方出品；受限于底层同人角色 IP 边界，仍保留在受限目录隔离，不进公开库） | ❌ 否（受限目录隔离） | ⚠️ 需完整署名 CC BY 4.0 并说明修改内容，且仅限同人非商范围 | ❌ 否（底层同人角色 IP 须商用前独立替换） | 基于原始 260,825 面静态 `.blend` 经 Blender 5.2.6 无头脚本清理零碎浮面、UV 保边减面至 75,608 面、自建 18 骨 Unity Humanoid 骨架与网格拓扑测地 BFS 分区蒙皮（发丝/裙摆/袖口防串权重），并在 Unity 中转为 `lilToon` 材质变体 |
| `ClaudePlaceholder.vrm`（已降级为本地备选回退） | 开发者自捏 VRoid Studio 导出（2026-12-27，`20,075,712` B，VRM 1.0，~36.7k 面 / 45 弹簧链 / 182 关节 / 28 碰撞体） | `unity/Assets/AssetsRestricted/CommunityNC/ClaudePlaceholder/`（`.gitignore` 强制隔离） | 作者 `zqz` 自有占位模型；内嵌 VRM 1.0 元数据当前为 `avatarPermission: onlySeparatelyLicensedPerson`、`commercialUsage: personalNonProfit`、默认禁改与禁再分发 | ❌ 否（本地占位不入公开库） | ⚠️ 仅本机备选（已由 `ClaudeOfficial_CCBY.fbx` 优先覆盖） | ❌ 否 | M0 初期占位，保留于本机做 VRM 回归验证 |
| Mixamo 基础移动动画（`Idle` / `Run` / `Jump` / `Fall` / `Dodge`）与战斗动画（`Claude_Attack1-3` = Standing Melee Attack Horizontal / Backhand / Downward，`DeepSeek_Attack` = Standing 1H Magic Attack 01，`DeepSeek_Cast` = Standing 2H Magic Attack 01） | Adobe Mixamo（2026-12-27 用户账号导出，X Bot，`FBX for Unity` / `Without Skin` / `30fps`；战斗动画无 In Place 选项，导入时锁定 Root XZ） | `unity/Assets/AssetsRestricted/FreeLicensed/Mixamo/`（`.gitignore` 强制隔离） | **Adobe Mixamo Terms**：可随游戏成品免版税发布（含商用），**禁止**以原始/可提取资产包形式二次分发 | ❌ 否（禁入公开库） | ✅ 是（随编译后包体） | ✅ 是（随编译后包体） | Humanoid 重定向、原地锁 Root；战斗片段按手部峰值速度自动定位出招帧并截取窗口（M1 占位，Claude 的三段为斧技动作，M3 换细剑动作包） |
| 公开占位角色（程序化校准几何体） | 自研代码生成 | `unity/Assets/_Project/Runtime/Characters/` | 项目自有代码 | ✅ 是 | ✅ 是 | ✅ 是 | 无 |

> **分享构建前必查**：导出任何对外试玩包前，须核对 Unity `BuildReport` 的 `PackedAssetInfo.sourceAssetPath`，并排查 `StreamingAssets/` 与 `Resources/` 自动打包内容，确保未混入不合规受限资产。
