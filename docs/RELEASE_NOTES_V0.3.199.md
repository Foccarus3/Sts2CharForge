# V0.3.199 — 无色牌没勾「加入卡池」，却还能在商店 / 奖励里获得

用户报：卡「九魔之力」勾了「无色牌」，但没勾「加入卡池」，结果商店等地方还是能拿到。

## 真因

生成器对无色牌有一条特殊处理：**所有**无色卡都会登记进本体的 `ColorlessCardPool`（这样卡框 / 能量前缀用本体的无色样式，也不会占角色卡池的位置）。

但 `ColorlessCardPool` 的 `GetUnlockedCards`（商店 / 奖励 / 各种「获得一张无色牌」效果都走它）会把
`ModHelper.AddModelToPool` 登记进来的卡**全部**算进去 —— **完全不看 `InCardPool`**。

所以「不加入卡池」只对角色自己的卡池生效；无色牌绕到了本体的无色卡池，照样能获得。

## 改法

新增一个自动补丁 `cs/ColorlessPoolFilter.cs`（只在存在「无色 + 不加入卡池」的卡时才生成）：

```csharp
[HarmonyPatch(typeof(CardPoolModel), nameof(CardPoolModel.GetUnlockedCards))]
public static class XColorlessPoolFilterPatch {
    static void Postfix(ref IEnumerable<CardModel> __result) {
        if (__result is null) return;
        __result = __result.Where(c => c is not (九魔之力));
    }
}
```

- 这些卡**仍然登记在无色卡池里**（`CardModel.Pool` 必须能找到归属，卡框 / 能量图标才正常）；
- 但 `GetUnlockedCards` 不再返回它们 → 商店、战斗奖励、事件 / 卡牌效果里的「获得一张无色牌」都不会再给；
- 勾了「加入卡池」的无色卡不受影响，照常出现在商店 / 奖励。

## 验证

- 用「无色 + 不加入卡池」的自检卡生成：
  - 会生成 `cs/ColorlessPoolFilter.cs`，内容包含 `GetUnlockedCards` 和该卡类；
  - 生成工程对 v115 `sts2.dll` 构建：**0 错误**；
- 红线：无色 + **勾了**加入卡池 → 不生成过滤器，行为不变；
- `--uicheck`：**5248 PASS / 0 FAIL**
  - 无色 + 不加入卡池 → 生成过滤器
  - 无色 + 加入卡池 → 不生成

## 使用说明

- 「九魔之力」重新生成 + 重建后：商店 / 奖励不会再出；起始卡组、事件固定给卡等**显式给的**仍然可以（那不走可获取池）；
- 如果还想让它出现在某些自定义事件里，请在事件里显式给这张卡，而不是依赖卡池。

## 版本

```text
V0.3.199
```
