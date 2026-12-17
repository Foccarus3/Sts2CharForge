# V0.3.227 — 修复「无敌」下回合格挡卡面数字比实际多一倍（臂甲预览）

用户反馈：臂甲在下回合格挡上仍然不生效，且**卡面数值与实际值不一样**。

存档：`TheDemon (5).json`，卡牌 `TheDemonCard70`（无敌）：

```text
立刻获得 16 点格挡。
下回合开始时，获得 16 点格挡。
```

## 真因

### 实际结算：臂甲只翻倍每场第一次

本体 `Vambrace` 的 `ModifyBlockMultiplicative`：

```csharp
if (TriggeringCard != null && TriggeringCard != cardSource) return 1m;
if (BlockGainedThisCombat) return 1m;
return 2m;
```

`AfterCardPlayed` 在卡牌第一次给格挡后把 `BlockGainedThisCombat = true`。  
「无敌」打出时的 **16 点即时格挡**已经用掉臂甲；下回合延迟的 16 点不是第一次，所以实际只给 16。

### 卡面预览：两条 Block 都被臂甲算成 2 倍

本体 `BlockVar.UpdateCardPreview` 把**卡牌自己**作为 `cardSource` 传给 `Hook.ModifyBlock`：

```csharp
Hook.ModifyBlock(..., cardSource: card, cardPlay: null, ...)
```

打出前 `BlockGainedThisCombat` 还是 false，所以 `Block` 和 `Block2` 两个变量在卡面上都被 Vambrace 翻倍（32 / 32），
而实际结算只有即时格挡翻倍（32 / 16）。

## 改法（生成器）

只针对**同一张牌同时有即时格挡和下回合格挡**的牌：

- 下回合格挡的动态变量改用 `ForgeFormulaBlockVar` 的预览开关
  `ignoreCardSourceInPreview: true`；
- 该变量在卡面预览时仍然走 `Hook.ModifyBlock`，**敏捷 / 虚弱照常生效**，但传入的
  `cardSource` 是 `null`，所以不会触发 Vambrace 这类依赖卡源的「每场第一次」修正；
- 即时格挡变量保持不变，仍按正常预览显示 Vambrace 翻倍；
- 实际结算逻辑不变（V0.3.221 的 `ValueProp.Move` + 原卡牌 `CardPlay` 继续生效，只是 Vambrace 自身已消耗）。

因此「无敌」在有未触发臂甲时：

- 即时格挡卡面 32，实际 32；
- 下回合格挡卡面 16，实际 16。

只有下回合格挡的牌不受这个开关影响，仍保留正常预览。

## 验证

- 开发版 / 部署版 `--uicheck`：**5316 PASS / 0 FAIL**；
- 新增断言：
  - 同牌有即时格挡时，`Block2` 变量带 `ignoreCardSourceInPreview: true`；
  - 预览变量仍叠敏捷 / 虚弱，但跳过 cardSource 依赖修正；
  - 只有下回合格挡的牌不带该开关；
- 用 `TheDemon (5).json` 检查 `TheDemonCard70` 生成源码：`Block2` 已带预览开关；
- 另生成固定值 / 公式两种「即时格挡 + 下回合格挡」最小工程并构建：**0 错误**；
- 未在游戏内实际查看卡面悬停数字，本次验证的是生成源码、最小工程构建和自检。

## 使用提示

用 **V0.3.227** 重新「生成工程」→「构建 + 安装」。

## 版本

```text
V0.3.227
```
