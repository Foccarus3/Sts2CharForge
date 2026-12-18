# V0.3.236 — 单人随机生成 / 变化不再抽到多人卡和初始卡

## 用户报告

单人模式下随机生成卡牌时会生成出：

- 多人卡（MultiplayerOnly）
- 初始卡牌（初始牌组里的基础牌）

变化卡牌（TransformCard）同样应该排除它们。

## 真因

`RubyMod (4).json` 里用了自定义关键词范围随机生成卡牌，例如：

- `Keyword:GRIND` 组里有初始牌 `RubyGlitzstrike`（Basic、在初始牌组里），
  也有多人卡 `RubyEncourage` / `RubyElegan`（MultiplayerOnly）；
- `Keyword:STEPPING` 组里有初始牌 `RubyPrecepts` 和多人卡
  `RubyDancingparty` / `RubyShortdistance`。

生成器的 `SpawnPoolExpr` 对 **自定义组 / 自定义关键词 / 标签** 是直接展开成 `CardModel` 名单的
（V0.2.308，为了能生成「基础稀有度的自定义令牌牌」），然后随机抽牌时走
`DirectSpawnCandidatesExpr`，**不会经过**本体的：

- `CardFactory.FilterForCombat`（排除 Basic）
- `CardFactory.FilterForRun`（按单/多人模式过滤 MultiplayerOnly / SingleplayerOnly）

所以随机生成和变化都可能从这些自定义关键词组里抽到初始牌或多人卡。
普通「不限 / 攻击 / 技能」卡池本来走 `GetUnlockedCards`，但自定义关键词 / 组会绕过过滤。

## 改法

`CSharpCodeGen.SpawnPoolExpr` 对**所有来源**的候选池统一追加运行时筛选：

```csharp
.Where(c => c.IsAllowedInRun(base.Owner.RunState)
         && !base.Owner.Character.StartingDeck.Any(s => s.Id == c.Id))
```

规则：

- 单人：`IsAllowedInRun` 会排除 MultiplayerOnly 卡；
- 多人：会排除 SingleplayerOnly 卡；
- 角色初始牌组里的卡，即使是 Basic 且被放进了自定义组 / 关键词组，也不会被随机生成或变成；
- 非初始牌组里的 Basic 自定义令牌牌仍然可以生成（保留 V0.2.308 的行为）；
- 覆盖 `GenerateCard`、`AddCardGlobal`、`TransformCard`、`TransformCardGlobal` 的随机池、
  「多选一」候选池和「自己挑」候选池。

## 验证

- 开发版 / 部署版 `--uicheck`：**5334 PASS / 0 FAIL**；
- 新增断言：
  - 含初始牌 + 多人卡的随机生成组池，生成代码必须有 `IsAllowedInRun` 和 `StartingDeck` 过滤；
  - 同一组的随机变化池也必须有同样过滤；
- 用 `RubyMod (4).json` 重新生成工程并构建：**0 错误**；
- 抽查 `计划转变`（Keyword:GRIND 随机生成）生成源码：候选池末尾已经带上
  `IsAllowedInRun` 与 `StartingDeck` 过滤。
- 未在游戏内实际开一局验证；本次验证的是生成源码、工程构建和自检。

## 版本

```text
V0.3.236
```
