# V0.3.281 — 每个存档独立启用插件、插件快照与清理、按存档外部源码

按《CharForge_每个存档独立启用插件_提案》实现。

## 1. 每个存档自己的插件启用集

- 存档 JSON 新增可选字段：

```json
"PluginSelection": {
  "Mode": "InheritGlobal",
  "Enabled": []
}
```

  - `InheritGlobal`（默认）：继续用全局 `plugins\_enabled.json`；旧存档没有该字段时等价于此。
  - `Custom`：只用 `Enabled` 里的插件 id（只存 id、不存路径/版本）。**允许覆盖全局禁用**，只影响当前存档，不改全局 `_enabled.json`。
- 新增顶层 **「本存档插件」** 页：
  - 单选：跟随全局默认 / 自定义（只影响本存档）；
  - 所有已安装插件勾选列表（名称、id、版本、作者；不可用 / 全局禁用状态）；
  - 搜索、全选、全不选、从全局复制；
  - 全局禁用但本存档启用的项标注「全局禁用，仅本存档启用」；
  - 选择未安装插件时显眼提示，生成校验器也报**错误**，不会静默跳过。
- 原来「插件」页详情里的开关改成**全局默认启用**，不再误伤自定义存档的启用集。
- 载入 / 新建 / 从存档列表载入存档时，先按该存档的启用集重新加载插件的效果种类 / 触发 / 条件 / 页面目录，再刷新 UI。
  生成器本身也会 `EnsureSelectionForProfile` 兜底，切换选择后直接生成或 CLI 生成都按存档生效。

## 2. 生成时只带所选插件 + 快照 + 清理

- `PluginGen.CopyInto` 只拷贝当前启用的插件；`WritePages` 只写启用插件的页面产物。
- 每次生成后在工程写：

```
<工程>\.forge\plugin_snapshot.json
```

  记录本次启用的插件（id / 名称 / 版本 / 作者）和生成文件清单（`cs/Plugins/<id>/...`、
  `plugin_assets/<id>/...`、插件页面 outputs）。快照**不含时间戳**，同配置两次生成仍逐字节一致。
  `export_presets.cfg` 的 `exclude_filter` 已加入 `.forge/*`，快照不会进 PCK。
- **重新生成时**：清空旧工程（仍先保留 `plugin_assets`）后：
  - 删除上次快照列出的所有插件文件（包括已取消 / 已卸载的插件、页面 outputs）；
  - 删除已安装插件 id 对应的 `plugin_assets/<id>` 旧目录，再由当前启用插件重新拷贝新文件
    （解决“禁用了插件但旧图片还在 PCK”以及同一插件换版本后旧资源仍在的问题）；
  - 无法归属到插件 / 快照的 `plugin_assets/<name>`（如 `multichar`）保留，并在日志里说明；
  - 旧工程没有快照时只按“已安装插件 id”清理 `plugin_assets/<id>`，不静默删未知目录。
- 未重新生成时修改了选择：顶部「本存档插件」页、载入存档状态、生成前日志、一键构建前日志会显示
  “插件选择与上次生成快照不一致，请先重新生成”。本工具的一键构建本身会先自动重新生成，日志会说明这一点。

## 3. 按存档的外部源码 / 资源文件（extcode 类）

- `csFiles` / `assetFiles` 的路径现在是模板，支持：
  - 占位符 `{ModId}`、`{ProfileName}`、`{CharClass}`；
  - 通配符 `*`、`**`、`?`（大小写不敏感，相对插件目录）。
- 例：同一插件写

```json
"csFiles": [
  "external/{ModId}/**/*.cs",
  "external/_common/**/*.cs"
]
```

  存档 ModId = BzblMod 时自动带入 `external/BzblMod` + `_common`，另一个存档只带自己的目录。
  通配符命中文件保持相对静态根目录的子路径（如 `external/{ModId}/sub/Two.cs` → `cs/Plugins/<id>/sub/Two.cs`），
  不会因同名覆盖；不含占位符/通配符的旧路径仍按原逻辑平铺。
- 加载插件清单时跳过对动态路径的静态存在检查，生成时才按存档展开。
- 说明：现有的 extcode 插件本身不在本仓库，未替它改 manifest；它需要把 `csFiles` 改成上述写法后才不再需要
  `sync-external.bat`。旧的静态清单仍按旧行为工作。

## 4. export_pck.ps1 管道截断

- 保留完整输出：先 `$importLog = @(& $Godot ... 2>&1)` / `$exportLog = @(& $Godot ... 2>&1)`
  把子进程输出收进数组（管道消费到底），再对这个数组 `Select-String` / `Select-Object -First` 做摘要。
- 不再把 Godot 进程 stdout 直接接到 `Select-String | Select-Object -First 5`（提前关管道会导致 savepack
  只写一部分、留下临时 .tmp 后报“没有生成 pck”）。

## 验证

- `--uicheck`：**5500 PASS / 0 FAIL**（新增 15 条，覆盖自定义启用集覆盖全局禁用、UI 同步、
  InheritGlobal 兼容、未安装插件校验、快照文件清单、过期检测、旧插件 cs/assets 清理、无关 `plugin_assets/multichar` 保留、
  旧工程无快照清理、`{ModId}` + `**` 展开、导出脚本管道与 `.forge/*` 排除）。
- 用临时插件做完整 `ModGenerator.Generate` 两次：先 Custom A，再切 Custom B；
  第二次工程里旧 A 文件消失、B 的源码 / 资源/快照存在，`dotnet build` 通过。
- 插件页面 output 的快照收集也用临时插件验证（`plugin_assets/custom_page/out.txt` 被写入快照）。
- 未改真实 `_enabled.json`，未在游戏内实际运行生成的插件；本轮验证为 uicheck、生成源码、测试工程编译与快照读写。

## 已知边界

- 旧工程没有快照且早已卸载的插件，`plugin_assets/<未知id>` 无法可靠归属，工具保留它并写信息日志（需用户手动确认删除）。
- 目前按 id + 版本比较快照；插件版本号不变但文件内容改变不会被判为过期，重新生成即可刷新。
- extcode 类插件必须采用新路径模板（见 §3）才能免手动 bat；本仓库未带 extcode 原文件，所以没有替它改。
