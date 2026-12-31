# V0.3.293 — 构建失败修复：naiyi_story 等插件生成的 RitsuLib 代码自动补引用

## 问题

用户 V0.3.292 的 TheDemon 一键构建日志显示：

- 工程生成成功（日志 L672），但 `dotnet build` 失败（L674），共 **63 个 CS0246**；
- 全部错误都在 `plugin_assets/naiyi_story/NaiyiStoryGenerated.cs`：
  - `STS2RitsuLib` 命名空间找不到；
  - `ModStoryTemplate`、`ModEpochTemplate`、`EpochAssetProfile`、
    `RegisterStory`、`RegisterEpoch`、`AutoTimelineSlotAfterColumn` 等类型 / 特性找不到。

实测 `naiyi_story.zip`（V1.0.0）：

- `plugin.json` 只有 `editorExtension` 入口，没有 RitsuLib 依赖或程序集引用声明；
- 插件生成器 DLL 里嵌的 C# 模板明确引用：
  `STS2RitsuLib.Interop.AutoRegistration`、`STS2RitsuLib.Timeline.Scaffolding`、
  `STS2RitsuLib.Scaffolding.Content`，并继承 `ModStoryTemplate` / `ModEpochTemplate`；
- 插件包没有带 RitsuLib，生成器的 `.csproj` 模板此前也只引用 `libs/sts2.dll` 和
  `libs/0Harmony.dll`。

所以这是生成端缺 RitsuLib 的编译引用，不是游戏版本警告（v0.115.0 / 工具按 v0.114.0）或
插件快照不一致造成的；后两者只是独立提示。

## 修复

### 1. 检测生成的代码是否使用 RitsuLib

新增 `RitsuLibSupport`：

- 扫描工程的 `.cs` 文件（跳过 `bin`、`obj`、`build`、`.godot`、`libs`），
  查找 `using STS2RitsuLib...` 或 `STS2RitsuLib.` 引用；
- 覆盖 `cs/Plugins/...`、插件自定义页产物、`plugin_assets/...` 中由编辑器扩展
  （如 naiyi_story）写入并保留下来的 C# 文件。

### 2. 自动接入本机 RitsuLib

- 在以下位置查找完整 RitsuLib 包（`mod_manifest.json` 的 id = `STS2-RitsuLib`，
  且根目录有官方 `RitsuLib.References.props`）：
  - 存档的安装目录 / 游戏 mods 目录；
  - 游戏数据目录对应的 mods 目录；
  - 自动探测到的游戏目录；
  - 同一 Steam 库的 `steamapps/workshop/content/2868840/*` 创意工坊内容。
- 根据实际游戏版本（`release_info.json`）选择不高于该版本的 `compat/<版本>`；
  例如本机游戏 v0.115.0、RitsuLib 0.6.28 时选择 `compat/0.114.0`。
- 只复制官方 `RitsuLib.References.props`、选中的 compat 版本 DLL 和 shared DLL
  到 `<工程>/libs/RitsuLib/`；**不下载、不打包 RitsuLib 本体**，所有引用均为
  `Private=false`。
- `ProjectFilesGen.Csproj` 增加条件导入：
  ```xml
  <Import Project="$(MSBuildProjectDirectory)\libs\RitsuLib\RitsuLib.References.props"
          Condition="Exists('$(MSBuildProjectDirectory)\libs\RitsuLib\RitsuLib.References.props')" />
  ```
  没有 RitsuLib 引用的普通工程不会生成 `libs/RitsuLib/`，该 import 自动跳过。
- 在生成的 `mod_manifest.json` 中写入前置：
  ```json
  { "id": "STS2-RitsuLib", "min_version": "<复制的 RitsuLib 版本>" }
  ```
  游戏运行时仍要求实际安装并启用对应的 RitsuLib mod。
- 如果生成代码使用了 RitsuLib 但本机找不到可用包，生成阶段直接给出明确错误
  （列出引用文件和搜索到的包问题），而不是让用户对着一堆 CS0246 猜。

### 3. naiyi_story 插件包无需修改

- `naiyi_story.zip` 保持原样；它的编辑器扩展、页面和故事数据不动。
- 更新生成器后重新生成工程即可；若之前工程已有
  `plugin_assets/naiyi_story/NaiyiStoryGenerated.cs`，它会被保留并参与 RitsuLib 引用检测。

## 验证

- 全量 `--uicheck`：**5544 PASS / 0 FAIL**（上一版基线 5539）。
  新增断言：工程模板条件导入；只识别真正引用 `STS2RitsuLib` 的 C#；从本机包复制
  `References.props`、对应 compat 与 shared 引用；写入 `STS2-RitsuLib` 模组前置；
  无 RitsuLib 引用的工程不改动。
- 本机实际 RitsuLib **0.6.28** + 游戏 **v0.115.0**：
  - 生成含真实 RitsuLib 类型引用的测试工程（`using STS2RitsuLib...`、
    `ModStoryTemplate`、`ModEpochTemplate`、`EpochAssetProfile`）；
  - 生成器找到创意工坊包，选择 `compat/0.114.0`，复制 5 个引用 DLL 和
    `RitsuLib.References.props`；
  - `mod_manifest.json` 写入 `STS2-RitsuLib` 前置（0.6.28）；
  - `dotnet build` **0 警告 / 0 错误**。
- 限制：用户提供的 `naiyi_story.zip` 中 `stories.json` 为空，没有用户机器上已编辑的故事数据，
  因此没有复跑 naiyi_story 编辑器生成的原始 `NaiyiStoryGenerated.cs`；也没有用户那套
  20 个 CharForge 插件来完整复现 TheDemon 构建。验证使用 RitsuLib 实际 DLL 和等价的
  类型引用。
- 未在游戏内实机运行；本轮验证为生成器自检、完整生成测试工程和编译。

## 更新后

1. 关闭并重新打开 Sts2CharForge，确认版本 **V0.3.293**。
2. 确认游戏已安装并启用 `RitsuLib`（Steam 创意工坊 / mods 目录均可）。本机会自动探测；
   生成日志出现“RitsuLib 引用：检测到 … 使用 STS2RitsuLib”即表示已接入。
3. 打开 TheDemon，重新「生成工程」→「一键构建 + 安装」。不需要改插件包或 JSON。
4. 若日志提示找不到 RitsuLib：安装支持当前游戏版本的 RitsuLib，或确认它位于游戏
   mods / Steam 创意工坊内容中后重新生成。游戏运行时同样需要该前置。

插件目录未改动、未上传。
