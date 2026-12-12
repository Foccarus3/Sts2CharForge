# V0.3.201 — 「从弃牌堆拿牌」提示语错误 + 先古遗物被原版角色拿到

用户报（TenshiMod (3)）：

1. 效果「从弃牌堆拿牌回手」实际发动时，选牌界面写的是「选择丢弃的牌」；
2. 「气质：阴雾」这个先古遗物会被原版角色刷到。

## 一、选牌提示语

### 真因

卡牌 / 遗物 / 药水链都有自己的 `SelectionScreenPrompt`，但**自定义状态（Power）没有**这个属性。
之前状态链为了能编译，借用了本体的静态提示：

```csharp
CardSelectorPrefs.DiscardSelectionPrompt   // 「选择丢弃的牌」
```

它语义是「要丢弃哪些牌」，不是「从弃牌堆拿哪些牌到手牌」——所以「从弃牌堆拿牌回手」弹出来的是「选择丢弃的牌」。

### 改法

状态链改用**状态自己的本地化键**（`PowersJson` 早就按同一条 `SelectPromptText` 写了这条键）：

```csharp
new MegaCrit.Sts2.Core.Localization.LocString(
    "powers", base.Id.Entry + ".selectionScreenPrompt")
```

于是选牌界面会读：

```text
从弃牌堆选择要拿到手牌的牌
从消耗牌堆选择要拿到手牌的牌
从抽牌堆选择要拿到手牌的牌
```

「最多 N 张 / 任意张 / 恰好 N 张」的张数逻辑不变，只换提示语。

## 二、先古遗物「气质：阴雾」

### 真因

存档里 `TenshiRelic6`（气质：阴雾）被配在 **NEOW 的「额外给的遗物」** 里。
生成端 `AncientPatchGen` 给先古之民打的是**全局** `GenerateInitialOptions` Postfix：

```csharp
ForgeAncientRelicReplace.Append<TenshiRelic6>(options, __instance);
```

它没有判断「这一局是不是本模组角色」。于是原版角色（铁甲战士 / 静默猎手…）进 NEOW 时也会多出这个选项，甚至替换原版遗物选项。

### 改法

生成的先古补丁最前面加角色门：

```csharp
if (__instance.Owner?.Character is not Tenshi) return;
```

只有本模组角色才会看到「额外遗物 / 遗物替换」；原版角色走本体原来的选项。

## 三、验证

```text
开发版 --uicheck：5256 PASS / 0 FAIL
```

新增 / 更新的断言：

- 状态链「从某一摞拿牌」不再包含 `CardSelectorPrefs.DiscardSelectionPrompt` / `RemoveSelectionPrompt` / `ExhaustSelectionPrompt`；
- 状态链改用 `LocString("powers", base.Id.Entry + ".selectionScreenPrompt")`；
- `powers.json` 真的写出了 `selectionScreenPrompt`；
- 状态「从弃牌堆拿牌」的提示语是「从弃牌堆选择要拿到手牌的牌」；
- 先古补丁包含 `__instance.Owner?.Character is not <本角色>` 角色门。

另生成两份完整工程并构建：

- 状态「从弃牌堆拿牌 + 自己选」工程：**0 错误**；
- 先古之民「额外遗物」工程：**0 错误**（生成的补丁里能看到角色门和 `Append<TenshiRelic6>`）。

## 四、说明

- 卡牌 / 遗物 / 药水链本来就用各自的 `SelectionScreenPrompt`，这次只修状态链；
- 「气质：阴雾」仍然存在于本模组的遗物池 / 图鉴里，只是**原版角色不会再从先古事件拿到它**；
- 如果原版角色还能从其它自定义事件看到它，那是那个事件自己显式给的，需要单独在事件里加角色条件。

## 版本

```text
V0.3.201
```
