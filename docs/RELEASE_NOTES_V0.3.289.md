# V0.3.289 — 修复「投石」「来自炼狱」的变化卡牌效果不生效

## 问题

用户日志里两张牌都能打出去，但效果不生效：

- 「投石」（`TheDemonCard25`）：造成伤害 + 将手牌 1 张牌变为「退化」或「石化」；
- 「来自炼狱」（`TheDemonCard6`）：获得格挡 + 将弃牌堆 1 张诅咒牌变为「打击」或「防御」。

日志中两张牌反复被打出，出牌动作都正常结束，但没有后续选牌 / 变化记录，也没有异常栈。

## 直接根因

两张牌的「变化卡牌」效果都配置了：

```text
取卡方式 = 按范围随机
候选 = 2 张里选 1 张（SpawnChoice = 2）
```

`TheDemon (1).json` 的实际目标组：

| 牌 | 目标组 | 组里的卡 | 被本体过滤原因 |
|---|---|---|---|
| 投石 | 大石头 | 退化（TheDemonCurse2）、石化（TheDemonCurse3） | 自定义诅咒生成类固定 `CanBeGeneratedInCombat => false` |
| 来自炼狱 | 打防 | 打击（TheDemonStrike）、防御（TheDemonDefend） | 稀有度 `Rarity = Basic` |

生成器在「多选1 / 自己挑」的候选取样里一律调用本体
`CardFactory.GetDistinctForCombat(...)`，它内部会过 `CardFactory.FilterForCombat(...)`：

```csharp
c.CanBeGeneratedInCombat
&& c.Rarity != CardRarity.Basic
&& c.Rarity != CardRarity.Ancient
&& c.Rarity != CardRarity.Event
```

所以：

- 「打防」组里的两张 Basic 牌被整组滤掉；
- 「大石头」组里的两张自定义诅咒被 `CanBeGeneratedInCombat=false` 整组滤掉。

生成代码里于是 `__trCand.Count == 0`，`if (__trCand.Count > 0)` 整段跳过 → 选牌界面不弹、
`__trPick` 保持 null → 后续的 `CardCmd.Transform` 完全不执行。表现就是两张牌「打出去没反应」。

## 第二个隐患（随修复一起处理）

原来的候选来自 `GetDistinctForCombat`，返回的是**已经 CreateCard 过的可变战斗实例**；
选中后 `EmitTransformBody` 又执行 `CombatState.CreateCard(__trPick, ...)`，会对可变实例再
`ToMutable()`，触发 `MutableModelException`（规范模型才能绑定）。即使候选池不被滤空也会在这一步报错。

## 修复

- 生成器的共享候选助手 `EmitSpawnPickChoose`：
  - 显式卡组 / 自定义关键词 / 自定义标签 / 自定义组 → 直接从组里的规范模型名单用
    `TakeRandom` 抽候选，不再走会把基础牌 / 自定义诅咒滤掉的 `GetDistinctForCombat`；
  - 普通内置范围仍走本体 `FilterForCombat`，保持原有行为；
  - 抽完规范模型后，按用途创建**战斗实例**（卡牌变化）或**牌组实例**（全局加牌 / 变化）；
  - 「自己挑 / 先抽 N 张再挑 1 张」都走这套，保证选牌界面拿到带 Owner 的实例。
- 三个使用处：
  - 战斗内「变化卡牌」的选中结果，用 `__trPick.CanonicalInstance` 重新创建替换卡
    （同一候选可能用于变多张原卡，不能复用同一个可变实例）；
  - 全局「加牌 / 变化牌组」用 `__addPick.CanonicalInstance` / `__tgPick.CanonicalInstance`
    走 `RunState.CreateCard`。
- 这样两张牌在候选阶段不再被清空，且选中候选后不会二次 `ToMutable`。

## 验证

- 用用户的 `TheDemon (1).json` 生成这两张牌的源码（生成器检查）：
  - 投石：`__trPool` 列出 `ModelDb.Card<TheDemonCurse2>()` / `TheDemonCurse3`；
  - 来自炼狱：`__trPool` 列出 `ModelDb.Card<TheDemonStrike>()` / `TheDemonDefend`；
  - 两者候选均为 `TakeRandom(...).Select(CreateCard).ToList()`，选牌界面能拿到 2 个可选实例；
  - 变化时使用 `CreateCard(__trPick.CanonicalInstance, ...)`。
- `--uicheck`：**5521 PASS / 0 FAIL**。新增 4 条 V0.3.289 断言：
  - 变化卡的「多选1」目标组含基础牌 → 改走名单直接抽候选；
  - 目标组是自定义诅咒 → 同样绕开；
  - 普通卡池仍先过 `FilterForCombat`，且候选是实例、后续用 `CanonicalInstance` 再建；
  - 显式组的候选名单里保留两张目标卡。
- 合成工程（包含上述变化的「基础组」与「诅咒组」两张测试卡）`ModGenerator.Generate` 成功，
  `dotnet build` **0 错误**。
- 未在游戏内实机复测（生成器本机没有带 TheDemon 存档的完整游戏环境）；需要重新生成并构建模组后由用户验证。

## 更新后

1. 关闭并重新打开 Sts2CharForge，确认版本 **V0.3.289**。
2. 打开 TheDemon 存档 →「① 生成工程」→「② 一键构建 + 安装」。
3. 重启游戏测试：
   - 投石：手牌里至少有一张可变化牌时，打出后应先弹出「退化 / 石化」二选一，再选手里要变的牌；
   - 来自炼狱：弃牌堆有诅咒牌时，打出后应先弹出「打击 / 防御」二选一，再选弃牌堆里要变的诅咒。
   - 若对应牌堆里没有可变的牌（手牌为空 / 弃牌堆没有诅咒），按设计直接结束该段变化，不会弹选牌界面。

本次不需要修改 JSON；插件目录未改动、未上传。
