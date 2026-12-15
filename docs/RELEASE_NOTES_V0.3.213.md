# V0.3.213 — 修复给自定义关键词后出现「步进。」重复一行

用户报告：用「刻不容缓」给牌加关键词时，原本已经有同名关键词（例如升级后的「小憩+」自带「步进」）的牌，卡面会变成：

```text
步进。
步进
获得10点格挡。
步进：获得2层再生
```

多出来的一行还带一个「。」。

## 真因

自定义关键词的显示有两套来源：

1. **设计上自带**：生成时把 `[gold]步进[/gold]` 直接写进 `cards.json` 的卡面描述；
   - 基础关键词（`KeywordIds`）；
   - 升级后获得 / 失去（`UpgradeAddedCustomKeywords` / `UpgradeRemovedCustomKeywords`）。

2. **战斗中运行时给**：`ForgeGivenKeywords` 记录这张牌被给过什么关键词，`GivenKeywordTextPatch` 负责在描述最前面拼：

```csharp
var lines = keys.Select(k => "[gold]" + GivenKeywordLoc.Title(k) + "[/gold]。");
```

问题在于：`ForgeGivenKeywords.Add` 只检查「运行时表里有没有同一个键」，**不知道这张牌设计上本来就带这个关键词**。

于是：

- 「小憩+」升级时 `UpgradeAddedCustomKeywords` 已经让静态描述里有 `步进`；
  `OnUpgrade()` 又调 `AddGivenCustomKeyword("STEPPING")`；
- 或者「刻不容缓」给一张本来就带 `步进` 的牌再加一次；
- 运行时表里有 `STEPPING` → `GivenKeywordTextPatch` 再拼一行 `[gold]步进[/gold]。`。

结果就是静态的「步进」+ 运行时的「步进。」两行。

## 改法

生成一份「原生关键词表」：

```csharp
internal static class ForgeNativeKeywords
{
    internal static bool Has(CardModel card, string key)
    {
        switch (key.Trim().ToUpperInvariant())
        {
            case "STEPPING":
                return card is RubyPrecepts
                    || ...
                    || (card is RubyNep && card.IsUpgraded)
                    || ...;
        }
        return false;
    }
}
```

由 `CardSpec` 的：

- `KeywordIds`（基础自带）；
- `UpgradeAddedCustomKeywords`（升级后自带）；
- `UpgradeRemovedCustomKeywords`（升级后失去）；

自动生成。然后：

```csharp
public static void Add(CardModel card, string key)
{
    if (ForgeNativeKeywords.Has(card, key)) return;   // 本来就有，不再加
    ...
}

public static IReadOnlyList<string> Get(CardModel card)
{
    ...
    // 升级后状态变化时，把运行时表和原生表里重复的键过滤掉
    return list.Where(k => !ForgeNativeKeywords.Has(card, k)).ToList();
}
```

- 升级后才自带的关键词（如「小憩」的 `步进`）：升级后 `Get` 把它从运行时显示里过滤掉；
- 升级后失去的关键词：升级后原生表不再算「自带」，运行时表里的标记会重新显示；
- 悬停说明同样走 `Get`，不会重复挂同一个关键词；
- 触发时机的关键词白名单 / 升级后 `is` 判据不变，原生的关键词仍然能正常触发。

## 验证

```text
开发版 --uicheck：5285 PASS / 0 FAIL
```

新增断言：

- 生成 `ForgeNativeKeywords`；
- 基础自带 / 升级后自带的关键词都被识别；
- `Add` 对原生关键词直接返回，`Get` 过滤重复项。

另用 `RubyMod (2).json` 重新生成完整工程并构建：**0 错误**。

## 使用提醒

更新的是生成器，旧 mod 不会自动变：

1. 更新到 V0.3.213；
2. 打开 RubyMod 存档；
3. 重新「生成工程」→「构建 + 安装」；
4. 进游戏看「小憩+」/ 用「刻不容缓」给牌加关键词验证。

## 版本

```text
V0.3.213
```
