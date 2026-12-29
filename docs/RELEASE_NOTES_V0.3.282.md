# V0.3.282 — 修复百科里大多数自定义卡点不开（只进 _seenCards 副本，没进持久化 DiscoveredCards）

## 现象与根因

用户反馈：百科里只有个别几张 TheDemon 卡能放大查看，大部分卡点不开。
`godot.log` 在打开百科期间**没有异常**（只有资源未缓存、LiuRuyan 的 badge sync 等其它日志），
因为点不开是游戏的显式 `if` 判定为 false 后直接 `return`。

本体源码的实际链路：

1. `NCardLibraryGrid.RefreshVisibility()`：
   - `_seenCards = SaveManager.Instance.Progress.DiscoveredCards.ToHashSet();` —— 这是**副本**；
   - `_unlockedCards` 由各卡池 `GetUnlockedCards(...)` 汇总。
2. `NCardLibrary.ShowCardDetail(holder)`（约 749 行）判断能不能放大：

   ```csharp
   if (SaveManager.Instance.Progress.DiscoveredCards.Contains(holder.CardModel.Id))
   {
       ...
       NGame.Instance.GetInspectCardScreen().Open(list, list.IndexOf(holder.CardModel), ...);
   }
   ```

   它查的是**持久化集合 `Progress.DiscoveredCards`**，不是 UI 的 `_seenCards`。
   搜索过滤（约 712 行）也只查这个集合。
3. V0.3.186 的 `ForgeCompendium` 在 `RefreshVisibility` 后只做了：

   ```csharp
   unlocked.Add(id);
   seen?.Add(id);      // 只改 _seenCards 副本
   ```

   这足以让卡的标题 / 描述显示出来（`GetCardVisibility` 用 `_unlockedCards` / `_seenCards`），
   但 `Progress.DiscoveredCards` 仍没有这些自定义卡的 id。于是卡面看起来“已解锁”，点击时
   `DiscoveredCards.Contains` 为 false → 无异常、直接退出。
   个别能点开的牌，是之前已经在初始牌组 / 战斗 / 游戏流程里真正进过 `DiscoveredCards` 的牌。

## 修复

`CompendiumGen` 的卡牌解锁循环补上持久化标记：

```csharp
unlocked.Add(id);
seen?.Add(id);
try
{
    MegaCrit.Sts2.Core.Saves.SaveManager.Instance.Progress.MarkCardAsSeen(id);
}
catch { }
```

- 在 `RefreshVisibility` 的 Postfix 阶段就同步 `Progress.DiscoveredCards`；
- 原有的 `OnSubmenuOpened` 兜底仍保留，两次 `Apply` 都幂等；
- 这样本 mod 的自定义卡同时在 `_unlockedCards`、`_seenCards` 和持久化的 `DiscoveredCards` 里，
  点击放大 + 搜索过滤都能通过；
- 只补本 mod 的 `p.AllCards`（TheDemon 当前 95 张自有卡，包含不入池 / 无色 / 诅咒等）。

## 需要重新生成

12 月 28 日构建的旧 `TheDemon.dll` 里仍是没有 `MarkCardAsSeen` 的旧 `ForgeCompendium`。
需要更新到 V0.3.282 生成器后**重新生成 TheDemon 工程并重新构建 / 安装**，再进百科查看。

## 验证

- `--uicheck`：**5501 PASS / 0 FAIL**；
  新增断言检查生成的 `ForgeCompendium.cs` 含 `SaveManager.Instance.Progress.MarkCardAsSeen(id)`，
  且仍包含每个自定义卡的 `ModelDb.Card<T>().Id`。
- 用带不入池卡的测试配置实际生成工程，确认 `cs/ForgeCompendium.cs` 有 `MarkCardAsSeen(id)`，
  该工程 `dotnet build` 0 error。
- 对 `TheDemon.json` 直接调用 `CompendiumGen`：`Needs=true`，源码含 `MarkCardAsSeen(id)`。
- 未在游戏内实际点击放大；本次结论来自本体 `NCardLibrary.ShowCardDetail` / `RefreshVisibility` 代码、
  `godot.log` 无异常、生成源码和编译验证。

## 附带说明

日志中 4 条 `Asset not cached: the_demon_card17 / card77 / curse1 / curse2` 是卡面资源缺失的独立问题，
不会让已满足 `DiscoveredCards` 的卡点不开；`badge sync ... 没有 NSecondaryResourceCardCostUi 子节点`
来自 LiuRuyan 的兼容日志，也与本次点击判定无关。
