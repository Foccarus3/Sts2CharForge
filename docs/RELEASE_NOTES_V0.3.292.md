# V0.3.292 — 修复生成/构建时误删 `plugin_assets/enemyforge_editor/<角色>/` 的 EnemyForge 并入产物

## 问题

按用户提供的报告（真实构建日志 + V0.3.291 生成器反编译）：

- 生成器每次「生成工程 / 一键构建」会在清空旧工程后调用
  `PluginSnapshotStore.CleanupAfterClear`；
- 旧实现把「所有已安装 / 上次快照出现过的插件 id」做 `SafeFolderId` 后，
  对 `plugin_assets/<SafeFolderId(id>/` 整棵 `DeleteTree`；
- `enemyforge-editor` → `enemyforge_editor`，而 EnemyForge 的「并入」产物正好写在
  `plugin_assets/enemyforge_editor/<角色名>/`，因此被整目录删除；
- 同目录本来就混有两类文件：**生成器从插件清单拷贝的自有文件** 与
  **EnemyForge 编辑器扩展自己写入的并入产物**。旧快照 `Create` 又用
  `AddDir` 扫描整个 id 目录，导致即使把整目录删除改成逐文件删除，
  下一次仍会把并入产物当成插件副本删掉。
- 删除后，`plugin_assets/<角色>/EventForge_*.cs` 仍引用被删的
  `GeneratedEnemyForge`，构建报 6 个 CS0400。

## 修复

### 1. 清理不再按插件 id 整棵删除目录

- `PluginSnapshotStore.CleanupAfterClear` 删除了「所有已安装插件 id 对应
  `plugin_assets/<id>` 整棵删除」这一整段逻辑。
- 现在只清理快照里记录、且确认属于生成器的文件。
- 不再删除的包括：同目录下 EnemyForge 等编辑器扩展并入的 `.cs` / 图片 / `.tres` /
  本地化 JSON，以及用户手工放在 `plugin_assets/<id>/` 里的文件。
- 生成器自己拥有、但本次不再产出的旧文件仍会清掉（例如插件换版本后移除的
  `assetFiles` / `csFiles` 目标、禁用或卸载插件的自有副本）。

### 2. 快照只记录生成器自有文件（Schema 2）

- `PluginSnapshotDocument.Schema` 从 1 升到 **2**，`Files` 只记录：
  - 插件 `csFiles` / `assetFiles` 按当前存档（`{ModId}` 等占位符、通配符展开后）
    真正写入的目标路径；
  - 插件自定义页 `outputs` 写出的文件。
- 新增 `PluginGen.CopyIntoDestinationFiles`：与 `CopyInto` 使用同一套
  `ResolveFilePatterns`，只列目标，不扫描目录。
- 删除了 `PluginSnapshotStore.AddDir`（它把 `cs/Plugins/<id>/`、`plugin_assets/<id>/`
  下所有文件都记进快照）。
- 生成时即使 EnemyForge 并入文件已经存在于 `plugin_assets/enemyforge_editor/<角色>/`，
  快照也不会把这些文件算成插件自有产物。

### 3. 旧快照 / 无快照的兼容

- **旧 Schema 1 快照** 的 `Files` 是旧版按目录扫出来的，无法区分插件副本与并入产物：
  - 第一次用 V0.3.292 重新生成时，**不拿它删除任何文件**，日志会说明；
  - 本次生成结束会写出 Schema 2 快照，此后清理只针对生成器自有文件。
- **旧工程没有快照** 时同样没有 ownership：
  - 保留现有 `plugin_assets` 内容，并在日志里说明；
  - 不再因为目录名等于某已安装插件 id 就整棵删除。
- `PluginSnapshotStore.Check` 遇到旧 Schema 1 快照会提示重新生成升级；
  没有快照时的提示也改为“保留现有 `plugin_assets` 并建立自有文件快照”。

### 4. 生成流程注释同步

- `ModGenerator.Generate` 与 `ClearGeneratedProjectKeepingPluginAssets` 的注释更新为
  “只按可信快照清理生成器自有文件，不按插件 id 整棵删除目录”。
- 插件目录路径约定不变：生成器自有资源仍在 `plugin_assets/<SafeFolderId(id)>/`，
  EnemyForge 的 `res://plugin_assets/enemyforge_editor/<角色>/...` 引用路径不变，
  不需要改 EnemyForge 的 emit 模板或已生成产物。

## 验证

- 全量 `--uicheck`：**5539 PASS / 0 FAIL**（上一版基线 5534）。
  新增 / 更新断言覆盖：
  - Schema 2 快照只记生成器自有 `csFiles` / `assetFiles`，不含同目录 EnemyForge 风格
    并入 `.cs` / 图片 / 手工文件 / EventForge 引用文件；
  - 一次重新生成只删生成器自己的旧 asset，安装的并入文件与手工文件全部保留；
  - 插件换版：旧自有 asset 被清理、新 asset 正常写入，EnemyForge 文件跨连续生成稳定；
  - 旧 Schema 1 快照与无快照工程：不按插件 id 整棵删目录；
  - 禁用的 `uiA281` 自有文件被清理，但同目录手工文件与无关 `multichar` 保留。
- 用合成插件（id = `enemyforge-editor`、`csFiles` + `assetFiles`）执行两次完整
  `ModGenerator.Generate`：
  - 在第一次生成后向 `plugin_assets/enemyforge_editor/UiCheckPlugin292/` 注入
    EnemyForge 风格 `.cs` / `.png`、同目录手工文件及引用 `GeneratedEnemyForge` 的
    EventForge 风格代理文件；
  - 第二次生成后这些文件全部存在，快照 `schema=2` 且只列出
    `cs/Plugins/enemyforge_editor/EnemyForgeOwned.cs` 与
    `plugin_assets/enemyforge_editor/owned_asset.txt`；
  - 生成工程 `dotnet build` **0 警告 / 0 错误**。
- **限制**：本机没有用户报告里的真实 EnemyForge v0.12.37 / EventForge v1.20 插件包
  与 `EdrsGooglePig` 工程，未对真实 109 个 EnemyForge 产物做逐文件端到端复测；
  验证使用同 id、同目录布局的合成夹具。生成器的清理逻辑与插件包内部实现无关，
  但如需验证真实产物，需要上述两个插件包和该工程。
- 未在游戏内实机复测；本轮为自检、完整生成两次与生成工程编译。

## 更新后

1. 关闭并重新打开 Sts2CharForge，确认版本 **V0.3.292**。
2. 打开 EdrsGooglePig 存档/工程。**已经被 V0.3.291 删除的 EnemyForge 产物不会**
   被生成器自动恢复；请在 EnemyForge 里再点一次「并入」，把敌人文件重新写进
   `plugin_assets/enemyforge_editor/EdrsGooglePig/`（EnemyForge 的 `data/project.json`
   与 `emit/` 仍在，报告确认过）。
3. 点「① 生成工程」或「② 一键构建 + 安装」。此后 EnemyForge 并入的 `.cs` / 图片 /
   `.tres` / 本地化 JSON 会在每次生成和构建中保留；生成器自己的旧副本仍按快照清理。
4. 旧工程第一次升级时若看到“旧版插件快照不用于删除 plugin_assets 文件”的日志，
   属预期：本次会保留旧文件并升级为 Schema 2；下次起按自有文件清理。

不需要改 JSON；插件目录未改动、未上传。
