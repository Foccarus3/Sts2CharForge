# V0.3.254 — 修 V0.3.252 牌堆计数补丁导致模组加载失败、角色消失

## 用户反馈（附 `godot (102).log`、`TheDemon (7).json`）

> 怎么看不到模组角色了

## 真因：V0.3.252 新加的 Harmony 补丁挂不上，整个模组初始化失败

日志在加载 `TheDemon.dll`、调用 `TheDemon.TheDemonModInitializer.Initialize()` 时：

```text
[ERROR] TheDemon - 加载失败
[ERROR] HarmonyLib.HarmonyException:
  Patching exception in method static Task<IReadOnlyList<CardPileAddResult>>
  CardPileCmd::AddGeneratedCardsToCombat(...)
Cannot assign method return type Task<...> to __result type IReadOnlyList<...>
```

V0.3.252 为修「弃牌堆实际有牌但顶部计数 0」生成的 `ForgeGeneratedCardPileCount.cs`
里，给 `CardPileCmd.AddGeneratedCardsToCombat` 写了 Harmony Postfix：

```csharp
[HarmonyPostfix]
private static void After(IReadOnlyList<CardPileAddResult> __result)
```

但原方法返回的是 `Task<IReadOnlyList<CardPileAddResult>>`（异步），POSTFIX 收到的是 Task
本身，不是已经拆包的 List。C# 编译看不出来（那个文件不依赖 `ref`），运行时 Harmony
挂补丁即抛异常 → `TheDemonModInitializer.Initialize()` 整个失败 → ModManager 报
`TheDemon - 加载失败` → 游戏选人界面看不到模组角色。插件本身（TurnReturn / AutoPlay）
和 V0.3.253 新增的海玻璃名称输入都不是这次原因。

## 改法：不再打 Harmony 补丁，改为普通 async 包装器

`ForgeGeneratedCardPileCount.cs` 改为生成一个普通静态类（无 `[HarmonyPatch]`）：

```csharp
internal static class ForgeGeneratedCardPileCount
{
    public static async Task AddGeneratedCardToCombat(
        CardModel card, PileType newPileType, Player? creator,
        CardPilePosition position = CardPilePosition.Bottom)
    {
        await CardPileCmd.AddGeneratedCardToCombat(card, newPileType, creator, position);
        var pile = card.Pile;
        if (pile is not null && (pile.Type == PileType.Draw
            || pile.Type == PileType.Discard || pile.Type == PileType.Exhaust))
            pile.InvokeCardAddFinished();
    }
}
```

- 所有生成卡牌 / 复制卡牌的调用（卡牌效果链 + 锻造节点图链）都改走这个包装器；
- 原版添加动作**照旧 `await`**，添加成功后才检查实际落点并补发计数事件；
- 手牌路径不动（它本来会走正常手牌节点/计数）；
- 不再有异步 `__result` 补丁，也没有其它新的 Harmony 补丁。

## 验证

- 开发版 `--uicheck`：**5375 PASS / 0 FAIL**；
- 新增 V0.3.254 自检：
  - 生成的 `ForgeGeneratedCardPileCount.cs` 不再含 `HarmonyPatch`，是普通 async 包装器；
  - 卡牌生成源码确实调用 `ForgeGeneratedCardPileCount.AddGeneratedCardToCombat(...)`；
- 重新生成最小探针工程（含 `GenerateCard → Discard`）并 `dotnet build`：**0 错误**；
- 未在游戏内实际启动验证（本机没有可启动的该游戏环境）。

## 生效方式（必须重新生成）

1. 更新生成器到 **V0.3.254**；
2. **重新生成工程**（会覆盖旧工程里带坏 `[HarmonyPatch]` 的 `ForgeGeneratedCardPileCount.cs`）；
3. **重新构建 + 安装 mod**，再进游戏。

只更新生成器而不重新生成，旧工程里仍是 V0.3.252 的坏补丁。
V0.3.253 的「海玻璃名称」输入和 V0.3.254 的修复可以一起重新生成。

## 版本

```text
V0.3.254
```
