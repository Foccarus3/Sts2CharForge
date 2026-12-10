# V0.3.192 — 联机：状态钩子换掉引擎上下文会卡全队；从牌堆拿牌的选牌不同步

用户转来一份分析（`CipherPowerLier.cs` / `CipherCardComeOn.cs`，谎话连篇 mod）：

1. 状态「谎话连篇」在回合开始时把引擎给的 `choiceContext` **整个换成** `new BlockingPlayerChoiceContext()` ——
   单机没事，联机时选牌没进同步队列，队友的回合被一起拖住；
2. 卡「来啊，疯狗」从抽牌堆 / 弃牌堆拿牌：牌堆为空（直接返回）或只剩 1 张（引擎自动拿走、不弹窗）时
   不会产生选牌消息，出牌方的队友永远等不到 → 卡住。

这两处都是**生成器**的模板问题，已在生成端修掉，不需要再用 MSBuild / 脚本去补生成文件。

## ① 状态钩子：有引擎上下文就用引擎的

改前（生成）：

```csharp
choiceContext = new BlockingPlayerChoiceContext();   // 钩子里选牌：别让正在结算的牌卡住
```

改后：

```csharp
choiceContext ??= new BlockingPlayerChoiceContext();   // 有引擎上下文就用引擎的（联机要同步），没有才造阻塞式
```

- 单机 / 引擎确实没给上下文时：行为和以前一样（造阻塞式，选牌照弹、当场等）；
- 联机：直接用引擎的 `PlayerChoiceContext`，选牌会被排进同步队列，队友不会卡回合。

（卡牌时机那几种钩子仍然强制 `BlockingPlayerChoiceContext` —— 那是为了修「被保留」时结束回合永远卡住
的另一个问题，不在这条改动范围内。）

## ② 从牌堆拿牌：空堆跳过 + 只剩 1 张也强制弹窗

改前（生成）：

```csharp
var __taken = (await CardSelectCmd.FromCombatPile(choiceContext, PileType.Draw.GetPile(base.Owner),
    base.Owner, new CardSelectorPrefs(base.SelectionScreenPrompt, 1))).ToList();
```

改后：

```csharp
if (PileType.Draw.GetPile(base.Owner).Cards.Any()) {   // 空堆：不发起选择（否则队友等不到选牌消息）
    var __taken = (await CardSelectCmd.FromCombatPile(choiceContext, PileType.Draw.GetPile(base.Owner),
        base.Owner, new CardSelectorPrefs(base.SelectionScreenPrompt, 1)
        { RequireManualConfirmation = true })).ToList();   // 只剩 1 张也弹窗，选牌结果才同步
    if (__taken.Count > 0) await CardPileCmd.Add(__taken, PileType.Hand);
}
```

- 作用范围：`从抽牌堆 / 弃牌堆 / 消耗牌堆拿牌到手牌`（卡牌、遗物、药水三条链共用同一份发射器）；
- 卡面描述、张数、结果都不变，只是「空堆」不再发起选择、「只剩 1 张」多一次确认。

## 验证

`--uicheck` 新增 3 条断言、更新 5 条旧断言：

| 断言 | 结果 |
|---|---|
| 状态钩子里选牌不再把引擎上下文整个换掉（`choiceContext ??= …`） | 通过 |
| 拿牌前先判空（抽牌堆 / 弃牌堆） | 通过 |
| 拿牌的选牌强制 `RequireManualConfirmation`（两处） | 通过 |
| （旧）拿牌 / 遗物 / 范围回归 / Blocking 断言 | 通过 |

```text
V0.3.192 开发版 --uicheck：5229 PASS / 0 FAIL
```

另真生成一份含「从抽牌堆 / 弃牌堆拿牌 + 状态钩子选牌」的工程并 `dotnet build`：**0 错误**。

## 更新后

1. 换 V0.3.192 → **重新生成** → **重新构建 / 安装**；
2. 生成器会把这两个文件重写成上面那版（不需要 MSBuild 补丁 / `patch_cipher.py`）；
3. 联机复测：状态选牌时队友的回合不再被拖住；牌堆为空 / 只剩 1 张时不再卡住。

## 版本

```text
V0.3.192
```
