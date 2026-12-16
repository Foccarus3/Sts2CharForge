# V0.3.222 — 修复升级后自定义关键词在卡面显示两行

用户截图：「小憩+」卡面出现两行「步进」：

```text
步进。
步进。
获得10点格挡。
步进：获得2层再生
```

用户要求：保留不带句号的那一行，去掉带句号的另一行。

## 真因

同一个自定义关键词有两套显示来源：

1. **设计上自带**（静态）：生成器写进 `cards.json` 的卡面描述。  
   「小憩」的 `UpgradeAddedCustomKeywords = ["STEPPING"]`，升级后静态描述里会有：

   ```text
   [gold]步进[/gold]
   ```

   这一行**不带句号**（`KeywordGen.CardTextFor` 按 V0.3.52 的自定义关键词规则生成）。

2. **运行时给关键词**：`ForgeGivenKeywords` + `GivenKeywordTextPatch`，它会给关键词拼成：

   ```text
   [gold]步进[/gold]。
   ```

   带句号，并且会加在描述最前面。

「小憩」升级时 `OnUpgrade()` 会调用：

```csharp
this.AddGivenCustomKeyword("STEPPING");
```

于是升级后的牌同时有：

- `cards.json` 里的静态 `[gold]步进[/gold]`；
- 运行时表里的 `STEPPING`，被 `GivenKeywordTextPatch` 再拼一行 `[gold]步进[/gold]。`。

V0.3.213 增加了 `ForgeNativeKeywords` 在运行时表读取阶段过滤升级自带关键词；本案再往前一步：**升级时根本不再把「升级获得的自定义关键词」写入运行时表**。这样无论 NativeKeyword 表是否命中，都不会再出现运行时那一行。

## 改法

`CSharpCodeGen` 的 `OnUpgrade()` 生成里：

- 保留 `UpgradeAddedCustomKeywords` 的静态卡面描述（`cards.json`，不带句号）；
- 保留 `ExtraHoverTips` 的升级后悬停说明；
- **删除** `this.AddGivenCustomKeyword("STEPPING")` 这一条运行时写入（升级后自动获得的关键词不是「战斗中给关键词」）；
- 条件判定继续由 `IsUpgraded + 卡牌类型白名单` 兜底，不依赖运行时表；
- 战斗中真正由效果「给予」的自定义关键词仍走 `ForgeGivenKeywords`，和以前一样；
- `ForgeNativeKeywords` 继续保留，防止战斗中给一张本来就有该关键词的牌时重复显示。

## 验证

```text
开发版 / 部署版 --uicheck：5305 PASS / 0 FAIL
```

用用户提供的 `RubyMod (3).json` 生成检查：

- `RubyNep`（小憩）生成的 `OnUpgrade` 中已没有 `AddGivenCustomKeyword("STEPPING")`；
- 静态 `cards.json` 仍是这一行（不带句号）：

  ```json
  "{IfUpgraded:show:[gold]步进[/gold]\n获得{Block:diff()}点[gold]格挡[/gold]。\n步进：获得{RegenPower:diff()}层[gold]再生[/gold]|...}"
  ```

- `ForgeNativeKeywords` 仍有 `card is RubyNep && card.IsUpgraded`；
- 另生成含升级自定义关键词的最小工程并构建：**0 错误**。

## 使用提示

- 请用 **V0.3.222** 重新「生成工程」→「构建 + 安装」；只替换生成器不会改变已经构建进游戏的旧 mod。
- 如果更新并重建后仍看到两行，请把生成工程里的 `cs/GivenKeywords.cs` 和 `localization/zhs/cards.json` 发来核对（重点看是否还有 `AddGivenCustomKeyword` 的旧生成内容，或是否有其他插件在加关键词）。
- `12.16.txt` 是游戏运行日志，里面没有这个关键词重复的代码路径；日志中的存档警告等与这个显示问题无关。
