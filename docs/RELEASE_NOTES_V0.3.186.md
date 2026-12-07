# V0.3.186 — 先古之民「额外给遗物」一次都没生效；不入池的卡 / 遗物在百科里永远锁着

用户报：

> 给先古之民添加遗物的功能貌似没有发挥出效果，测了五六把一次都没有见过。
> 而且为什么不入池的卡牌和遗物在百科中一直被锁着无法查看。

两个问题都查到了，都是生成端的 bug。

## 一、先古之民「额外给的遗物」永远加不上（反射找错了重载）

### 真因

`AncientPatchGen` 生成的 `ForgeAncientRelicReplace.MakeOption` 里，反射找的是：

```csharp
AccessTools.Method(typeof(AncientEventModel), "RelicOption",
    [typeof(RelicModel), typeof(string), typeof(string)]);   // ← 这个重载不存在
```

本体实际只有：

```csharp
// AncientEventModel.cs:259（两个参数；内部自己接好「选中 → 获得遗物 → Done()」）
protected EventOption RelicOption(RelicModel relic, string pageName = "INITIAL")

// EventModel.cs:629（三参数，但第二参是 Func<Task>，不是 string）
protected EventOption RelicOption(RelicModel relic, Func<Task>? onChosen, string pageName = "INITIAL")
```

所以 `AccessTools.Method` 每次都返回 **null** → `MakeOption` 抛「找不到本体的 RelicOption 方法」→
`Append` 的 `catch` 把它吞掉（只写一行 `Log.Error`）→ 选项**永远加不上**。
表现就是：配置里明明加了 8 位先古之民的额外遗物，玩五六把一次都没见过。

### 改法

- 反射改为本体真实存在的两参数重载 `RelicOption(RelicModel, string)`；
- 本体这个重载内部会 `relic.AssertMutable()`，所以传之前先 `ModelDb.Relic<T>().ToMutable()`
  （本体自己的 `RelicOption<T>()` 也是这么写的）；
- 另外：效果库没读到（没填解包工程）时 `FindAncient` 为 null，以前会**整段静默不生成**；
  现在「额外给的遗物」只需要事件类名，会用 `DARV → Darv` 推导继续生成。

更新后重新生成 + 重建，进先古之民事件应该能看到多出来的那个遗物选项；日志里会有：

```text
<ModId> - <先古之民 Id> 的遗物选项额外加上 <你的遗物 Id>（现在：…）
```

如果日志里是「额外追加遗物选项失败」，把那一行发我（说明还有别的方法签名不对）。

## 二、不入池的卡 / 遗物在百科里永远锁着

### 真因（本体源码）

- **卡牌图鉴** `NCardLibraryGrid.RefreshVisibility()`：`_unlockedCards` 来自卡池的
  `GetUnlockedCards(...)`，而我们生成的卡池 `FilterThroughEpochs` 会把
  「没勾加入卡池 / 诅咒 / 先古卡 / 状态牌」删掉（这是为了让它们不进奖励 / 商店）——
  这些卡在图鉴里永远是 `Locked`（点不开）。
- **遗物图鉴** `NRelicCollectionCategory.LoadRelicNodes()`：
  `unlockedRelics.Contains(relic) ? (seen ? Visible : NotSeen) : Locked`，
  而 `unlockedRelics` 来自 `unlockState.Relics`（各遗物池的 `GetUnlockedRelics`）——
  没进池的自定义遗物（起始遗物 / 特殊来源）不在里面，永远锁着。

### 改法

新增生成文件 `cs/ForgeCompendium.cs`（只在有「会被池子过滤掉的自有卡 / 遗物」时才生成）：

1. `NCardLibraryGrid.RefreshVisibility` 的 Postfix：把自有卡的 ID 补进
   `_unlockedCards` + `_seenCards`（百科的显示集合）；
2. `NRelicCollectionCategory.LoadRelicNodes` 的 Prefix：把自有遗物补进
   `seenRelics` + `unlockedRelics`。

**只改百科显示**：没有动 `FilterThroughEpochs`，所以奖励 / 商店 / 掉落里仍然不会出现这些卡和遗物。

## 三、验证

`--uicheck` 新增 7 条断言：

| 断言 | 结果 |
|---|---|
| 造选项反射的是真实存在的 `RelicOption(RelicModel, string)`（不是不存在的三 string 重载） | 通过 |
| 传给 `RelicOption` 的 relic 先 `ToMutable()` | 通过 |
| （对照）全部卡入池、没有遗物 → 不生成百科补丁 | 通过 |
| 有没入池的卡 / 遗物 → 生成百科解锁补丁 | 通过 |
| 卡牌补丁在 `RefreshVisibility` 后补 `_unlockedCards` / `_seenCards` | 通过 |
| 遗物补丁在 `LoadRelicNodes` 前补 `seenRelics` / `unlockedRelics` | 通过 |
| 补丁不碰卡池 / 奖励（不含 `FilterThroughEpochs` / `CardFactory`） | 通过 |

```text
V0.3.186 开发版 --uicheck：5206 PASS / 0 FAIL
```

另外真生成一份「不入池卡 + 不入池遗物 + 先古额外遗物」的工程并 `dotnet build`：**0 错误**。

## 四、更新后要做的事

1. 换 V0.3.186 → **重新生成** → **重新构建 / 安装**（只换程序不重建，旧 dll 里还是旧代码）；
2. 先古之民多出来的遗物选项：玩一局遇到对应先古之民就能看到；日志有「额外加上」即补丁生效；
3. 百科：打开卡牌图鉴 / 遗物图鉴，没入池的那些应该不再显示锁头，点得开。

## 版本

```text
V0.3.186
```
