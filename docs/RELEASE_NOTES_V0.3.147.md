# V0.3.147 — 普通卡也能用「回合结束还在手牌里」这个诅咒时机（顺手修 CS0507）

## 一、问题（用户报）

> 想调用诅咒的触发时机给不是诅咒的牌，被生成器阻止了。

诅咒的效果之所以「回合结束时在手上触发」，靠的是本体 `CardModel.OnTurnEndInHand` ——
但这条时机以前**只**出现在诅咒上：卡牌页的「卡牌时机」里没有它，锻造图的触发时机里也没有。
用户要么选不到，要么自己挂上以后被生成器拦住：

```
error CS0507: "XXX.OnTurnEndInHand(PlayerChoiceContext)": 重写“protected”继承成员时，不能更改访问修饰符
```

## 二、两个真因

1. **没有这条时机**：`EffectCatalog.CardTimings`（卡牌页「卡牌时机」下拉）和
   `ForgeTimings`（锻造图的【触发时机】）里都没有「回合结束还在手牌里」这一档 ——
   只有诅咒卡在生成时**写死**用了那个钩子；
2. **生成器硬写了 `public override`**：插件 / 锻造图带来的原始签名，生成端一律在前面拼
   `"public override "`。而实测 sts2.dll 里这几个钩子是 **protected virtual**：
   `CardModel.OnPlay` / `OnTurnEndInHand` / `OnUpgrade`、`PotionModel.OnUse` ——
   对它们写 `public override` 就是 CS0507，整个模组编译不过（这就是「被生成器阻止」的现场）。

## 三、改法

**① 修饰符跟基类走**（新增 `CSharpCodeGen.OverrideModifier(签名)`）：

```csharp
输入 "async Task OnTurnEndInHand(PlayerChoiceContext choiceContext)"  →  protected override …
输入 "async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)"  →  protected override …
输入 "async Task AfterObtained()"  →  public override …（其它钩子照旧）
```

应用到所有「给插件 / 图的原始签名加 override」的地方（卡牌钩子壳、遗物自定义钩子、状态插件钩子、
锻造图签名），以后再挂 protected 钩子也不会编译不过。

**② 新增时机「回合结束仍在手牌中」**（普通卡 / 非诅咒都能用）：

- 卡牌页：效果 →「条件选项」→「卡牌时机」里多一档 **回合结束仍在手牌中**；
- 锻造页：卡牌布上的【触发时机】里多一条 **回合结束时还在手牌里**（两张布都用也支持，
  生成端会合成唯一一个壳 override、按 `base.IsUpgraded` 二选一）；
- 生成出来是（两句缺一不可 —— 只写钩子、不写属性，本体**根本不会调**它）：

```csharp
// 卡牌时机「回合结束仍在手牌中」：和诅咒同一个钩子（本体 CardModel.OnTurnEndInHand，protected）
// 本体要求同时把 HasTurnEndInHandEffect 改成 true —— 否则这个钩子根本不会被调用
public override bool HasTurnEndInHandEffect => true;
protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext) {
    if (base.CombatState is null) return;
    // CET:CardTiming=TurnEndInHand
    ...你配的效果...
}
```

回读标记 `CET:CardTiming=TurnEndInHand` 也写了 —— 从生成出来的工程反推存档时不会丢。

## 四、验证

`--uicheck` 新增 6 条断言（另有 3 条写死数量的老断言改成跟表走）：

| 断言 | 结果 |
|---|---|
| 卡牌时机里有「回合结束仍在手牌中」，钩子名 = OnTurnEndInHand | 通过 |
| 修饰符按签名算：OnTurnEndInHand / OnPlay / OnUse = protected，AfterObtained = public | 通过 |
| **普通（非诅咒）卡**用这条时机 → 生成 `protected override … OnTurnEndInHand`（不是 public） | 通过 |
| 同时生成 `HasTurnEndInHandEffect => true` | 通过 |
| 钩子体里写了 `CET:CardTiming=TurnEndInHand` | 通过 |
| 这条时机不要求牌是诅咒 | 通过 |

```text
V0.3.147 开发版 --uicheck：5041 PASS / 0 FAIL
```

另外真生成了一份工程，三种用法各一张卡，`dotnet build`：**0 错误** ——
① 卡牌时机「回合结束仍在手牌中」（普通卡）；
② 锻造图两张布都用这条时机（壳 override + 升级前后私有方法）；
③ 锻造图只有一张布用它（图自己 override）。

## 五、老存档

- 没选这条时机的存档：所有输出**一个字符都不变**（新时机只是表里多一项，追加在最后）；
- 以前自己挂过 `OnTurnEndInHand` 却编译不过的：这版重新生成就能过（修饰符已经按 protected 写）。

## 版本

```text
V0.3.147
```
