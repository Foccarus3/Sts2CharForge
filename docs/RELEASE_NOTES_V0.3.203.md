# V0.3.203 — 节点图【条件】引用关键词时，ForgeGivenKeywords 没生成（CS0103）

用户报：卡门 mod 构建失败，`CarmenCobaltScar.cs` / `CarmenCrimsonScar.cs` 报：

```text
error CS0103: 当前上下文中不存在名称“ForgeGivenKeywords”
```

## 真因

这两张卡的**锻造节点图**里有一个【条件】模块：

```text
Cond  = LastCardScope
Scope = Keyword:CARMENSCAR
```

生成卡牌代码时，这个条件会写：

```csharp
ForgeGivenKeywords.Get(...).Contains("CARMENSCAR")
```

但「要不要生成 `cs/GivenKeywords.cs`（含 `ForgeGivenKeywords`）」的判定
`UsesGivenCustomKeyword` 只扫描了：

- 卡牌自己的 `Condition`；
- 普通效果的 `Condition`；
- 「给予 / 生成 / 抽到加关键词」等效果。

**没有扫描节点图上的【条件】模块**，于是判定为 false，`GivenKeywords.cs` 没生成，
但卡牌代码照样引用它 → CS0103。

## 改法

`UsesGivenCustomKeyword` 增加对**所有节点图节点**的扫描：

```csharp
ForgeEffectBridge.GraphsOf(p)
    .SelectMany(g => g.Nodes)
    .Any(n => new[] { "Scope", "CardFilter", "SpawnFilter", "Filter" }
        .Any(k => EffectCatalog.IsKeywordFilter(n.Get(k))));
```

只要节点图里出现 `Keyword:XXX`（例如「上一张牌的关键词 = CARMENSCAR」），
就会生成 `ForgeGivenKeywords` 注册表，卡牌代码能编译。

## 验证

```text
开发版 --uicheck：5265 PASS / 0 FAIL
```

新增断言：

- 节点图【条件】引用关键词 → `UsesGivenCustomKeyword` 判定命中；
- 生成的 `GivenKeywords.cs` 里有 `public static class ForgeGivenKeywords`。

另把卡门这两张「创痕」卡（含它们的节点图、变化目标卡）单独抽成一个工程生成并构建：
**0 错误**（修复前会报同样的 CS0103）。

## 说明

- 这是「用到才生成」判定漏了一项，不是卡牌配置错；
- 卡门完整存档里如果还有**别的**校验错误（例如图片 / 音频路径不存在、某些效果没配完），
  那是另外的问题，会继续被校验器列出来；本次只修 `ForgeGivenKeywords` 的编译失败。

## 版本

```text
V0.3.203
```
