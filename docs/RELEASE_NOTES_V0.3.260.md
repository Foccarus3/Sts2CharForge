# V0.3.260 — 修：抽牌/生成卡牌被误当「单体敌人」、组合拳的打防组池被清空

用户反馈（`TheDemon (8).json`、`godot2026-12-20T16.40.35.log`、`godot2026-12-20T16.43.30.log`）：

1. 组合拳无法生成卡牌；
2. 多人用无所畏忌就卡退；
3. 生成器更新后所有抽牌和生成卡牌的对象自动变成了默认的单体敌人。

## 3）真因：V0.3.256 把旧存档遗留的 TargetSide=Enemy 当成真选了敌人

`Draw` / `GenerateCard` 的「作用对象」是 V0.3.187 才加的；**在那之前所有老存档里这两栏的
`TargetSide` 都是默认值 `"Enemy"` —— 当时「没填」，生成端一直按自己处理**（V0.3.187 自己的
注释也写了「老默认值 Enemy = 没填」）。`TheDemon (7).json` 里 8 条 Draw / 19 条 GenerateCard
中，有 25 条存的是这个遗留 Enemy（用户已在 (8) 把其中 22 条改成 Self）。

V0.3.256 为修「指定队友生成卡牌不发动」把 `CSharpCodeGen.NeedsChosenUnit` 改成：

```csharp
|| e.Kind is "Draw" or "GenerateCard"     // 无条件
```

`NeedsChosenTarget` 再看到 `TargetSide == "Enemy"` → 这些牌全部被推成
`TargetType.AnyEnemy`，生成代码开头还插了 `ArgumentNullException.ThrowIfNull(cardPlay.Target)`。
结果就是所有老牌不管实际是抽牌/生成给自己，都突然要选敌人；`无所畏忌` 这种 Power 也带上了准星。
（新日志里能直接对上：`缔结契约` / `沉醉` / `九魔之力` 等现在 `TargetSide=Self` 的牌，
当时记录都是 `playing card ... (targeting 敌人)`。）

改法：

- `NeedsChosenUnit`：Draw / GenerateCard 只有 **`TargetSide` 真的是 `Ally` / `AllAllies`** 时
  才要 `cardPlay.Target`；遗留 `Enemy` 不再算。（Energy / Gold 的老判据保持不动，避免改动
  V0.2.306 起已有的大范围行为；它们的旧 Enemy 值由下面的读档归一处理。）
- `ProfileFactory.Normalize`：读档时把这四类玩家侧效果里遗留的 `"Enemy"` 归一回 `"Self"`。
  这样界面也不再显示已不存在的「单体敌人」档（它只是下拉里补出来的旧值）；
  (8) 里用户没改到的 `无畏之躯`、`迅击`、`残害` 三条也会在打开时自动归正。
- 生成行为回到 V0.3.256 之前：抽牌/生成给自己的牌 `TargetType.Self`、不需要目标；
  真的选了「指定队友 / 全部友方」的仍然正确用 Ally 路径（V0.3.256 的修复保留）。

## 1）组合拳无法生成牌：打防组里的两张都是初始牌，被 V0.3.236 的过滤清空

`TheDemonCard33`（组合拳）的 GenerateCard 配置：

```text
SpawnPick=Random  SpawnFilter=Group:52da0886…（组名「打防」）  SpawnChoice=2  SpawnFree=true
```

「打防」组里只有 `TheDemonStrike` / `TheDemonDefend`，恰好都是角色初始牌组里的牌。
V0.3.236 为了修「随机生成抽到初始牌」，给**所有**随机池统一加了：

```csharp
&& !base.Owner.Character.StartingDeck.Any(s => s.Id == c.Id)
```

→ 这个 2 张的组被过滤成空列表 → `__candidates.Count == 0` → 选牌界面不出现，什么都不生成。

改法：`SpawnPoolExpr` 中**用户明确点名的自定义组 `Group:xxx`** 放行初始牌（仍按
`IsAllowedInRun` 过滤单/多人限制、仍应用稀有度筛选），因为这是用户手选的「我就要这几张」；
`Keyword:` / 自定义标签那种派生组仍保留 StartingDeck 排除，V0.3.236 的修复继续有效。
组合拳现在生成：

```csharp
var __genPool = (new List<CardModel> { ModelDb.Card<TheDemonStrike>(), ModelDb.Card<TheDemonDefend>() })
    .Where(c => c.IsAllowedInRun(base.Owner.RunState)).ToList();
List<CardModel> __candidates = ...TakeRandom(__genPool.Distinct(), 2, ...);
```

## 2）多人用无所畏忌卡退：现有日志不足以确认，但能确认当时的构建处于第 3 条回归

两次新日志里没有出现 `THE_DEMON_CARD84`（无所畏忌）的播放记录，也没有与它对应的异常；
16.43.30 那份以「一名玩家死亡 → 主机主动放弃 → 退出」结束，不是硬崩栈。因此我不能说已经从
日志确认这一条的根因。

能确认的是：这两份日志期间的构建正处于第 3 条的目标回归状态。例如 `缔结契约` / `沉醉` /
`九魔之力` 的日志都是 `targeting 敌人`。旧存档的 `无所畏忌` 有两个 `GenerateCard`，按 V0.3.256
的代码会从以前日志的 `TargetType.Self (no target)`（见 `godot (96).log` L5345）变成
`TargetType.AnyEnemy` + `ThrowIfNull(cardPlay.Target)`。这次已经把它恢复为 Self。
**请更新并重新生成后再测一次**；如果还卡退，请发一份含 `THE_DEMON_CARD84` 的最新日志
（或截图看是停在目标选择 / 出牌队列哪一步），我再单独查这条。

## 验证

- 开发版 `--uicheck`：**5392 PASS / 0 FAIL**（新增 V0.3.260 目标回归、Normalize、点名组 3 条断言）；
- 用 `TheDemon (7).json`、`TheDemon (8).json` 重新生成源码核对：
  - 两类存档读入后 `Draw` / `GenerateCard` 全部归一为 `Self`（27 条）；
  - `无所畏忌`：`TargetType.Self`，`NeedsTargetNullCheck=false`（不再要敌人目标、无 ThrowIfNull）；
  - `组合拳` 的生成池只剩 `IsAllowedInRun(...)`，不再有 `StartingDeck.Any`；
- 未在游戏内实际开一局验证。

## 生效方式

更新到 V0.3.260 → **重新生成工程 → 构建 + 安装**。

## 版本

```text
V0.3.260
```
