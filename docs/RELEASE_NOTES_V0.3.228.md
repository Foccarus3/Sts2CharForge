# V0.3.228 — 修复锻造图「从牌堆拿牌（自己选）」的非法 CardSelectorPrefs

用户截图（V0.3.219 生成的工程，卡牌「追忆」/ LiReminiscence）：

```text
CardSelectorPrefs 未包含 ExactSelectionPrompt 的定义
无法将类型“方法”转换为“decimal”
```

生成的两行问题代码：

```csharp
new CardSelectorPrefs(CardSelectorPrefs.ExactSelectionPrompt, 0,
    (int)Math.Min(..., CardPile.GetCards(...).Count))
```

## 真因（生成器）

`ForgeGraphGen` 的「从抽牌堆 / 弃牌堆 / 消耗牌堆拿牌（自己选）」分支里，V0.2.402 为了
避免「可选牌不足时卡死」，手写了一个夹取构造：

- `CardSelectorPrefs.ExactSelectionPrompt` / `CardSelectorPrefs.UpToSelectionPrompt`
  **在本体里不存在**；本体只有 Transform / Exhaust / Remove / Enchant / Discard / Upgrade / Absorb 等提示常量；
- `CardPile.GetCards(...)` 返回 `IEnumerable<CardModel>`，没有 `.Count` 属性，应写 `.Count()`。

之前卡牌链的选牌用的是 `SelectPrefsExpr`，已经会按档位生成合法构造；这条是**锻造图专用分支**
残留的旧错误写法，所以普通的卡牌选牌不报、图上「追忆」报。

## 改法（生成器）

`ForgeGraphGen` 这条分支改为：

```csharp
new CardSelectorPrefs(base.SelectionScreenPrompt, 0,
    (int)Math.Min((decimal)(张数), (decimal)(CardPile.GetCards(...).Count())))
```

- 提示语用本体合法的 `base.SelectionScreenPrompt`；
- 张数仍按实际可选牌数夹取，避免选择上限超过候选导致界面卡死；
- 计数使用 `IEnumerable` 的 `.Count()`。

## 验证

- 开发版 / 部署版 `--uicheck`：**5317 PASS / 0 FAIL**；
- 新增断言：锻造图「从弃牌堆拿牌（自己选）」不再含 `ExactSelectionPrompt` / `UpToSelectionPrompt`，
  且生成 `new CardSelectorPrefs(base.SelectionScreenPrompt, 0, ... .Count())`；
- 另生成含「卡牌触发 → 从弃牌堆拿牌（自己选）」的锻造图工程并构建：**0 错误**；
- 未在本机全量重编你的工程（缺少你的卡图与插件），请用 V0.3.228 重新生成后构建。

## 使用提示

用 **V0.3.228** 重新「生成工程」→「构建 + 安装」。旧工程里的
`LiReminiscence.cs` 不会自动变，必须重新生成。

## 版本

```text
V0.3.228
```
