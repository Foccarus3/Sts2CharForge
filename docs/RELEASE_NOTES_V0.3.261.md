# V0.3.261 — 多段攻击卡面次数接入 HitCountVar（拇指夹加成会显示）

## 用户反馈

> 在有拇指夹的情况下，次数应该直接显示拇指夹加成之后的次数，但是生成器的次数没生效

（拇指夹 Thumbscrew：「造成多段命中的攻击牌会额外命中一次。」）

## 真因

本体的拇指夹通过 `Thumbscrew.ModifyAttackHitCount` 生效，它在两处被调用：

- 实际执行攻击：`AttackCommand.ExecuteInternal` → `Hook.ModifyAttackHitCount(...)`。
  生成的多段伤害调用 `DamageCmd.Attack(...).FromCard(this, cardPlay).WithHitCount(3)...Execute(...)`，
  `.FromCard` 设好 `ModelSource`，所以**实际出段本来会被拇指夹 +1**；
- 卡面预览：本体多段攻击牌在 `CanonicalVars` 里声明 `HitCountVar`，其 `UpdateCardPreview`
  也调用 `Hook.ModifyAttackHitCount`，所以卡面「N 次」会跟着遗物变成 N+1 次。

生成器以前只写了 `.WithHitCount(3)`，**没有声明 `HitCountVar`**，自动描述/自定义描述里也是
字面量「3 次」。字面量永远不会动，所以拇指夹加成的预览次数在卡面上没生效。

## 改法

- 对 `Damage` 且固定 `RepeatCount > 1`（没有次数公式 / 不是 X 次）的效果，在 `CanonicalVars`
  里多声明本体的 `new HitCountVar("HitCount", N)`（同卡多条用 `HitCount2`… 别名）；
- 自动描述用 `{HitCount:diff()}` 占位符，不再把次数写成死字面量；
- 已保存的自定义描述也迁移：把「伤害3次」「随机敌人 3 次」这类明确属于这组多段攻击的
  数字替换成 `{HitCount:diff()}`（只改实际会用到的固定多段；不碰无关的「N 次」）；
- `ProjectRecovery` 把 `HitCount` 变量当作展示用变量过滤，不参与效果数值顺序配对，
  重新回读工程不会把后面的 Damage/Block 数值错位。

## 验证

- 用 `TheDemon (8).json` 重新生成 `自残打击`（`TheDemonCard8`）：
  - `CanonicalVars` 有 `new HitCountVar("HitCount", 3)`；
  - 描述已从「点伤害3次」变成「点伤害{HitCount:diff()}次」；
  - OnPlay 仍是 `.WithHitCount(3)`（实际段数由本体 AttackCommand 的 hook 加）；
- 探针工程（固定 3 段伤害）完整生成并 `dotnet build`：**0 错误**；
- 探针工程 `ProjectRecovery.FromProject` 回读：伤害数值 5、命中次数 3 均保留，`HasUnparsed=False`；
- 开发版 `--uicheck`：**5394 PASS / 0 FAIL**；
- 本机不能启动该游戏，**未在游戏内实际拿拇指夹验证预览**；预览链路依据本体
  `HitCountVar.UpdateCardPreview` → `Hook.ModifyAttackHitCount` → `Thumbscrew` 源码。

## 生效方式

更新到 V0.3.261 → **重新生成工程 → 构建 + 安装**。
卡面描述在重新生成时才会改为动态占位符；之前保存的自定义描述不需要手改。

## 版本

```text
V0.3.261
```
