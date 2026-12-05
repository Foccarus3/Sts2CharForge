# V0.3.181 — 图鉴里还是多张初始打防：对方用的是 V0.0.x 的旧生成器；这版再加一道图鉴级兜底

用户报（附 `rukayukiking (4).json` + 图鉴截图：4 张「打击」/ 4 张「防御」）：

> 别人的图鉴还是多张初始打防

## 一、先看那份存档

`rukayukiking (4).json` 里的输出目录是：

```text
E:\rukayuki\Sts2CharForge-bundle-V0.0.10\自定义角色存档
```

也就是**随包 V0.0.10**（比「初始卡副本」这套机制早很多）。这个版本：

- 没有把「初始份数 > 1」拆成独立副本类（`StrikeCopy2/3/4`）；
- 没有给副本加 `shouldShowInCardLibrary: false`；
- 没有图鉴隐藏补丁。

所以图鉴里出现 4 张打击 / 4 张防御，是**那次构建的产物**，不是当前版本生成出来的。

当前版本（V0.3.85 起）对同一份存档生成的结果是：

```csharp
public SevenStrikeCopy2() : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, shouldShowInCardLibrary: false) { }
```

外加 V0.3.128 / V0.3.166 的图鉴补丁（按副本 ID 清单 + 类名规则 `…Copy<数字>` 两道判据）。
用当前版本重新生成 + 重新构建，图鉴里就只会剩 1 张打击 / 1 张防御。

## 二、这版再加一道「图鉴格子建好之后再删一次」

图鉴格子是在 `NCardLibraryGrid._Ready` 里把 `ModelDb.AllCards` 按 `ShouldShowInCardLibrary` 过一遍建的。
`ShouldShowInCardLibrary` 是个**非虚属性 getter**，Harmony 补丁在有些运行条件下会被 JIT 内联掉
（补丁在、但读的时候没走补丁）。所以这版除了原来的 getter 补丁，再补一个：

```csharp
[HarmonyPatch(typeof(NCardLibraryGrid), nameof(NCardLibraryGrid._Ready))]
internal static class …StarterCopyGridPatch
{
    // 列表建好之后，用反射拿 _allCards，按同一套副本判据再删一次
    int removed = all.RemoveAll(c => c is not null && …ShouldHide(c.Id.Entry));
}
```

两道路径任意一条命中都不会多出来；真删了会在日志里写：

```text
<ModId> - 卡牌图鉴：移除了 N 张初始卡副本
```

（没有初始份数副本的存档仍然一个字符都不多 —— 补丁整段不生成。）

## 三、验证

`--uicheck` 新增 1 条断言：

| 断言 | 结果 |
|---|---|
| 图鉴格子建好后还会再按副本判据删一次（getter 被内联也不影响） | 通过 |

```text
V0.3.181 开发版 --uicheck：5183 PASS / 0 FAIL
```

另外真生成了一份「打击 ×4（`Strike` + 3 张副本）」的工程：

- `cs/Cards/SevenStrikeCopy2.cs` 构造参数是 `shouldShowInCardLibrary: false`；
- `cs/ForgeCardLibrary.cs` 里同时有 ID 清单补丁和新的格子级补丁；
- 整个工程 `dotnet build`：**0 错误**。

## 四、怎么办

1. 让那位朋友把生成器换成**最新版**（`Sts2CharForge_更新包_V0.3.181.zip`）；
2. 用同一份存档**重新生成**（会清掉旧工程并重写 `cs/`），再**重新构建 / 安装**；
3. 进图鉴确认：只剩 1 张打击 / 1 张防御；日志里能看到「已隐藏初始卡副本」或「移除了 N 张初始卡副本」。

> 只更新生成器、不重新生成 / 重建，图鉴不会变 —— 旧 dll 里没有这些判据。

## 版本

```text
V0.3.181
```
