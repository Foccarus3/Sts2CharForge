# V0.3.277 — 修复「把自定义状态搬到锻造布」：条件 / 触发门槛不再丢，支持恢复旧迁移

## 本次修的两个问题

### 1. 原状态有条件时，点搬迁后报「条件选项在节点图不生效」

旧版 `MigrateToGraph` 只把原 `EffectSpec` 挂到【效果】节点上，没有把它的
`Condition` 转成节点控制流。节点图校验器因此在 `UnsupportedEffectSettings` 里报错，
整份配置无法构建。

现在 `TryMigrateToGraph` 会为每条带条件的效果生成：

```text
上一块 → 【if】 → 是 → 【效果】（原 Condition 清空，由 If 管）
             ↑条件      → 后面的效果
          【条件】      否 → 后面的效果（克隆一份）
```

- `ConditionSpec` 的 `Cond / Amount / Amount2 / PowerId / Keyword / Scope / Pile / Intent`
  自动写入【条件】节点；条件数值公式写进 `Amount / Amount2` 栏（走同一套 `ForgeNumbers`）；
- 状态的旧效果条件语义是「不满足只跳过这一条效果」，所以【条件】写 `WhenUnmet=Pass`；
- 节点图的 `If` 两支执行完就返回、没有汇合点，因此条件之后的后续效果会复制到 true / false
  两条分支（同一时刻只走一条），条件不成立时后续效果不会被一起吞掉；
- 如果条件用了图里没有的 `Target / Timing / VarNames / VarDirection` 等，不能自动搬：
  整次拒绝并说明原因，旧配置原样保留。

### 2. 其他会静默丢掉的触发时机字段

`TryMigrateToGraph` 现在先做完整预检，**任何一条不能完整表达就整次拒绝，不改 ForgeGraph**：

- `TriggerAmount` 非默认 1（受伤 ≥3、每累计 N 张 / N 点能量等）——节点图没有这部分通用栏；
- 非 `PowerReached` 的 `TriggerFormula`；
- `PowerTarget=AnyEnemy`（图里只有盯自己）；
- `RequireAllTriggers` / 「同时成立」；
- 一条状态里两条触发时机共用同一个钩子（例如 `PowerChanged` + `PowerReached`）；
- VarChanged / VarReached / VarAtLeast 等节点图没有的触发时机；
- 其他会被节点图校验报错的旧 EffectSpec 栏位（值 / 次数 / 命中 = X、升级增量、SlowPercent 等）。

另外：

- `PowerReached` 的 `TriggerFormula` 现在会原样写入 `PowerAmount`（以前只写 `TriggerAmount` 常数，
  会把层数公式阈值变回固定数字）；
- 迁移后的效果都用**克隆的 EffectSpec**，旧 `Triggers` 原样保留，不再被图上的编辑连带改掉，
  可作恢复底稿；
- 建图先建临时图，通过 `ForgeGraphGen.Issues(..., PowerScope)` 的 `错误` 级校验后才赋给
  `cp.ForgeGraph`；失败只写说明，不会再有半迁移。

## 旧版本已经迁移过的状态

旧版 `MigrateToGraph` 只设置 `cp.ForgeGraph`，没有清空 `cp.Triggers`，所以原来的触发时机 /
条件 / 阈值通常都还在存档中。新增：

- 状态同时「图非空 + 旧 Triggers 非空」时，在「锻造」页 →「状态列表」显示
  `↩ 用旧版配置（修复旧迁移）` 按钮；
- 点击后确认，会清空节点图、重新让旧 `Triggers` 参与生成 —— 原条件、阈值、同时成立逻辑一起恢复；
- 旧版迁移后在图上做过的后续修改会随图失效；确认框已明确提醒，旧 Triggers 不删除；
- 校验器里「图说了算 + 页面上还有旧内容」的警告也指向这个修复入口。

## 验证

- `--uicheck`：**5470 PASS / 0 FAIL**。
  - 带 `HandAtLeast` 条件 + 后续抽牌效果的状态迁移成功、无错误级问题，
    生成源码含条件判断、Block 与两条 Draw 分支；
  - 图上效果的 Condition 已清空，旧 Triggers 的原条件仍在；恢复旧配置后旧条件重新生效；
  - 阈值、PowerTarget、同钩子多时机、RequireAllTriggers 均整次拒绝且 ForgeGraph 保持为空；
  - `PowerReached` 的触发公式 `2+1` 原样写入图节点；
  - 旧迁移修复按钮显隐、旧 Triggers 保留、克隆 EffectSpec 等断言全部通过。
- 用迁移后的条件状态实际 `ModGenerator.Generate` 生成工程并 `dotnet build`：0 错误。
- 本轮未在游戏内实际点击旧迁移修复按钮（MessageBox 确认流程）；已验证 Core 恢复逻辑、
  UI 按钮显隐和整个工程构建。
