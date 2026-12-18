# V0.3.237 — 生成 / 变化卡牌增加稀有度选择

## 需求

生成、变化的卡牌再加一个稀有度选择：

```text
不限 / 普通 / 罕见 / 稀有
```

## 界面

在效果编辑器里，取卡方式为 **「按范围随机」** 时，「范围限定」下面新增一行：

```text
稀有度（随机出什么）：不限 / 普通 / 罕见 / 稀有
```

- 「不限」= 不过滤（默认，老存档不变）
- 「普通」= Common
- 「罕见」= Uncommon
- 「稀有」= Rare
- 和「范围限定」一起用时**两个条件同时满足**（例如：攻击牌 + 稀有）
- 只在「按范围随机」时显示 / 生效；「指定卡」不受影响
- 覆盖的范围：`GenerateCard`、`TransformCard`、`AddCardGlobal`、`TransformCardGlobal` 的随机池、
  「多选一」候选池和「自己挑」候选池
- 锻造图【效果】模块也增加了同名 `SpawnRarity` 栏位和候选项（`ForgeEffectBridge` 会读 / 写回）

## 生成效果

例如随机生成一张普通攻击牌：

```csharp
.Where(c => c.IsAllowedInRun(base.Owner.RunState)
         && !base.Owner.Character.StartingDeck.Any(s => s.Id == c.Id)
         && c.Rarity == CardRarity.Common)
```

随机变化为稀有牌同理使用 `CardRarity.Rare`。

## 兼容 / 其它规则

- 默认 `SpawnRarity` 为空串（不限）：没有填写时生成源码逐字不变，回读标记也保持原样；
- 记录时只写非默认值：`CET:SpawnRarity=Uncommon`，工程回读可还原；
- V0.3.236 的随机池过滤继续保留：初始牌组和当前模式不允许的多人卡仍然不会进入随机池；
- 校验器会拒绝不认识的稀有度值；在「指定卡」/非生成类效果上填了会提示被忽略；
- 选项只有四档，没有 Basic / Ancient / Curse / Status，避免把初始牌、先古牌、诅咒牌混进普通随机。

## 验证

- 开发版 / 部署版 `--uicheck`：**5340 PASS / 0 FAIL**；
- 新增断言：
  - 稀有度候选项 = 不限 / 普通 / 罕见 / 稀有，默认不限；
  - 随机生成 `Uncommon` 会生成 `c.Rarity == CardRarity.Uncommon` 并写出 `CET:SpawnRarity=Uncommon`；
  - 随机变化 `Rare` 会生成 `c.Rarity == CardRarity.Rare`；
  - 「指定卡」/ 非生成类效果不显示稀有度行；
  - 随机池旧有的初始牌 / 多人卡过滤仍通过。
- 另生成含「随机生成 Uncommon + 随机变化 Rare」的探针工程并构建：**0 错误**；
- 未在游戏内实际开一局验证；本次验证的是界面绑定、生成源码、工程构建和自检。

## 版本

```text
V0.3.237
```
