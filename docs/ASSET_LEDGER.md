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
| Mixamo 基础移动动画（`Idle` / `Run` / `Jump` / `Fall` / `Dodge`） | Adobe Mixamo（2026-12-27 用户账号导出，`FBX for Unity` / `Without Skin` / `30fps`） | `unity/Assets/AssetsRestricted/FreeLicensed/Mixamo/`（`.gitignore` 强制隔离） | **Adobe Mixamo Terms**：可随游戏成品免版税发布（含商用），**禁止**以原始/可提取资产包形式二次分发 | ❌ 否（禁入公开库） | ✅ 是（随编译后包体） | ✅ 是（随编译后包体） | Humanoid 重定向、原地锁 Root |
| 公开占位角色（程序化校准几何体） | 自研代码生成 | `unity/Assets/_Project/Runtime/Characters/` | 项目自有代码 | ✅ 是 | ✅ 是 | ✅ 是 | 无 |

> **分享构建前必查**：导出任何对外试玩包前，须核对 Unity `BuildReport` 的 `PackedAssetInfo.sourceAssetPath`，并排查 `StreamingAssets/` 与 `Resources/` 自动打包内容，确保未混入不合规受限资产。
