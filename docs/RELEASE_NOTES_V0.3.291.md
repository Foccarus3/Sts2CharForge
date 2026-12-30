# V0.3.291 — 修复衍生卡不出现在图鉴「状态、诅咒、事件、任务和衍生牌」筛选

## 问题

用户把 SparkleMod 的「打击」设为衍生卡后，卡牌图鉴里找不到它。

检查实际存档 `SparkleMod.json`（2026-12-30）：

```text
Name=打击  ClassName=Strike  Rarity=Basic  IsDerivedCard=True  IsColorless=True
```

对应的生成工程 `cs/ModEntry.cs` 已经把 `SparkleStrike` 登记进 `TokenCardPool`，
生成的类也已设置 `VisualCardPool => TokenCardPool`，所以进池和无色外观本身是对的。

真正缺的是**运行时稀有度**：

- 本体卡牌图鉴的「状态、诅咒、事件、任务和衍生牌」按钮（`POOL_MISC_TIP`，
  对应 `NCardLibrary._miscPoolFilter`）并不是按 `TokenCardPool` 筛选；
  它的判断是 `(uint)(c.Rarity - 6) <= 4u`；
- 这要求 `Rarity` 属于 `Event(6)` / `Token(7)` / `Status(8)` / `Curse(9)` / `Quest(10)`；
- 衍生打击的构造函数仍传 `CardRarity.Basic`，所以即使模型已在 `TokenCardPool`，
  图鉴杂项筛选仍会把它排除。

## 修复

生成器在生成的衍生卡类里增加只读覆写：

```csharp
public override CardRarity Rarity => CardRarity.Token;
```

- 卡牌图鉴筛选、稀有度显示、本体按 Token 规则处理的逻辑都会读到 `Token`；
  它因此会进入「状态、诅咒、事件、任务和衍生牌」筛选。
- **构造函数的稀有度参数保持用户原来选的**（上面的打击仍是 `CardRarity.Basic`），
  这样工程回读仍能恢复配置中的稀有度；“生成 → 回读 → 再生成”不会把 `Basic` 改成 `Token`。
- 覆写同时加在普通卡链（`CardSource`）和诅咒链（`CurseSource`）；
  不论是否同时勾选「无色卡」、是否设置自定义卡框，衍生卡都固定为 `Token`。
- 卡牌列表摘要：衍生卡现在显示为「攻击 / 衍生 / 1 费」，与游戏内一致；
  非衍生卡仍按用户选的稀有度显示。
- 卡牌页：
  - 「稀有度」下拉框补充提示：勾选衍生卡后，游戏内稀有度固定为「衍生」（Token），
    图鉴归入「状态、诅咒、事件、任务和衍生牌」筛选，这里的稀有度选项只保留为配置；
  - 「衍生卡」提示补充同一条说明。
- 校验器的衍生卡提示补上“游戏内稀有度固定为 Token / 图鉴归入杂项筛选”的说明。
- V0.3.290 的衍生池归属、`VisualCardPool` 无色外观、`token/` 素材目录、工程回读标记全部保持不变。

## 验证

- 用用户实际的 `SparkleMod.json` 在临时目录重新生成（未改动用户存档 / 工程）：
  ```text
  strike derived=True colorless=True storedRarity=Basic
  runtimeToken=True keptBasic=True tokenPool=True
  ```
  生成的 `SparkleStrike.cs` 同时有
  `public override CardRarity Rarity => CardRarity.Token;` 和
  `public SparkleStrike() : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) { }`；
  `ModEntry.cs` 仍通过 `AddModelToPool(__tokenPool, __tSparkleStrike)` 登记；
  整个生成的 SparkleMod 工程 `dotnet build` **0 警告 / 0 错误**。
- 全量 `--uicheck`：**5534 PASS / 0 FAIL**（上一版基线 5529）。
  新增断言覆盖：运行时 `Rarity => Token`、构造参数保留原稀有度、基础打击→衍生的用户场景、
  非衍生卡不写覆写、工程回读后稀有度仍是原值、列表摘要显示「衍生」。
- 未在游戏内实机打开图鉴点选（本机没有可用的运行中游戏会话）；已验证生成源码、
  对应用户存档的生成结果与编译。

## 更新后

1. 关闭并重新打开 Sts2CharForge，确认版本 **V0.3.291**。
2. 打开 SparkleMod 存档（「打击」的衍生卡勾不用改）。
3. 「① 生成工程」→「② 一键构建 + 安装」→ 重启游戏。
4. 打开卡牌图鉴，点「状态、诅咒、事件、任务和衍生牌」筛选，应能看到 SparkleMod 的打击
   （稀有度显示为「衍生」）。

不需要修改 JSON；插件目录未改动、未上传。
