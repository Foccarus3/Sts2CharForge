# V0.3.245 — 锻造遗物 / 锻造状态的触发时机补上「自己受击时（连击只算一次）」

## 用户问

> 锻造的遗物和状态的触发时机怎么没有「自己受击时」

## 真因

V0.3.223 已经把「自己受击时（连击只算一次）」加到了：

- 遗物页的触发时机（`EffectCatalog.RelicTriggers`）
- 自定义状态页的触发时机（`PowerTriggers.All`）

但锻造节点图读的是另一份 `ForgeTimings`：

1. `ForgeGraphCatalog.CoreTimings`（遗物档）漏抄了这一条；
2. `ForgeTimings.BuildAll()` 从状态页同步状态档时，有一句
   `if (t.Kind == "AttackedAlways") continue;` —— 当时留下一句
   「V0.3.223……锻造图这一轮同样先不接」。

所以普通遗物 / 普通状态的下拉里有，锻造页的【触发时机】节点里没有。
生成端（`ForgeTriggerGuardLines` / 状态 `AfterAttack` 分支）本来就认得这条时机，只是菜单被藏掉了。

## 改法

- `ForgeGraphCatalog.CoreTimings` 的 Relic 档加入：

  `AttackedAlways` —「自己受击时（连击只算一次）」— `AfterAttack`

- `BuildAll()` 删除 `AttackedAlways` 的 `continue`，Power（锻造状态）档自动从
  `PowerTriggers.All` 同步到这条；
- 语义和遗物页 / 状态页完全一致：
  - 只在一次攻击的全部命中结束后跑一次（连击只算一次）；
  - **只看这次攻击的命中里有没有自己**，即使全被格挡 / 0 伤害也触发；
  - 与「受到攻击后（连击只算一次）」的区别：后者要求 `UnblockedDamage > 0`；
  - 致死那一下仍然不触发（看 `IsDead`）。

## 范围

- 锻造 **遗物**、锻造 **状态** 的【触发时机】现在都能选到；
- 普通遗物页 / 自定义状态页本来就有的那条不变；
- 锻造 **卡牌** / 药水这次没加（用户点名的是遗物和状态）。

## 验证

- 新增 `--uicheck` 断言：
  - 锻造遗物图用 AttackedAlways 时，生成 `AfterAttack` override，并且守卫是
    `if (!command.Results.SelectMany(hits => hits).Any(r => r.Receiver == base.Owner.Creature)) return;`；
  - 锻造状态图用 AttackedAlways 时，生成 `__wasAttacked` 判据；两者都仍然生成 GainBlock 效果；
  - 两条都不带严格的 `__takenThisAttack <= 0` 门槛；
  - 遗物 / 状态时机菜单与页面那份重新双向对齐，锻造遗物守卫清单也包含这一条；
- 开发版 `--uicheck`：**5362 PASS / 0 FAIL**；
- 部署版 `--uicheck`：**5361 PASS / 0 FAIL**（部署环境少一条环境相关自检，均无失败）；
- 未在游戏内实际开局验证。

## 版本

```text
V0.3.245
```
