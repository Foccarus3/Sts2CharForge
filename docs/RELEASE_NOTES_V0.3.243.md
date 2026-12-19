# V0.3.243 — 状态描述也能用 {Heal} / {Damage} / {Damage2} / {Heal2} 这类效果数值参数了

## 用户问

> 状态不能写参数吗，还是写的方式不对
>
> 但这不是之前弄的吗，应该可以呀（V0.3.153「现在能写的」表）

## 真因

V0.3.153 的 `{Damage}` / `{Damage:diff()}` / `{=Damage*2}` 表确实存在，
但当时只接在**卡牌自定义描述**的 `DynamicVars` 上。状态（自定义状态 / 能力）描述用的是另一套
`CustomPowerGen.DescriptionForLoc`：

- 它只认 `{Amount}`、`{=公式}`、自定义参数、变量；
- **没有**把触发时机里效果生成的变量名（Heal / Damage / Damage2 / Heal2）接进去。

更矛盾的是：状态描述旁的「填入参数…」按钮调用 `CSharpCodeGen.ParamHints(effects, isCard:false)`，
它**本来就会给出 `{Damage}`、`{Heal}`、`{Damage2}`…**（按效果顺序、同类第二个加 2）。
所以是界面给了占位符、生成端却不认 —— 不是用户写错。

对 `Carmenmod (14).json` 的「爱与憎」验证：

- 原描述：`回复 [blue]{Heal}[/blue]…{Damage}…{Damage2}…{Heal2}…`
- 生成源码里只有 `__loc.Add("Amount", Amount);`，没有任何 `__fgPowerDescN`；
- 本地化里原样保留 `{Heal}` 等，游戏就显示花括号。

## 改法（V0.3.243）

`DescriptionForLoc` 现在按**实际触发链的效果顺序**（`CustomPowerGen.DescriptionEffects`）使用
与卡牌同一套 `CSharpCodeGen.VarNamesOf` 命名：

- 同一效果种类的第一个：`{Damage}` / `{Heal}` / `{Block}`…
- 同类第二个：`{Damage2}` / `{Heal2}`…（用户「爱与憎」的四个名字正好对上：
  Love→Heal 0.45、Damage 0.3；Hate→Damage2 0.4、Heal2 0.15）
- 裸 `{Damage}` 等：换成描述现算变量 `__fgPowerDescN`；
- `{=Damage*2}`：表达式里的 `Damage` 解析到该效果的公式；
- `{Damage:diff()}` / `{Damage:diff()*2}`：可识别，按普通当前值处理（去掉形式上的 diff；
  自定义状态没有卡牌那种「同一个实例升级前后会变绿」的预览，不假装会变绿）；
- 没有写公式的效果：显示固定数值；「生效次数 = 本状态层数」类：显示 `Amount`；
- 原有 `{Amount}`、`{=round(MyHpMissing*0.45)}`、自定义参数 `{C}`、变量 `{Burn}`
  等写法不变；
- 「填入参数…」菜单和生成端共用 `DescriptionEffects`，图上触发链与效果顺序不再可能对不上。

描述里的数字是**悬停 / 看图鉴时按当前状态算的预览值**（`base.Owner` 当前最大生命 - 当前生命）;
不是触发那一刻保存的快照。

## 用户现在的描述

**不用改 `{Heal}/{Damage}/{Damage2}/{Heal2}` 写法** —— 更新到 V0.3.243 后重新生成工程即可。

已验证你存档里两个状态都会各自生成 4 个 `__fgPowerDesc`：

| 状态 | 占位符 | 生成公式系数 |
|---|---|---|
| 爱与憎 | Heal / Damage / Damage2 / Heal2 | 0.45 / 0.3 / 0.4 / 0.15 |
| 爱与憎+ | Heal / Damage / Damage2 / Heal2 | 0.65 / 0.5 / 0.55 / 0.3 |

## 验证

- 代码构建：0 错误；
- 对 `Carmenmod (14).json` 调用 `CustomPowerGen.DescriptionForLoc`：两个状态分别 4 个
  `__fgPowerDescN`，系数与触发效果公式一致；
- 探针验证 `{Heal}`、`{=Damage*2}`、`{Damage2:diff()}`、`{Heal2:diff()*2}` 同时生效；
- `--uicheck`：**5357 PASS / 0 FAIL**（新增两条断言：状态描述效果参数现算与 `__loc.Add` 生成）；
- 未在游戏内实际开局验证。

## 版本

```text
V0.3.243
```
