# V0.3.262 — 校验器认得固定多段伤害的 HitCountVar（不再误拦住一键构建）

## 用户反馈

附 `AkatsukiYatenmod.json`、`构建日志_20261221_002831.txt`。
使用 V0.3.261 一键构建，连续 10 次都在「配置校验」阶段中止：

```text
[错误] 卡牌「破军」的描述里用了这张牌没有声明过的变量：自定义描述里的 `{HitCount:diff()}`
[错误] 卡牌「即兴」的描述里用了这张牌没有声明过的变量：自定义描述里的 `{HitCount:diff()}`
[错误] 卡牌「迅风连打」的描述里用了这张牌没有声明过的变量：自定义描述里的 `{HitCount:diff()}`
```

## 真因：V0.3.261 的自动描述用了 HitCount，但「已声明变量」校验白名单没同步

这三张卡都是固定多段攻击：

| 卡牌 | 类名 | 命中次数 |
|---|---|---:|
| 破军 | AkatsukiYatenCard36 | 2 |
| 即兴 | AkatsukiYatenCard39 | 2 |
| 迅风连打 | AkatsukiYatenCard54 | 4 |

V0.3.261 确实给它们声明了：

```csharp
new HitCountVar("HitCount", 2)   // 破军、即兴
new HitCountVar("HitCount", 4)   // 迅风连打
```

出问题的只是**校验器**：`ProfileValidator` 用 `CSharpCodeGen.DeclaredVarKeysOf(c.Effects)` 判断
描述里 `{X:diff()}` 的 X 有没有声明，但 `DeclaredVarKeysOf` 只列每种效果原来的 `Damage / Block / …`
变量，**没有把 V0.3.261 新加的 HitCountVar 加进去**。于是自动描述里合法的 `{HitCount:diff()}`
被误判成「没有声明过」，校验直接拦住，根本没走到生成 / 构建。

（V0.3.261 在 `MissingDynamicVars` 里已认 `HitCountVar`，但这不参与配置校验，所以没挡住。）

## 改法

`ProfileValidator` 在 `declared` 里补上 `CSharpCodeGen.HitCountVarNamesOf(c.Effects).Values`。
只认效果列表实际声明的那批 HitCount 变量（Forge 图卡不声明，不能拿图合成的效果来误放行）。
现在 `{HitCount:diff()}` 和 `{HitCount2:diff()}` 等别名都能通过校验；
不存在的变量仍按原规则报错。

## 验证

- 用 `AkatsukiYatenmod.json` 读档并生成三张卡的源码，确认：
  - 破军 / 即兴：`new HitCountVar("HitCount", 2)`；
  - 迅风连打：`new HitCountVar("HitCount", 4)`；
  - 三张卡的描述占位符不再被「没有声明过」拦住；
- 本机未安装该存档需要的编辑器插件，整份配置里仍会报其它「插件效果没加载」的错误；
  本次三条 HitCount 误报已消失，其它错误与本次改动无关；
- 开发版 `--uicheck`：**5395 PASS / 0 FAIL**（新增 V0.3.262 一条校验器识别 HitCountVar 的断言）；
- 未在你的完整插件环境 / 游戏内实际构建复验。

## 生效方式

更新到 V0.3.262 → 重新生成工程 → 构建 + 安装。
存档里已经自动填好的 `{HitCount:diff()}` 不需要改回去。

## 版本

```text
V0.3.262
```
