# V0.3.194 — 复制牌（CopyCard）选牌的联机适配补齐 + 同类「从战斗牌堆选牌」一起修

用户转来报告：V0.3.192 修了状态钩子上下文和「从牌堆拿牌」，但 **`Kind=CopyCard` 这条生成分支没跟上**——
生成出来仍是裸调用 `CardSelectCmd.FromCombatPile(...)`，联机时牌堆为空 / 只剩 1 张不会发选牌消息，队友卡住。

## 一、CopyCard（报告主项）

改前：

```csharp
var __copyFrom = (await CardSelectCmd.FromCombatPile(choiceContext,
    PileType.Discard.GetPile(base.Owner), base.Owner,
    new CardSelectorPrefs(base.SelectionScreenPrompt, 1))).ToList();
```

改后：

```csharp
if (PileType.Discard.GetPile(base.Owner).Cards.Any())   // 空堆：不发起选择
{
    var __copyFrom = (await CardSelectCmd.FromCombatPile(choiceContext,
        PileType.Discard.GetPile(base.Owner), base.Owner,
        new CardSelectorPrefs(base.SelectionScreenPrompt, 1)
        { RequireManualConfirmation = true })).ToList();   // 只剩 1 张也弹窗 → 才会同步给队友
    ...
}
```

- 从手牌复制（`SelectPile = Hand`）也走同一套（`FromHand` + 强制确认）；
- 张数、复制份数、目标牌堆都不变；唯一差别是「恰好剩 1 张」时多一次确认点击。

## 二、同类「从战斗牌堆自己选」的模板一起补了

按报告里的「其它值得一并检查」，把同一类遗漏都过了一遍并统一成
「空堆跳过 + `RequireManualConfirmation = true`」：

| 效果 | 位置 |
|---|---|
| `CopyCard` | 从手牌 / 抽牌堆 / 弃牌堆 / 消耗堆复制 |
| `ExhaustCard` | 自己选牌消耗 |
| `DiscardCard` | 自己选牌丢弃 |
| `UpgradeCard` | 自己选牌升级（判空还带上 `IsUpgradable`） |
| `GiveKeyword` | 自己选牌加关键词 |
| `PlaceCard` | 自己选牌放到指定牌堆 |
| `ReplayCard` | 自己选牌加重放（判空带重放过滤） |
| `TransformCard` | 自己选牌变化（两条分支） |
| `TurnEndPlay` | 自己选牌、回合结束自动打出（空堆保持空列表） |
| `TakeFromDraw / Discard / Exhaust` | V0.3.192 已修，本次保持不变 |

判定「空堆」用的是**按范围筛完之后**的候选（例如升级只数能升级的、重放只数没到上限的），
所以不会出现「牌堆有牌但都不可选」还去弹空选牌框的情况。

## 验证

`--uicheck` 新增 2 条断言、更新 5 条旧断言：

| 断言 | 结果 |
|---|---|
| 复制牌选牌前先判空（空堆不发起选牌） | 通过 |
| 复制牌选牌强制 `RequireManualConfirmation`（只剩 1 张也弹窗） | 通过 |
| （旧）消耗 / 升级 / 给关键词 / 回合结束自动打出 / 范围筛选断言 | 通过 |

```text
V0.3.194 开发版 --uicheck：5234 PASS / 0 FAIL
```

另真生成一份同时含「复制 / 消耗 / 丢弃 / 升级 / 给关键词 / 放置 / 重放 / 变化 / 回合结束打出 / 拿牌」
的工程并 `dotnet build`：**0 错误**。

## 更新后

1. 换 V0.3.194 → **重新生成** → **重新构建 / 安装**；
2. `CipherCardCamouflage.cs` 那处会变成上面的「判空 + 强制弹窗」版本，`patch_cipher.py` 可以删掉；
3. 联机复测：复制牌时牌堆为空 / 只剩 1 张不再卡队友。

## 版本

```text
V0.3.194
```
