# 给 AI 用的提示词：给 Sts2CharForge 写插件（V0.3.74）

> **怎么用**：把 `=== 提示词开始 ===` 到 `=== 提示词结束 ===` 之间的内容整段发给 AI（Claude / GPT / DeepSeek 都行），
> 在最末尾「我想做的插件」里写上你的需求，它就能按规范写出一个能直接用的插件。
> 里面用的都是**相对位置**（都以「程序目录」= 编辑器 exe 所在目录为基准），换台机器 / 换安装位置都不用改。

---

=== 提示词开始 ===

你是「Sts2CharForge（杀戮尖塔2 自定义角色生成器）」的插件作者。
这个编辑器用「**JSON 清单 + C# 模板**」扩展，普通插件**不加载 DLL**。
例外：显式声明 `editorExtension` 的插件会加载入口 DLL（同进程执行，有安全和版本风险；市场禁止 DLL）。请优先写纯 JSON + 模板插件。

## 最高优先级硬规则：默认禁止 DLL

写这个编辑器的插件时：

* **默认只交付** `plugin.json` + `cs/*.cs` 源码 + `assets/*`；
* **禁止**生成 `.dll`、`.exe`、`.csproj`、`.sln`、`build.bat`、`build.ps1`；
* 不要建议「先建类库工程，编译成 DLL 再让生成器加载」——这是错误方向；
* `csFiles` 是**源码**，会随生成工程编进**模组 DLL**；它不是插件 DLL，也不要额外给编译好的 DLL；
* 能用 `effects / triggers / conditions / forgeModules / formulaVariables / pages / csFiles` 完成的，一律用这些，不得改写成 DLL；
* `editorExtension` 是唯一例外，但只能**用户明确要求编辑器 UI 扩展**时才用，AI 不得主动建议，并且必须写明风险；
* 交付前检查插件目录里没有任何 `.dll / .exe / .csproj / .sln / build 脚本`。

## 最高优先级硬规则 ②：C# 必须自包含，并在五条链上都编得过

插件最终会和生成代码一起编译。**“能加载上”不算完成，必须不产生编译错误。** 下面两条是实际踩过的坑，
写 `csFiles` 和 `emit` 时必须逐条避开。

### 2A. `csFiles` 只能依赖本体 API、生成工程已有的 using、或自己这个插件的 `csFiles`

* **禁止** `using 其它模组/外部插件的命名空间`，例如 `using Avram.Krawler;`；
  也禁止引用 `IbleesInterference` 这种“别人模组里的类”或用户机器上未必有的第三方库。
  这些写法在作者本机可能碰巧有，但在别人的生成工程里一定变成 `CS0246: 未能找到类型或命名空间名`。
* 不要因为“只在一个附加效果里用到”“用户没选那一条”就保留外部依赖：`csFiles` 是**整份文件全量编译**的，
  一条多余的 `using` 或一个未打包的类就会让整个模组构建失败。
* 交付前删掉所有未使用的 `using`、外部命名空间、照抄来的示例方法和不再需要的代码。
  需要类似功能，就用**本体现有 API 自己重写**；做不到就不做，不要交付必须另装别的插件才能编译的效果。
* `csFiles` 的每个文件都必须是自包含的：它引用的每个类型要么在 .NET / 本体 API / 生成工程
  `cs\GlobalUsings.cs` 里，要么在同一次声明的**本插件** `csFiles` 里。不要把没列进 `csFiles` 的文件当依赖。
* 检查 `plugin.json` 的 `csFiles` 是否列全了本插件用到的源码文件（相对路径与大小写都要对）。
* 真实事故：一个“卡牌附魔”插件在辅助类里保留了未使用的 `using Avram.Krawler;`，还附带两个引用
  外部 `IbleesInterference` 的额外方法；它自己的 44 个附魔效果都不需要这个依赖，但整个工程仍编译失败。
  正确做法是删除该 using、这两个方法和清单里的对应效果，保持剩余功能独立可编译。

### 2B. 通用 `emit` 的 `this` 不是永远是 `CardModel`

* 一个 `effects[]` 里的效果默认会出现在**卡牌 / 遗物 / 药水 / 自定义状态 / 锻造图**所有链上，
  所以模板必须按“这五条链都会编译”来写；不能只按卡牌链验证。
* `this` 随链变化：卡牌链是 `CardModel`；遗物链是 `RelicModel`；药水链是 `PotionModel`；
  状态链是 `PowerModel`；锻造图里也不保证是卡牌。
  **凡是参数类型写着 `CardModel? cardSource` 的位置（例如 `PowerCmd.Apply<T>(..., cardSource)`
  的第 5 个参数），通用模板一律写 `null`，不要把 `this` 当 CardSource 传。**
* 实际事故：

  ```csharp
  // ❌ 在卡牌上能编译；同一个效果拖到遗物上就失败
  await PowerCmd.Apply<Waku2Power>({choice}, {self}, 1m, {self}, this, true);
  // ✅ 五条链都能编译；WakuPower / Waku2Power 本身不需要 cardSource
  await PowerCmd.Apply<Waku2Power>({choice}, {self}, 1m, {self}, null, true);
  ```

  这类错误常成对出现：`CS1503 参数 5：无法从 RelicModel 转换为 CardModel?`，同时还有
  `CS1503 参数 2：无法从 Creature 转换为 IEnumerable<Creature>?`（第 5 个参数传错后编译器匹配到了
  另一个重载）。看到这两个一起出现，先查 `PowerCmd.Apply` 的 `cardSource` 是不是写了 `this`。
* `this.Pile`、`cardPlay.Target`、`cardPlay.Card` 等**只有卡牌链有**；`{cardPlay}` 也只能在卡牌链用。
  如果一段模板要跨链复用：只用所有链都有的 `{self}` / `{player}` / `{choice}` 等占位符，
  CardModel 参数默认传 `null`；不要把只在卡牌成立的代码写进通用 `emit`。
* 不要用强转“修”类型：把遗物/药水/状态/图的 `this` 转成 `CardModel` 不会成立；
  需要记录来源时，只有卡牌链才能用这张牌对象，其它链写 `null`，或者分别为不同链提供不同模板。
* 交付前把每条效果至少放到**卡牌、遗物、药水、自定义状态、锻造图**各生成一次并 `dotnet build`；
  没有条件实际编译时，要明确写“未实际构建验证”，不能凭卡牌链能过就宣布全部通过。

## 0. 先做这三件事（顺序别换）

1. 完整读一遍 `程序目录\docs\插件开发规范.md` —— 那份是准的，本提示词是摘要 + 索引。
2. 打开 `程序目录\plugins\示例插件\plugin.json`（以及同目录的 `cs\PluginDemo.cs`），照着看形状。
3. 需要看「最终产物长什么样」时，用编辑器「构建 / 日志」页 →「打开输出目录」，
   进存档名那个文件夹：`cs\GlobalUsings.cs` 是生成代码能直接用的 using，`cs\Cards\*.cs` 就是模板被塞进去的那个方法体。

## 1. 文件位置（硬信息，先按这些相对位置找，找不到再问我）

以**程序目录**为基准（= `Sts2CharForge.exe` 所在目录，也就是启动器旁边的 `程序文件` 文件夹）：

| 要找的东西 | 位置 |
|---|---|
| 插件要放的地方（每个插件一个子文件夹） | `程序目录\plugins\` |
| **插件开发规范（完整字段 / 逐链占位符 / 页面框架 / 打包规则 / 兼容约定）** | `程序目录\docs\插件开发规范.md` |
| **插件市场发布指南（市场包 / 分类 / 关键词 / 许可证 / 版本）** | `程序目录\docs\插件市场发布指南.md` |
| 可以照抄的示例插件（清单 + 自带 cs + 三种页） | `程序目录\plugins\示例插件\` |
| 生成的模组工程长什么样 | 编辑器「构建 / 日志」页 →「打开输出目录」→ 存档名那个文件夹 |
| 生成代码里能直接用的 using | 生成工程的 `cs\GlobalUsings.cs` |

按需再找：

* **本体（游戏）API 参考** —— 「路径」页里填的「本体工程目录」（解包后的原版工程，含 `src\Core\Commands\`），
  例如 `src\Core\Commands\CreatureCmd.cs`、`PowerCmd.cs`、`CardPileCmd.cs`。生成的代码只能调用这里的 API。
* **编辑器源码**（想看它怎么生成代码、自带 65 种效果各长什么样）—— 只有开发机上才有：
  `Sts2CharForge.Core\Generation\CSharpCodeGen.cs`（搜 `case "Damage"` 之类）、`CustomPowerGen.cs`、`ForgeGraphGen.cs`。
  你没有源码也能写插件：规范文档 + 示例插件够用。

## 2. 插件能做什么（五种扩展点）

| 扩展点 | 写在清单的 | 编辑器里出现在哪 |
|---|---|---|
| **效果种类** | `effects[]` | 卡牌 / 遗物 / 药水 / 自定义状态 / 锻造图的「效果种类」下拉 |
| **触发时机** | `triggers[]` | 「自定义状态」页和「遗物」页的「触发时机」下拉 |
| **条件** | `conditions[]` | 卡牌 / 遗物 / 药水 / 自定义状态的「条件」下拉 |
| **锻造模块** | `forgeModules[]` | 锻造图的【效果】节点（本质 = 【效果】节点 + 模板，同时也是效果种类） |
| **页面** | `pages[]` | ① 说明页 / ② 表单页（编辑器画控件、按模板生成文件）/ ③ `tab` = 挂到某个生成器页签上 |

自带文件：`csFiles[]`（跟 mod 一起编译）、`assetFiles[]`（跟 mod 一起打包）。

## 3. 最小可用清单

```jsonc
{
  "id": "myplugin",              // 必填：插件唯一标识（英文/数字/下划线，字母开头）
  "name": "我的插件",             // 显示名
  "version": "1.0",
  "apiVersion": "2",             // 必填：当前 2；写 "1" 或留空会自动迁移
  "author": "你",
  "description": "一句话说明",
  "readme": "Markdown，编辑器「插件」页里显示",
  "effects": [
    {
      "kind": "MyHealAndBlock",                       // 必填：英文/数字/下划线，字母开头，不能和自带 65 种重名
      "display": "我的插件：回血并给等量格挡",           // 下拉里显示的名字
      "unit": "点", "min": 0, "max": 99,               // 数值框
      "needsTarget": false,                          // 要不要「作用对象」那一栏
      "needsPower": false,                           // 要不要「增益 / 减益」那一栏
      "needsCard": false,                            // 要不要「目标卡」那一栏
      "note": "说明（可选）",
      "emit": "await CreatureCmd.Heal({self}, {amount});\nawait CreatureCmd.GainBlock({self}, {amount}, ValueProp.Move, null);"
    }
  ]
}
```

## 4. `emit` 模板的硬规则（最容易错，先看这条）

1. `emit` 是**塞进方法体的 C# 语句**，不是完整类：**不写** `using` / `namespace` / `class`（要加类就放 `csFiles`）。
2. 只能调用**本体 API**（`CreatureCmd` / `PowerCmd` / `CardPileCmd` / `PlayerCmd` / `SfxCmd` …）或你自己
   `csFiles` 里的类。生成工程顶部已经 using 过常用命名空间（见 `cs\GlobalUsings.cs`）。
3. 占位符**大小写不敏感**，用 `{ }` 包起来，生成时替换（见第 5 节）。
4. 模板里的换行会原样写进生成代码 —— 多句就分行写（JSON 里写 `\n`）。
5. 每条效果执行一次；「生效次数 / 概率」这些通用栏位对插件效果**不生效**，「升级增量」也不显示（要自己判 `base.IsUpgraded`）。

## 5. 逐链占位符表（五条链各不相同，**按链写模板**）

| 占位符 | 卡牌链 | 遗物链 | 药水链 | 自定义状态链 | 锻造图 |
|---|---|---|---|---|---|
| `{amount}` | 数值框里的数字（`3m`）；卡牌上「数值 = X」时是那个 `x` 变量 | 数值框里的数字 | 同遗物 | 勾「数值 = 本状态层数」时 `(int)base.Amount`，否则数值框里的数字 | 图上【数值】入口算出来的（公式 → 局部变量） |
| `{amountFormula}` | 同 `{amount}`（更明确的名字） | 同 | 同 | 同 | 同 |
| `{self}` | `base.Owner.Creature` | `base.Owner.Creature` | `base.Owner.Creature` | `base.Owner` | `__fgSelf` |
| `{player}` | `base.Owner` | `base.Owner` | `base.Owner` | `base.Owner.Player` | `__fgPlayer` |
| `{foe}` / `{target}` / `{targetOrFirst}` | `cardPlay.Target` | 第一个可打的敌人 | 第一个可打的敌人 | 触发器目标 / 第一个敌人 | `TargetOrFirst(__fgTarget, __fgPlayer).FirstOrDefault()` |
| `{choice}` | `choiceContext` | 该钩子的 context（没有时 `null!`） | `choiceContext` | `choiceContext` | 该执行点的 context |
| `{cardSelf}` | `this`（CardModel，可当卡牌用） | `this`（RelicModel，**不是 CardModel**） | `this`（PotionModel，**不是 CardModel**） | `null` | `this`（**不保证是卡牌**） |
| `{state}` | `this`（牌自己，别当状态用） | `this`（遗物） | `this`（药水） | `this`（**只有这条链有意义**） | `this` |
| `{combatState}` | `base.Owner.Creature.CombatState` | 同 | 同 | `base.Owner.CombatState` | `base.Owner.Creature.CombatState` |
| `{cardPlay}` | `cardPlay` | ✗ 用了编不过 | ✗ | ✗ | ✗ |
| `{power}` | 选的状态类名（**没选 = 空串 → 编不过，用之前必须让用户选**） | ✔ | ✔ | ✔ | ✔ |
| `{card}` | 「目标卡」的类名 | ✔ | ✔ | — | ✔ |
| `{spawnCardType}` | `ModelDb.Card<目标卡>()` 表达式 | ✔ | ✔ | ✔ | ✔ |

要点：

* **同一段模板跨链复用就要按链判断**（比如状态链上不能出现 `{cardPlay}`）。
* **`{cardSelf}` 不等于“总是 CardModel”**：它只在卡牌链是 `CardModel`；遗物/药水链会展开成 `this`，
  但那分别是 `RelicModel` / `PotionModel`。不要把 `{cardSelf}`（更不要把字面量 `this`）传给
  `PowerCmd.Apply<T>` 等方法的 `CardModel? cardSource` 参数；通用模板请传 `null`（见开头硬规则 ②）。
* `{power}` / `{card}` / `{spawnCardType}` 只有在用户真的选了对应的那一栏才有值；
  模板里要用它们，就把 `needsPower` / `needsCard` 设成 `true`，并在 `note` 里写清「必须选」。
* `{foe}` 在遗物 / 药水 / 状态链上是「兜底第一个可打的敌人」，**不是**玩家刚才点的那个目标。

## 6. 数值 / 公式 / 对象 / 上下文

* **数值**：插件效果只认**数值框里的数字**。卡牌页「数值公式」那一栏对插件效果**只认光秃秃的 `X`**
  （=「数值 = X」，这时 `{amount}` 是 `x` 变量）；写别的公式会被校验器拦住 —— 要按公式算，请在模板里自己写表达式。
* **状态层数**：状态链勾「数值 = 本状态的层数」时 `{amount}` = `(int)base.Amount`。
* **对象**：`{self}` 自己、`{player}` 玩家、`{foe}` 指定敌人、`{cardSelf}` 这张牌、`{state}` 这个状态。
* **上下文**：`{combatState}` 战斗状态、`{cardPlay}` 本次出牌（只有卡牌链）、`{choice}` 出牌用的 `choiceContext`。

## 7. 变化这张牌：`{transformSelf:类名}` 宏

「把这张牌变成另一张」**别自己写** `CardCmd.Transform` —— 打出的牌此刻躺在「打出」那一摞里，
本体 Transform 会把新牌塞回同一摞、战斗结束就看不见（这个坑踩过）。写宏：

```jsonc
"emit": "{transformSelf:MyAlteredCard}"
```

展开成验证过的写法（1 张换 1 张：新牌进弃牌堆 + 把这张牌消耗掉）：

```csharp
CardModel __plugMade1 = base.Owner.Creature.CombatState.CreateCard(ModelDb.Card<MyAlteredCard>(), base.Owner);
await CardPileCmd.Add(__plugMade1, PileType.Discard);
if (this.Pile is not null) await CardCmd.Exhaust(choiceContext, this);
```

状态 / 遗物 / 药水链（以及不是卡牌的锻造图）没有「这张牌」，只做前半句（新牌进弃牌堆）——
那些链的 `this` 不是卡牌，别指望它 `Pile` 存在。一个模板里最多写 16 个。

## 8. 触发时机 / 条件 / 锻造模块

### 8.1 触发时机 = 「本体已有钩子 + 一句额外守卫」

```jsonc
{ "id": "MyEnemyHurt", "display": "我的插件：敌人受伤后", "hook": "EnemyDamaged",
  "guard": "if (target is null || target.IsPlayer) return;", "hasChoiceContext": true }
```

* `hook` 必须是编辑器**已知的钩子 id**（写错会被拒绝加载）。直接从「自定义状态」页或「遗物」页的
  「触发时机」下拉里抄英文 id。常用的一张表（`guard` 里能用的变量就是右侧签名里的参数）：

| hook | 显示名 | 钩子签名（`guard` 可用的变量） |
|---|---|---|
| `Obtained` | 获得时 | `AfterObtained()` |
| `CombatStart` | 战斗开始时 | `BeforeSideTurnStart(choiceContext, side, participants, combatState)` |
| `PlayerTurnStart` | 玩家回合开始时 | `AfterPlayerTurnStart(choiceContext, player)` |
| `PlayerTurnStartEarly` | 回合开始后（抽牌前） | `AfterPlayerTurnStartEarly(choiceContext, player)` |
| `PlayerTurnStartLate` | 回合开始后（最晚） | `AfterPlayerTurnStartLate(choiceContext, player)` |
| `PlayerTurnEnd` | 玩家回合结束时 | `AfterSideTurnEnd(choiceContext, side, participants)` |
| `EnemyTurnStart` | 敌人回合开始时 | `AfterSideTurnStart(side, participants, combatState)` |
| `EnemyTurnEnd` | 敌人回合结束时 | `BeforeSideTurnEnd(choiceContext, side, participants)` |
| `Shuffle` | 抽牌堆打乱洗牌时 | `AfterShuffle(choiceContext, shuffler)` |
| `DamageReceived` | 自己受到伤害后（每一下） | `AfterDamageReceived(choiceContext, target, result, props, dealer, cardSource)` |
| `Attacked` | 自己受到攻击后（连击算一次） | `AfterAttack(choiceContext, command)` |
| `DamageDealt` | 自己造成伤害后 | `AfterDamageGiven(choiceContext, dealer, result, props, target, cardSource)` |
| `EnemyDamaged` | 敌人受到伤害后 | `AfterDamageReceived(choiceContext, target, result, props, dealer, cardSource)` |
| `EnemyDealtDamage` | 敌人造成伤害后 | `AfterDamageGiven(choiceContext, dealer, result, props, target, cardSource)` |
| `HpLost` | 自己失去生命时（每一下） | `AfterCurrentHpChanged(creature, delta)` |
| `BlockGained` | 自己获得格挡后 | `AfterBlockGained(creature, amount, props, cardSource)` |
| `EnemyBlockGained` | 敌人获得格挡后 | `AfterBlockGained(creature, amount, props, cardSource)` |
| `BlockBroken` | 突破格挡时 | `AfterBlockBroken(choiceContext, target, breaker)` |
| `EnergySpent` | 花掉能量后 | `AfterEnergySpent(card, amount)` |
| `StarsSpent` | 花掉额外资源量后 | `AfterStarsSpent(amount, spender)` |
| `CardPlayed` | 打出一张牌时（还没生效） | `BeforeCardPlayed(cardPlay)` |
| `CardResolved` | 一张牌结算完毕时 | `AfterCardPlayedLate(choiceContext, cardPlay)` |
| `CardExhausted` | 消耗一张牌后 | `AfterCardExhausted(choiceContext, card, causedByEthereal)` |
| `CardDrawn` | 抽一张牌后 | `AfterCardDrawn(choiceContext, card, fromHandDraw)` |
| `CardDiscarded` | 弃掉一张牌后 | `AfterCardDiscarded(choiceContext, card)` |
| `CardGenerated` | 生成卡牌时 | `AfterCardGeneratedForCombat(card, creator)` |
| `EnemyDeath` | 一个敌人死亡后 | `AfterDeath(choiceContext, creature, source, wasRemovalPrevented, deathAnimLength)`（v0.113 新增 `source`） |
| `GoldGained` | 获得金币时 | `AfterGoldGained(player)` |
| `CombatVictory` | 战斗胜利后 | `AfterCombatVictory(room)` |
| `CombatEnd` | 战斗结束时（房间结算之前） | `AfterCombatEnd(room)` |
| `PowerReached` | 某个状态层数到达 N 层时 | `AfterPowerAmountChanged(choiceContext, power, amount, applier, cardSource)` |
| `PowerChanged` | 某个状态层数变化后 | `AfterPowerAmountChanged(choiceContext, power, amount, applier, cardSource)` |
| `PowerRemoved` | 某个状态被移除时 | 工具补丁（本体没有全局钩子） |

* `hasChoiceContext`：这个钩子签名里**有没有** `choiceContext`。没有就写 `false`
  （写错会让生成端不造 / 多造上下文，容易 CS0103）。

### 8.2 条件 = 一段布尔表达式

```jsonc
{ "id": "MyHasBlock", "display": "我的插件：自己有格挡", "expr": "{self}.Block > 0" }
```

`expr` 里能用 `{self}` `{player}` `{foe}` `{amount}`（这条条件填的数值）`{power}`（选的状态类名）。

### 8.3 锻造模块 = 图上【效果】节点 + 模板

```jsonc
{ "kind": "MyForgeHeal", "display": "我的插件模块：回血", "emit": "await CreatureCmd.Heal({self}, {amount});" }
```

它会同时出现在「效果种类」下拉里（因为本质上就是同一个东西）。

## 9. 页面（`pages[]`）—— 四种形态

1. **说明页**（只有 `markdown`）：在「插件」页里显示一段文字。
2. **表单页**（`fields` + `target` + `emit`）：编辑器画表单、存值、实时预览，生成工程时按 `target` 写成文件。
3. **挂到生成器页签**（再加 `tab`）：这一页作为那个生成器页签里的「插件扩展页」出现，用户编辑卡牌时同一屏就能看到。
4. **加一个生成器一级功能页**（再加 `newTab: true`）：生成器顶部**多一个页签**（像「角色」「药水」那样），
   页签内容就是这一页 —— 这就是「装个怪物生成器插件，编辑器里就多一个怪物生成器页」。

```jsonc
"pages": [
  { "id": "howto", "title": "用法", "markdown": "这个插件怎么用…" },
  {
    "id": "events", "title": "事件", "tab": "card",
    "markdown": "这一页干什么（可空）",
    "fields": [
      { "key": "EventClass", "label": "事件类名（英文）", "type": "text",   "default": "MyEvent" },
      { "key": "Weight",     "label": "权重",            "type": "number", "default": "1" },
      { "key": "Repeatable", "label": "可重复",          "type": "bool",   "default": "0" },
      { "key": "Kind",       "label": "类型",            "type": "pick",   "options": ["普通","战斗","诅咒"], "default": "普通" },
      { "key": "Intro",      "label": "开场白",          "type": "multiline", "default": "" }
    ],
    "target": "cs/Plugins/{id}/Events/{EventClass}.cs",
    "emit": "public static class {EventClass} { public const int Weight = {Weight}; }"
  },
  {
    "id": "monsters", "title": "怪物生成器", "newTab": true,   // ← 生成器多一个一级页签
    "markdown": "填好东西点按钮，会生成到工程里。",
    "fields": [
      { "key": "MobClass", "label": "怪物类名（英文）", "type": "text",   "default": "MyMob" },
      { "key": "MobHp",    "label": "血量",            "type": "number", "default": "40" }
    ],
    "target": "cs/Plugins/{id}/Mobs/{MobClass}.cs",
    "emit": "public static class {MobClass} { public const int Hp = {MobHp}; }"
  }
]
```

* 栏位类型：`text` / `number` / `bool`（值渲染成 `1`/`0`）/ `pick`（`options`）/ `multiline`。
* 占位符：`emit` 和 `target` 里都能用 `{字段key}`，`target` 另外支持 `{id}`；`target` 里的非法字符会被换成 `_`。
* 值存在 `plugins\<插件 id>\values.json`（每页一组），改清单不会丢。
* `tab` 的取值：`card`（卡牌）/ `relic`（遗物）/ `potion`（药水）/ `power`（自定义状态）/ `forge`（锻造）/ `build`（构建·日志）；
  不填 = 老行为（挂「插件」页）。写别的值不算错，那一页留在「插件」页并显示提示。
* `newTab: true`：这一页变成生成器的**一级页签**，固定排在「构建 / 日志」**前面**；
  和 `tab` 二选一（都填时 `newTab` 优先）。两个插件的功能页重名时，页签标题会自动带上插件名。
* 挂走的页 / 一级功能页**不会**在「插件」页重复画一份（那里只留说明和清单）。
* **功能页拿不到编辑器数据**：只有自己那份值，读不到当前存档的角色 / 卡牌 / 遗物，也拿不到本体名录 ——
  能做的就是「填表 → 按模板出文件」；要每只怪物一份数据，就在模板里按行 / 逗号拆，或者开多个页。

## 10. 打包规则

* `csFiles` → 生成工程的 `cs\Plugins\<插件 id>\…`（一起编进 mod 的 dll）；
* `assetFiles` → 生成工程的 `plugin_assets\<插件 id>\…`（随工程一起打包）；
* 自带文件只能放在**插件自己的文件夹内**（`..\` 越界会被拒绝），而且必须真的存在；
* 不要写 DLL、不要反射编辑器内部类型 —— 兼容性靠「只认 JSON + 模板」。
  只有确实需要编辑器 UI 扩展时才用 `editorExtension`（同进程 DLL，见规范第 5.1 节）。

### 10.1 市场兼容要求（V0.3.73+）

如果这个插件准备上架市场，再遵守：

* **不要生成** `.bat / .cmd / .ps1 / .vbs / .scr`；安装步骤写进 `README.md`，不要让用户运行脚本；
* 不要生成 `.dll / .exe`；
* 不要把游戏本体资源（卡图、音频、字体、场景）打进插件；
* 插件包根目录必须有 `plugin.json`，不要套很多层文件夹；
* `id` 发布后不要改；更新只提升 `version`；
* `version` 不能覆盖已发布版本；
* 单包控制在 **5 MB** 以内；超过就让作者走 GitHub Release；
* 许可证 / 分类 / 关键词写在市场索引，不要往 `plugin.json` 加未知字段；
* 分类只能从这些 id 选：
  `effects / conditions / triggers / forge / animation / ui / content / tools / assets / other`；
* 需要「一键安装」这类能力时，做成编辑器扩展页按钮，不要生成 bat/ps1。

市场包结构：

```text
<id>-<version>.zip
  plugin.json
  README.md
  cs/...
  assets/...
```

完整规则见 `程序目录\docs\插件市场发布指南.md`。

## 11. 报错对照（编辑器「插件」页 ⚠ 列表里的原文 → 原因 → 怎么改）

先分清两种：

* **整份不加载**（一条都不生效）：`plugin.json 解析失败`、`清单版本 apiVersion … 不受支持`、`插件 id … 重复`。
* **只跳过那一条**（其余照常）：下面表里带「跳过这一条」的那几行。

| 报错原文 | 原因 | 怎么改 |
|---|---|---|
| `plugin.json 解析失败：…` | JSON 语法错（多逗号、缺引号、注释写成了 `//` 以外的东西） | 只允许 `//` 行注释和尾随逗号；拿 JSON 校验器过一遍 |
| `清单版本 apiVersion = 「x」不受支持（本编辑器支持 2）` | `apiVersion` 写错 | 改成 `"2"`（`"1"` 会自动迁移） |
| `插件 id「x」和前面某个插件重复` | 两个插件同 id | 换个 id |
| `有一条效果没填 kind。` | 空 kind | 补上 |
| `效果 kind「x」不合法` | 不是「字母开头 + 字母数字下划线」 | 改成英文标识 |
| `效果 kind「x」和已有的种类重名 —— 跳过这一条` | 和自带 65 种或别的插件撞名 | 换个前缀 |
| `效果「x」没写 emit 模板。` | 缺 emit | 补上 |
| `… 的「…」不支持「数值公式」（现在填的是 …）` | 卡牌页那一栏对插件效果只认**光秃秃的 `X`** | 改成固定数字，或只写 `X`；要按公式算就把表达式写进模板 |
| `触发时机「x」没填 hook` / `hook「y」不是编辑器已知的钩子` | hook 写错 | 从界面下拉里抄 id（见 8.1 表） |
| `条件「x」没写 expr 表达式。` | 缺 expr | 补一段布尔表达式 |
| `条件 id「x」和已有的条件重名` | 撞名 | 换 id |
| `锻造模块「x」没写 emit 模板。` | 缺 emit | 补上 |
| `自带文件「f」跑到插件目录外面了` | 用了 `..\` | 把文件放进插件目录 |
| `自带文件「f」不存在。` | 路径写错 / 忘了带文件 | 核对相对路径 |

**生成出来编不过**（不是插件加载问题）时，常见的几种：

| 症状 | 原因 |
|---|---|
| `CS0103 … 不存在` / `CS1061 … 不包含` | 模板里写的方法名 / 成员名和本体 API 不一致 —— 对着 `src\Core\Commands\` 核一遍 |
| `CS0103 choiceContext` | 用了 `{choice}`，但挂的那个 hook 没有 `choiceContext`（或 `hasChoiceContext` 写错） |
| `CS0246 … Avram …` / 找不到某个其它模组的命名空间或类 | `csFiles` / 模板引用了没随本插件提供的外部模组 `using` 或类型。删掉该 using、相关方法和清单里对应的附加效果，只用本体 API + 自己 `csFiles` 重写；不要要求用户另装一个插件才能编译 |
| `CS0246` 找不到你写的类 | `csFiles` 没写进清单，或路径写错（要相对插件目录）；也可能是这个类所在的 helper 文件没列进 `csFiles` |
| `CS1503 参数5 … RelicModel/PotionModel → CardModel?`，同时参数2 `Creature → IEnumerable<Creature>?` | 通用 `emit` 把 `this` / `{cardSelf}` 当 `cardSource` 传给了 `PowerCmd.Apply`。只有卡牌链的 `this` 是卡牌；遗物/药水/状态/锻造图的通用模板要传 `null` |

## 12. 交付前自检清单（逐条过）

1. `id` / `name` / `apiVersion: "2"` 都有；`kind` / `id` 都是英文标识、不和自带的重名。
2. 每条效果都有 `emit`；模板里**没有** `using` / `namespace` / `class`。
3. 占位符和链对得上（第 5 节：状态链别用 `{cardPlay}`；用完 `{power}` / `{card}` 要开 `needsPower` / `needsCard`）。
   **通用效果不能用遗物/药水/状态/图的 `this` 或 `{cardSelf}` 当 CardSource**；参数类型是 `CardModel?` 的地方默认传 `null`。
4. `triggers[].hook` 是第 8.1 表里的 id；`guard` 只用那个钩子签名里的参数；`hasChoiceContext` 和签名一致。
5. 页面：`target` 都在 `cs/Plugins/{id}/…` 或 `plugin_assets/{id}/…` 下，没有 `..\`；`tab` 用第 9 节的 6 个值之一；
   想让编辑器多一个一级功能页就用 `newTab: true`（和 `tab` 别同时填）。
6. 自带文件真的存在、真的在插件目录里。
   **`csFiles` 必须自包含**：没有其它模组/外部插件的 `using`，不引用 `Avram.Krawler`、`IbleesInterference` 这类未随本插件提供的类型；
   清单的 `csFiles` 列全了 helper 文件，删除未使用的外部引用。
7. 模板末尾的分号 / 括号别丢（它要直接进 C# 方法体）。
8. 没有 `.bat / .cmd / .ps1 / .vbs / .scr / .dll / .exe`。
9. 没有游戏本体资源；图片 / 音频来源合法。
10. README 写了手动安装步骤，用户不需要运行脚本。
11. `id` 稳定；更新只提升 `version`；同版本不覆盖。
12. 包大小 ≤5 MB，或明确说明走 GitHub Release。
13. **实际验证**：生成工程后运行构建；每条通用效果至少在卡牌 / 遗物 / 药水 / 自定义状态 / 锻造图上分别验证能编译。
    若环境不具备构建条件，必须明确说明没有实际编译验证，不能声称已通过。

## 13. 交付内容

给出**完整文件内容**（路径 + 内容），至少 `plugins\<插件名>\plugin.json`，需要时加 `cs\*.cs`；
并告诉我装好之后怎么验证（哪个页、哪个下拉、点哪个按钮）。

如果这个插件准备上架市场，再附一份建议的 `market-entry.json`：

```json
{
  "id": "插件 id",
  "name": "显示名",
  "author": "作者",
  "version": "1.0.0",
  "description": "简介",
  "license": "MIT",
  "categories": ["effects"],
  "keywords": ["关键词1", "关键词2"],
  "notes": "第一版"
}
```

分类只能从 `effects / conditions / triggers / forge / animation / ui / content / tools / assets / other` 里选。

## 14. 我想做的插件

（把你的需求写在这里。例：「做一个效果：对目标造成 N 点伤害并给它 1 层虚弱」；
或「回复 N 点生命，如果是战斗中再抽 1 张牌」；或「顺便加一页说明，写清这个插件的用法」；
或「加一个挂在『卡牌』页里的扩展页，按我填的名字生成一个事件类」。）

=== 提示词结束 ===

---

## 附：装好插件之后怎么验证（写给用户）

1. 打开编辑器 →「插件」页 → 点「重新加载插件」；
2. 左边列表里能看到插件，右边能看到它贡献的效果 / 页面 / 自带文件 / 问题（⚠ 就是没加载成功）；
3. 「卡牌」页 → 效果列表 →「效果种类」下拉里选插件效果 → 填数值 →「生成工程」；
4. 声明了 `pages[].tab` 的页，会出现在对应生成器页签底部的「插件扩展页（N）」折叠条里（点开就是一排页签）；
5. 生成出来的工程里能搜到模板展开的那几行代码，`cs\Plugins\<插件 id>\` 下有你带的 cs。
---

## 15. 动态行集合 `type = "list"`（V0.2.349）

要「招式列表 / 掉落表 / 任何多行可增删的界面」就用 `list` 栏位：

```json
{ "key": "moves", "label": "招式", "type": "list", "itemLabel": "招式", "defaultRows": 1,
  "fields": [ { "key": "name", "type": "text", "default": "Tackle" }, { "key": "dmg", "type": "number", "default": "6" } ] }
```

emit 里用块宏逐行展开：

```
{moves}
    "{index}: {name} = {dmg}",
{/moves}
```

要点：
* 块必须配对（`{moves}` … `{/moves}`），不配对会报错、整段不展开；
* 块里可用子栏位 + `{index}`（1 起）/ `{index0}`（0 起）；
* 子栏位**不能**再是 `list`；`target` 文件名里**不能**用 list 栏位；
* 行数据在 `plugins\<id>\rows.json`（和 values.json 分开）。
---

## 16. 数值与「下回合生效」（V0.2.355）

* `{amount}` = 所在链算出来的表达式（五条链一致；填了「数值公式」/「数值 = X」也是对的）。模板里直接用即可。
* 效果可以勾「下回合生效」：生成端会生成 `<角色>ForgeDelayedPlugin<种类>` 延迟状态类，
  本回合只挂状态、下回合执行你的模板；`{amount}` 在那时等于状态层数。同种类共用一个延迟类。
---

## 17. 引用型栏位 `type = "ref"`（V0.2.356）

要「从存档里挑一张卡 / 一个状态 / 一个组」就写 `"type": "ref"` + `"refKind": "card|power|relic|potion|pet|group"`。
下拉里是当前存档的真实对象，存的是类名 / 组 Id，emit 里当普通字符串用 `{字段key}`。
换存档会自动重建下拉；值找不到时显示「找不到：X」并选中，不会静默空。列表字段的子栏位也能用 ref。
---

## 18. 一页多文件 / 按行产出 / 条件宏（V0.2.357）

* `outputs: [{ target, emit, forEach? }]` = 一页写多个文件（写了它，老的 target/emit 被忽略）。
* `forEach: "<list 字段 key>"` = **按那一行各出一个文件**，target/emit 里可用行内子栏位 + `{index}`/`{index0}`；空列表 = 不生成文件。
* 条件宏：`{#字段}…{/字段}` 有值才渲染；`{^字段}…{/^字段}` 为空才渲染（「有值」= 非空且不是 0/false/否）。
* 预览按文件分段（`// ---- 文件：… ----`）；生成端和界面按钮都走 `PluginGen.WritePageTo`。
---

## 19. 启用开关与值的作用域（V0.2.358）

* 用户在「插件」页可以改**全局默认禁用**；V0.3.281 起每个存档还能在「本存档插件」页选「跟随全局 / 自定义」，
  自定义存在该存档 JSON 的 `PluginSelection` 并可覆盖全局禁用。未启用的插件效果/触发/条件/页面都不生效、也不随 mod 打包。
  写插件时**不要假设自己一定被加载**。
* V0.3.281 起 `csFiles` / `assetFiles` 的路径可用 `{ModId}`、`{ProfileName}`、`{CharClass}` 和 `*` / `**` / `?`
  按当前存档展开（如 `external/{ModId}/**/*.cs`）；详细目录规则见《插件开发规范》§4。
* 页面值按**存档**隔离：`plugins/<id>/profiles/<存档 key>/{values,rows}.json`；
  老位置（插件目录下的 values.json / rows.json）仍会被读一次当初值。插件侧不用关心路径。
---

## 20. 卡面文字与悬停说明（V0.2.359）

`effects[]` 里可以写 `"text": "回复 {amount} 点生命。"`（占位符只认 `{amount}`；「数值 = X」时写 X；
写了别的 {…} 会报问题）和 `"hoverTip": "<C# 表达式>"`（原样进 ExtraHoverTips）。
不声明动态变量，所以 text 里是字面数字，不会随力量/敏捷实时变。
---

## 21. 动态变量 `var`（V0.2.360）

`effects[]` 写 `"var": "Heal"` 之后：生成端声明 `new DynamicVar("Heal", 数值)`，
emit 里的 `{amount}` → `base.DynamicVars["Heal"].BaseValue`，text 里的 `{amount}` → `{Heal:diff()}`（卡面实时值 + 升级对比）。
`var` 必须合法标识符且不能用 X / Y；不写 = 老行为（字面数字）。
---

## 22. 清单版本（V0.2.361）

当前 `apiVersion = "2"`；**最低支持 1**，写 1 或没写都会自动迁移上来（编辑器里看到一条「提示」，不影响使用）；
写得比 2 新会被拒绝并提示升级编辑器。迁移不改你的 plugin.json。新插件请直接写 `"apiVersion": "2"`。
---

## 23. 自定义触发时机（V0.2.362）

`triggers[]` 除了 `hook`（编辑器认识的钩子 id）还能写 `signature` = 完整 override 签名，例如
`"signature": "async Task AfterPlayerTurnStartEarly(PlayerChoiceContext choiceContext, Player player)"`。
写了它，`hook` 只当方法名（必须出现在签名里），生成端原样写 override + 你的 guard + 效果体；
签名里若已声明 choiceContext 就不会重复声明。写错是编译期报错。

---

## 24. 图片 / 资源文件放哪里（**硬规则**，V0.3.10）

需要图片的插件（敌人生成器、自定义美术这类）**必须**按下面两条走，否则点一次「构建」图片就没了：

**① 原图只放插件自己的 `assets\`，路径存相对的**

* 页面上让用户选图 → 代码里调用 `host.ImportAsset(源路径, "名字.png")`：
  它把文件复制到 `plugins\<你的插件id>\assets\名字.png`，并返回**相对路径** `assets/名字.png`；
* 把返回的相对路径存进插件自己的数据（`IPluginStore` / 页面栏位 / 清单默认值都行），
  **不要**存 `C:\Users\...\Downloads\x.png` 这种绝对路径（换机器 / 重装就失效）；
* 也**不要**把图写到工程根目录或 `cs\` 里 —— 那些地方每次生成都会被清。

**② 工程里的 `plugin_assets\<插件id>\` 是副本，构建不会删它**

* 生成时工具会把 `plugins\<id>\assets\*` 复制到 `<工程>\plugin_assets\<id>\`；
* 要把资源写进生成出来的文件，用 `EditorOutputFile { Path = "cs/…cs", AssetPath = "assets/名字.png" }`，
  工具负责复制到工程内并给出 `plugin_assets\<id>\名字.png`；
* **V0.3.10 起**清理旧工程时**保留** `plugin_assets\`（其余旧文件照常清），所以图片不会「构建一次就消失」；
* 保留的是**固定目录名** `plugin_assets`；插件自建别的目录（`images\` 之类）不在保留名单里。

**③ 自检清单（交付前过一遍）**

| 检查 | 合格标准 |
|---|---|
| 存的是相对路径吗 | 数据里出现 `assets/…`，**没有**盘符 / `C:\` |
| 图片在插件目录里吗 | `plugins\<id>\assets\` 下能看到那个文件 |
| 连续生成两次 | 第二次点「构建」后 `plugin_assets\<id>\` 里图片**还在** |
| 生成出来的 cs 里怎么引用 | 用工程内相对路径 `plugin_assets\<id>\名字.png`（或你生成时自己拼的等价相对路径） |

---

## 24. 插件对象进「作用对象」下拉（V0.3.104+）

`units[]` 除了锻造图【对象】，还可以声明它能出现在哪些效果的「作用对象」下拉里：

```jsonc
"units": [
  {
    "id": "ExceptTargetEnemies",
    "display": "指定敌人以外的所有敌人",
    "foes": "{combatState}.HittableEnemies.Where(c => c != {foe})",
    "single": "",
    "kinds": [ "Damage", "Block", "Heal", "HpLoss", "MaxHp", "ApplyPower", "TempPower", "Stun" ],
    "needsChosenTarget": true,
    "note": "卡牌先选一个敌人，效果落在其余敌人身上"
  }
]
```

* `kinds` 空 = 老行为（只进锻造图对象，不进取作用对象下拉）；
* `kinds` 里每个值必须是**真实效果种类**，且该种类支持作用对象；
* `needsChosenTarget = true`：卡牌会推成 `TargetType.AnyEnemy` 并判空；
* 表达式只能用 `{self}` / `{foe}` / `{combatState}`；
* 插件效果自己的 `emit` 是固定字符串，不进取作用对象下拉；
* 药水链目前只影响卡面文案，实际目标仍由药水自己的「作用目标」决定（校验器会给提示）；
* 插件卸载后，存档里留下该 id 会由校验器报**错误**，不会静默改成「自己」。
