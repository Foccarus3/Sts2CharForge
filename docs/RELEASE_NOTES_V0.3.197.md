# V0.3.197 — 升级/局内加上的自定义关键词不触发「打关键词牌」；建筑师三句只显示一句

> 本版还包含 V0.3.196 的「全体失去格挡 try/catch 被行尾注释吞掉（CS1524/CS1513）」修复
> （该修复的说明见 `RELEASE_NOTES_V0.3.196.md`）。

## ① 升级后获得的自定义关键词不生效

### 真因

自定义关键词没有本体 `CardKeyword` 那样的 `AddKeyword/RemoveKeyword`，它们走生成的
`ForgeGivenKeywords` 运行时标记；触发时机的「只对哪类牌生效 = 关键词：XXX」会查这个标记。

但「升级后获得」这一栏以前只生成了**回读标记**（`// CET:UpgradeKeywordAdd=…`），
`OnUpgrade()` 里**一行都没写** —— 升级后拿到的关键词在运行时根本不存在：

```csharp
protected override void OnUpgrade() {
    base.DynamicVars["Damage"].UpgradeValueBy(1m);
    // ← 没有 AddGivenCustomKeyword("STEPPING")
}
```

于是「打出步进/研磨牌时触发」的那些状态 / 卡对升级后的「紧跟 / 小憩 / 卓尔不群 / 忆往昔 / 自主训练」不响应。

### 改法

1. `OnUpgrade()` 里写真正的运行时标记：

   ```csharp
   this.AddGivenCustomKeyword("STEPPING");   // 升级后获得
   this.RemoveGivenCustomKeyword("…");       // 升级后失去
   ```

2. **卡牌进战斗是克隆体**，`ConditionalWeakTable` 不会跟着克隆 —— 所以触发条件里再加一条
   「类型 + `IsUpgraded`」判断（升级状态是卡自己的字段，克隆会带上）：

   ```csharp
   (…基础白名单…) || (cardPlay.Card.IsUpgraded && cardPlay.Card is RubyKeepwith or RubyNep …)
   || (ForgeGivenKeywords.Get(cardPlay.Card).Contains("STEPPING"))
   ```

3. **条件**（不只是触发时机）里的「上一张打出的牌是某自定义关键词」也改成
   「基础白名单 + 升级后类型 + 运行时标记」，覆盖战斗中刚给关键词的牌。
4. 只配「升级后关键词」/「关键词条件」、没配「给关键词」效果时，也强制生成
   `ForgeGivenKeywords` 注册表（避免 CS0103）。

## ② 与建筑师的对话写了三句，每次只显示一句

### 推断的真因

`TheArchitect.DialogueSet` 的补丁以前第一句是：

```csharp
if (__result.CharacterDialogues.ContainsKey(charKey)) return;
```

日志里有 BaseLib 对 `THE_ARCHITECT` 的「additional interactions」检查 —— 如果它先给自定义角色塞了
一条**一句话的通用对话**，我们的 3 行对话就会被这个 `return` 直接跳过，只剩它那一句。

### 改法

- 去掉 `ContainsKey` 提前返回，**每次都覆盖**成我们配置的多行对话（`DialogueSet` 有缓存，Postfix 只跑一次）；
- 给 Postfix 加 `[HarmonyPriority(Priority.Last)]`，比别的模组的通用对话后跑，保证最后覆盖的是我们的；
- 3 行文本仍由 `AncientDialogue("", "", "")` + `PopulateLocKeys("THE_ARCHITECT")` 填。

## 验证

- 用 `RubyMod (1).json` 重新生成整份工程，对着 v115 的 `sts2.dll` 构建：**0 错误**；
- 生成结果里：5 张「升级后获得 STEPPING/GRIND」的卡 `OnUpgrade` 都有 `this.AddGivenCustomKeyword(...)`；
  关键词触发与「上一张牌是某关键词」条件都带运行时标记 + `IsUpgraded` 类型判断；
- `--uicheck`：**5244 PASS / 0 FAIL**
  - 升级后关键词写进运行时标记
  - 触发条件认升级后的卡
  - 条件也查 ForgeGivenKeywords
  - 建筑师 3 行仍生成 3 个占位
  - 不再因 ContainsKey 跳过、并最后跑

## 需要你确认的两点

1. **关键词**：你说的「其他卡的效果」是
   - A.「打出一张带某关键词的牌时」触发（`CardFilter = Keyword:XXX`），还是
   - B.「上一张打出的牌是某关键词」这种**条件**？
   两种本版都修了。如果还有具体的卡/状态没响应，把那张卡/状态生成的 `.cs` 发我。
2. **建筑师**：你说的「三句」是
   - A. 角色页的「与建筑师的结算对话」里写了三行，还是
   - B. 「先古之民 → THE_ARCHITECT」里配了 **3 段**对话（每段各若干句）？

   如果是 B，游戏每局只会**随机选一段**（这是本体行为）；想每局连续看三句，请放在**同一段**的 3 行里。
   如果 A 在 V0.3.197 下仍然只显示一句，请把生成工程的 `cs/Patches.cs` 和
   `localization/zhs/ancients.json` 发我核对。

## 版本

```text
V0.3.197
```
