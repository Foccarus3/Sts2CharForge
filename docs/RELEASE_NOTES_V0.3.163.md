# V0.3.163 — 先古之民页：新增「额外给他的遗物」列表 + 增加遗物按钮（下拉只列稀有度「先古」的自定义遗物）

用户要求：

> 先古之民页加个增加遗物的列表和按钮，当点击按钮时有个下拉菜单可以选择稀有度为先古的自定义遗物

## 一、界面上多了什么

「先古之民」页原来那块「把原本会给的遗物换成你要的」下面，多了一个分组：

**「额外给他的遗物（稀有度「先古」的自定义遗物）」**

- 按钮 **「增加遗物 ▾」**：点一下弹一个下拉菜单，菜单里只列**你自己做的、稀有度选「先古」的遗物**
  （格式：`名字（生成类名）`）。已经加过的会显示「（已加）」且置灰，不会重复加。
- 按钮 **「删掉选中的」**：把下面清单里选中的那条删掉。
- 下面的清单：就是这位先古之民额外要给的遗物。

和原来那个「替换」的区别：

| | 替换（原有） | 额外给（新增） |
|---|---|---|
| 作用 | 他原本会给 A → 换成 B | 他原本那 3 个不动，**再多给一个** |
| 数量 | 3 个选项不变 | 3 + N 个选项 |

下拉里如果一只先古遗物都没有，菜单会显示一句
「（还没有稀有度为「先古」的自定义遗物：先去「遗物」页做一只，稀有度选「先古」）」。

## 二、生成端

新增 `ForgeAncientRelicReplace.Append<T>(options, __instance)`，挂在同一位先古之民的
`GenerateInitialOptions` Postfix 上（和替换同一个补丁方法，只是再多调几次 Append）：

```csharp
ForgeAncientRelicReplace.Append<SevenRelic5>(options, __instance);   // 额外给「因果之剑」（多一个选项，本体那 3 个不动）
```

- 造选项和替换走**同一个**本体 protected 方法 `RelicOption(...)`（反射调用），
  所以「选中 → 获得遗物 → 结束事件」的行为和本体一致；
- 选项里本来就有这只遗物时不重复追加；
- 追加失败只记日志、本体那 3 个选项原样保留（不会把事件搞崩）；
- 只配「额外给」不配「替换」也会生成这个文件（`HasRelicReplacements` 把两者都算上）。

## 三、顺手修掉的编译期问题（CS1503）

**建筑师 TheArchitect 不是 `AncientEventModel`**，而是 `EventModel`：

```text
MegaCrit.Sts2.Core.Models.Events.TheArchitect : EventModel
MegaCrit.Sts2.Core.Models.Events.Darv          : AncientEventModel
```

以前生成的辅助类参数写死 `AncientEventModel`，只要给「建筑师」配了替换 / 额外遗物，
生成的 `AncientRelicReplace.cs` 就编不过：

```text
error CS1503: 参数 2: 无法从 TheArchitect 转换为 AncientEventModel
```

现在参数类型放宽到 `EventModel`，`MakeOption` 里再判断「是不是先古之民事件」
（不是就抛、外层 catch 记日志，绝不动本体选项），所以建筑师那页配了也能编译。

## 四、验证

`--uicheck` 新增 8 条断言：

| 断言 | 结果 |
|---|---|
| （对照）额外遗物没配时不生成补丁、也没有 Append | 通过 |
| 只配「额外给的遗物」也算配了（ModGenerator 会写这个文件） | 通过 |
| 生成 `Append<遗物类名>(options, __instance)` | 通过 |
| 只配额外遗物时不会画蛇添足生成 `Replace` | 通过 |
| 追加选项走本体的 `RelicOption`（`options.Add(MakeOption(ancient, relic))`） | 通过 |
| 参数类型是 `EventModel`（建筑师也能编译） | 通过 |
| 下拉候选只列稀有度「先古」的自定义遗物（常见 / 本体遗物都不进） | 通过 |
| 页面上真的有「增加遗物」按钮 + 列表绑的是 `AncientExtraRelics` | 通过 |

```text
V0.3.163 开发版 --uicheck：5110 PASS / 0 FAIL
```

另外真生成了一份「给达弗（DARV）额外加一只先古遗物」的工程并 `dotnet build`：**0 错误**；
存档 JSON 也验证过能存能读（`ExtraRelicIds` 回读正常）。

## 五、限制

- 额外遗物是**多一个选项**：先古之民原本给 3 个，配了 1 只就变 4 个。选项多了以后界面会怎么排，
  得进游戏看一眼（理论上事件选项是列表，多一个只是多一行）。
- 下拉只列**自定义**、稀有度「先古」的遗物；本体遗物要换进来请用上面那块「替换」。

## 版本

```text
V0.3.163
```
