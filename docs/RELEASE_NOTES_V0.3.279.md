# V0.3.279 — 修复不进入卡池的无色卡在百科中仍被锁 / 说清无色卡池归属

## 问题

用户反馈：不进入卡池的无色卡无法在百科中查看。

### 无色卡当前归属（生成器真实行为）

- `IsColorless = true` 的自定义卡**只登记进本体的公共无色池** `ColorlessCardPool`：
  由 `ModEntry.Initialize()` 调 `ModHelper.AddModelToPool(__colorlessPool, ...)`；
  它**不进入角色的 CardPool**。一张卡只属于一个池，`CardModel.Pool` 由池的 `AllCards` 反查。
- `InCardPool` **不是归属**，而是「可被随机来源（奖励 / 商店）抽到」：
  - 无色 + `InCardPool=true`：仍属于公共无色池，可被无色池的无色奖励 / 商店抽到；
    不会进角色普通战斗奖励，也不参与角色池「至少 3 张」的校验。
  - 无色 + `InCardPool=false`：**仍属于公共无色池**（卡框、能量图标、`CardModel.Pool` 都正常），
    但 `ColorlessPoolFilter` 会把它从 `GetUnlockedCards()` 的结果里摘掉，
    所以它不会进入无色奖励 / 商店 / 其它随机获取；只能由初始牌、事件或效果主动给予。
- 之前校验器的提示写着「那个勾对无色卡没作用，留着也不影响」是 V0.3.199 之前的旧话，
  与现在的过滤器矛盾；本次已改成分别解释「勾 / 不勾」。

### 为什么百科里看不到

本体 `NCardLibraryGrid.RefreshVisibility()` 用所有卡池的 `GetUnlockedCards(...)` 计算
`_unlockedCards`；`GetCardVisibility` 对不在这个集合里的卡一律返回 `Locked`。
V0.3.186 的 `ForgeCompendium` 已经在 `RefreshVisibility` 后把我们自己的卡补进
`_unlockedCards` / `_seenCards`，但它是挂在 `RefreshVisibility` 这个公开小方法上的 Postfix ——
一旦调用点被 JIT 内联，补丁就可能不执行；而每次打开百科的入口其实是
`NCardLibrary.OnSubmenuOpened()`（它内部调用 `_grid.RefreshVisibility()`）。

## 修复

- `CompendiumGen` 新增 `...CompendiumCardReopenPatch`：在
  `NCardLibrary.OnSubmenuOpened()` 的 Postfix 里，从私有 `_grid` 字段拿到网格，
  再次调用原有的 `CompendiumCardPatch.Apply(grid)`，把本 mod 的自定义卡补进
  `_unlockedCards` / `_seenCards`（集合 Add，重复执行无副作用）。
  - 原来的 `RefreshVisibility` Postfix 保留；
  - 列表 / 池子 / 奖励逻辑完全不改，只影响百科显示；
  - 对所有「因为 InCardPool=false / 诅咒 / 先古 / 状态 / 无色过滤而不在 GetUnlockedCards 里」
    的自定义卡都生效，不只无色。
- `ProfileValidator` 重写无色卡的提示：
  - `InCardPool=true`：明确是无色池的随机来源可抽到，不是加入角色池；
  - `InCardPool=false`：明确仍然是公共无色池卡，只是不进随机获取；
  - 去掉「那个勾对无色卡没作用」的旧文案，也去掉误导的「只有无色卡池相关来源才会给到它」。

## 关于这次附带的运行时日志

`godot2026-12-27T09.12.15.log` 加载的是 `Valkryia/BrynhildRing`（第 22/238 行），
不是 Sts2CharForge 生成的 TheDemon；RitsuLib 第 552–554 行警告的
`BRYNHILD_RING_CARDS_*` 是「不在任何 card pool」的卡，和本工具「无色卡登记进 ColorlessCardPool」不同。
因此该日志不能用来确认本工具生成物的运行时表现；本轮修复基于生成器代码与本体源码。

## 验证

- `--uicheck`：**5475 PASS / 0 FAIL**
  - 原有 V0.3.186 的 RefreshVisibility 解锁断言仍通过；
  - 新增 `OnSubmenuOpened` 兜底、`_grid`、`CompendiumCardPatch.Apply(grid)` 断言；
  - 新增无色 + 不加入卡池的“仍属于公共无色池”提示、仍生成百科补丁的断言；
  - 新增无色 + 加入卡池的提示为“可被无色卡池随机来源抽到”。
- 用一张无色 + InCardPool=false 的卡实际生成测试工程，确认 `cs/ForgeCompendium.cs`
  包含 OnSubmenuOpened 兜底且 `cs/ColorlessPoolFilter.cs` 存在，并 `dotnet build` 通过。
- 未在游戏百科里实际点击验证（这次日志来自另一个 mod，没有本工具生成物的运行记录）。
