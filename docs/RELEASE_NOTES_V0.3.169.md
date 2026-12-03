# V0.3.169 — 遗物不认插件触发时机（多触发时机那条路会退回 BeforeCombatStart，守卫里的 cardPlay 编不过）

用户报（附 `play_13th.zip` 插件）：

> 遗物好像不认插件的触发时机

插件自带一句说明也对上了：

> 遗物页目前**不支持插件触发时机**（生成器会把它生成成 BeforeCombatStart 并报 cardPlay 不存在）

## 一、真因：**多触发时机**那条路把插件 id 换成了「宿主钩子 id」

单条触发时机那条路（`RelicSource`）一直是对的（V0.3.66 起就认插件的 `signature`）。
出问题的是**两条以上触发时机**时走的 `EmitRelicMultiTriggerHook`：

```csharp
copy.Kind = plugTr.Hook.Trim();   // 例：PluginPlay13thCombat → "AfterCardPlayed"
```

而 `RelicTriggerSignature()` 只认**遗物内置时机 id**（`CardPlayed` / `CardResolved` / …）和**插件 id**
（靠 `PluginRegistry.TriggerOf`）。换成 `"AfterCardPlayed"` 之后两边都认不出 →
退回兜底的 `BeforeCombatStart()`，插件守卫里那句 `IsNthCombat(cardPlay, 13)` 就落进了
一个没有 `cardPlay` 参数的方法 → **CS0103**，整个 mod 编不过
（= 插件说明里那句「生成成 BeforeCombatStart 并报 cardPlay 不存在」）。

## 二、改法

多触发时机那条路对**带 signature 的插件时机**保留插件 id（不再换成宿主钩子 id），并且：

| 项 | 现在 |
|---|---|
| 钩子签名 | 用插件给的 `signature`（`public override async Task AfterCardPlayed(…, CardPlay cardPlay)`） |
| 守卫 | 汇进「合并条件」那一层（`NegateRelicGuard` 把 `if (…) return;` 变成 `if (条件)`），**不直接 return** —— 否则会把同一方法里别的触发时机一起跳过 |
| 上下文 | 由插件签名里有没有 `PlayerChoiceContext` 决定，生成本身不再造一份（避免 CS0128 重复声明） |
| 显示名 | 用插件写的 `display`（不再显示原始 id） |
| 回读标记 | 每个分支写一行 `// CET:PluginTrigger=<插件时机 id>` |
| 老式「别名」插件（没写 `signature`） | 行为完全不变：仍换成宿主钩子 id + 守卫 |

**红线**：不带插件的存档生成文本一个字都不变（那条 `pluginTrigger` 分支根本不会进）。

## 三、验证

`--uicheck` 新增 3 条断言（在原有插件触发时机那组里，用一份带 `signature` 的自检插件）：

| 断言 | 结果 |
|---|---|
| 单条时机的遗物 → 用插件给的 `AfterCardPlayed` override，不是 `BeforeCombatStart` | 通过 |
| 多时机（插件签名 + 每回合开始）→ 插件那条也用插件签名，另一条 `AfterPlayerTurnStart` 照旧 | 通过 |
| 多时机里插件守卫变成「合并条件」（`if (cardPlay.Card is not null)`）+ 带 `CET:PluginTrigger=` | 通过 |

```text
V0.3.169 开发版 --uicheck：5134 PASS / 0 FAIL
```

另外用你这份 `play_13th` 插件真生成了一份工程（遗物 = 插件时机 + 每回合开始），`dotnet build`：**0 错误**，
生成出来的遗物类里是：

```csharp
public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay) {
    // 插件触发时机：插件：本场战斗打出第 13 张牌时
    // CET:PluginTrigger=PluginPlay13thCombat
    if (Plugins.Play13th.Play13thRuntime.IsNthCombat(cardPlay, 13)) { …效果… }
}
```

## 四、注意

- 插件自己的计数器补丁（`Hook.BeforeCardPlayed`）要能挂上才会真的计数；工具这边只保证**钩子签名和守卫**正确。
- 插件说明里那段「遗物请改用『卡牌结算后』+ 条件『本回合已打出至少 13 张牌』」的绕路说法**已经不需要了**：
  现在直接把遗物的触发时机选成插件那条就行。
- 插件文件本身不用改。

## 版本

```text
V0.3.169
```

