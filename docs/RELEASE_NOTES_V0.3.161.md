# V0.3.161 — 「变化卡牌」勾了「直接升级」不生效

用户报（附 `godot2026-12-02T01.02.18.log`）：

> 变化的卡牌「直接升级」选项无效

## 一、真因：附加处理套错了对象（或干脆没写）

本体 `CardCmd.Transform` / `CardCmd.TransformToRandom` 的实现是**新建一张、再把原卡移掉**：
我们传进去的那个「模板卡」只是素材，**真正变出来的那张只有返回值里的 `cardAdded`**。
`CardCmd.Transform` 的返回类型（游戏 DLL 里核过）：

```text
CardCmd.Transform(original, replacement, style) : Task<CardPileAddResult?>
CardCmd.TransformToRandom(original, rng, style) : Task<CardPileAddResult>
```

而「变化卡牌」这条效果的生成端有三条分支，各自都没处理好：

| 分支 | 以前 |
|---|---|
| 指定目标卡 / 按范围随机（默认那支） | `await CardCmd.Transform(...)` 一句，**完全没写任何附加处理** —— 勾了「直接升级 / 免费」都没用 |
| 自己挑一张 / 按范围随机（带 `__made` 模板） | 附加处理套在**模板 `__made`** 上（不是最终那张新卡） |
| 选了「加上关键词」 | 只处理了关键词（这一支当时是对的），升级 / 免费仍然丢 |

所以你看到的注释里有 `CET:SpawnUp=1`（配置记住了），但生成代码里没有 `CardCmd.Upgrade` —— 不是选项没用，是生成器漏了。

## 二、改法

只要这条效果动过附加处理（`直接升级 / 本回合升级 / 免费打出 / 本回合免费 / 加上关键词`），就统一改成：

```csharp
var __tr = await CardCmd.Transform(pick, base.CombatState.CreateCard<…>(base.Owner));
if (__tr?.cardAdded is { } __trNew) {
    CardCmd.Upgrade(__trNew);          // 直接升级
    __trNew.SetToFreeThisCombat();     // 免费打出（勾了才有这两行）
    __trNew.AddKeyword(…);             // 加上关键词（勾了才有）
}
```

- `TransformToRandom` 返回不可空结构体 → `if (__tr.cardAdded is { } __trNew)`；
  `Transform` 返回可空结构体 → `if (__tr?.cardAdded is { } __trNew)`（两支写法分开，不然 CS0023）；
- 「数值 0 = 变化自己」那条（`__madeSelf`）同样改成接住返回值、把处理套到 `__selfTr.cardAdded` 上；
- **没勾任何附加处理时，生成文本一个字都不变**（红线）。

## 三、验证

`--uicheck` 新增 3 条断言（另 1 条关键词断言跟着新形状更新）：

| 断言 | 结果 |
|---|---|
| 变化 + 勾「直接升级」→ 接住返回值、对 `cardAdded` 调 `CardCmd.Upgrade` | 通过 |
| 变化 + 勾「免费打出」→ `__trNew.SetToFreeThisCombat()` | 通过 |
| （红线）没勾附加处理 → 还是原来那一句、没有 `__tr` / `__trNew` | 通过 |
| 关键词仍套在「变出来的那张新卡」上 | 通过 |

```text
V0.3.161 开发版 --uicheck：5101 PASS / 0 FAIL
```

另外真生成并 `dotnet build` 编译了三种工程（变化+升级/免费、数值 0 变自己+升级、变化无附加）：
**0 错误**。

## 四、限制

- 只改「战斗内变化」（卡牌 / 遗物 / 药水 / 自定义状态 / 锻造图都用这一份）。
  「变化牌组（全局）」那条走的是另一套 API（`RunState`），这版没动；如果它也出现同样的「升级没生效」，
  说一声我按同一套补。
- 升级是 `CardCmd.Upgrade(card)`（本体同步 API，和「生成卡牌」那条用的是同一个）。

## 版本

```text
V0.3.161
```
