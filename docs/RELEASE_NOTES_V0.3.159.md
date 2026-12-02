# V0.3.159 — 状态描述一悬停就抛 CanonicalModelException → 引用了它的状态也不显示描述

用户报（附 `godot (90).log`、`godot (91).log`、`EdrsGooglePig (4).json`）：

> 自定义状态如果这个状态引用了别的状态，可能会出现鼠标悬在状态图标上但是不显示描述的问题

日志里那条红字（两个日志都是同一个）：

```text
CanonicalModelException: Canonical model of type EdrsGooglePig.PigElectricDebuff used in incorrect place.
   at AbstractModel.AssertMutable()
   at PowerModel.get_Owner()
   at PigElectricDebuff.__ForgePowerDescription()
   at PowerModel.get_Description()
   at PowerModel.GetDumbHoverTip(...)
   at HoverTipFactory.FromPower<PigElectricDebuff>()
   at PigPerditionBeamPower.get_ExtraHoverTips()
   at PowerModel.get_HoverTips()  ← 悬停这时整串提示都没了
```

## 一、真因：`base.Owner` **判空本身**就会抛异常

V0.3.142 给「状态描述里的 `{=公式}`」加过一层守卫：

```csharp
if (base.Owner is not null) { ...算公式... }   // ← 这行就是炸点
```

但本体 `PowerModel.get_Owner()` 的第一句是 `AssertMutable()` ——
**读一下 Owner 就要求这个模型是可变的战斗实例**。而「别的状态的悬停里引用这个状态」
（`HoverTipFactory.FromPower<T>()`）用的是**规范实例**（IsMutable == false）→
这层判空先抛 `CanonicalModelException` → `Description` 抛 → `GetDumbHoverTip` 抛 →
**整个悬停提示列表都失败**，于是鼠标移上去什么都不显示（不只是那个被引用的状态，引用它的那个状态也一起没描述）。

## 二、改法

1. 守卫改成先判 `IsMutable`（`AbstractModel.IsMutable` 是 public）：

```csharp
try {
    if (base.IsMutable && base.Owner is not null) {   // 短路：规范实例上连 Owner 都不读
        __fgDescVal0 = (decimal)(...);
        ...
    }
}
catch { }   // 算不出来就保持 0：悬停 / 图鉴面板绝不能因为描述公式崩掉
```

2. 外面再包**一层** try/catch（V0.3.142 那层是「每个变量各一个 try」，现在整块兜底）：
   任何意外只损失那几个数字，描述文本照常显示。

效果：状态图标悬停 / 状态图鉴 / 别的状态引用它，都能正常显示描述（那些「需要归属」的数字显示 0；
战斗中真实实例上照旧显示真实数字）。

## 三、验证

`--uicheck` 新增 2 条断言（另把 V0.3.142 的两条断言跟着新文本更新）：

| 断言 | 结果 |
|---|---|
| 描述公式的守卫先判 `base.IsMutable`（规范实例上连 Owner 都不读） | 通过 |
| 整个公式块外面包着 try/catch（顺序：try → 守卫 → catch） | 通过 |
| （对照）描述里没有公式时，描述方法仍是老文本（没有 `__fgDescVal`） | 通过 |

```text
V0.3.159 开发版 --uicheck：5090 PASS / 0 FAIL
```

另外真生成了一份「描述里用 `{=MyGold}`」的工程并 `dotnet build`：**0 错误**，生成的描述方法是：

```csharp
private LocString __ForgePowerDescription() {
    var __loc = new LocString("powers", "…");
    __loc.Add("Amount", Amount);
    decimal __fgDescVal0 = 0m;
    try {
        if (base.IsMutable && base.Owner is not null) {
            __fgDescVal0 = (decimal)(((decimal)(base.Owner.Player!?.Gold ?? 0)));
        }
    }
    catch { }
    __loc.Add("__fgPowerDesc0", __fgDescVal0);
    return __loc;
}
```

## 四、注意

- 这份 `EdrsGooglePig (4).json` 里用到了 `ThisPowerAmount` / `PlayerCount` 这类**插件提供的公式量** ——
  本机没装那个插件，所以在我这边生成会被校验器拦住；你那边装了插件就能正常生成。
  这次的修复和插件无关：只要描述里有 `{=…}` 就会走新守卫。
- 别人（或以前的 AI 回答）说的「把 `base.Owner` 相关用法删掉」只治标 —— 描述里那些「某状态层数 / 自己金币」
  本来就该按归属算；现在是**规范实例上不读、战斗实例上照算**。

## 版本

```text
V0.3.159
```
