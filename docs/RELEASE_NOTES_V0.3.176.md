# V0.3.176 — 两个角色都用「额外资源量」时互相影响（上限 / 图标），以及非战斗状态加星的空引用

用户报（附 `LUOv7.json` / `YaniNeko.json` 和两份 godot 日志）：

> 当两个存档都使用额外资源量时，两个模组的额外资源会被相互影响，包括图标和上限，
> 生成器的「额外资源量上限」好像没有判断角色归属。

另附别人反馈两条：① `player.PlayerCombatState.Stars` 没判空，非战斗状态加星会空引用；
② 复用「星星」这个设计本身脆弱（本体星星卡会互相影响，长远应做独立计数器）。

## 一、上限互相影响：真因是**上限补丁没有角色归属判断**

额外资源量做在本体「星星」上，上限靠给 **全局** `PlayerCmd.GainStars` 打 Harmony 前缀夹增量。
以前那个前缀对**所有玩家**都按本模组的上限夹 —— 两个模组同时装时，两个前缀都会跑，
谁后跑谁说了算：A 的上限 5、B 的上限 3，两边都会被压到 3（或反过来被放宽）。

现在补丁先看角色：

```csharp
public static bool Prefix(Player player, ref decimal amount)
{
    if (amount <= 0m) return true;
    if (player?.Creature is null) return true;
    if (player.Character is not <我们的角色类>) return true;   // ← 新增：不是我的角色，一点都不夹
    if (player.PlayerCombatState is null) return true;         // ← 新增：非战斗状态判空
    ...
}
```

于是 A 的上限只夹 A 的玩家、B 只夹 B 的玩家（多人局里各自一份星星，互不影响）。

## 二、图标互相影响：meta 键是全局同名字符串

计数器补丁用节点 meta 记「这个计数器归我 / 已经改造过」。这些键以前是**写死的常量**：

```csharp
internal const string MineMeta = "forge_extra_resource_mine";
internal const string AppliedMeta = "forge_extra_resource_ui";
```

两个模组装在一起时用的是**同一个键**：B 的 `Initialize` 补丁看到「不是我的角色」就会
`RemoveMeta("forge_extra_resource_mine")` —— 把 A 刚打上的标记摘掉，于是 A 的图标在节点重建 /
进下一场战斗后不再重贴（表现就是「图标变成对方的 / 变回本体星星」）。

现在所有 meta 键都带上角色前缀（`SEVEN_A_forge_extra_resource_mine` 这种），
一共 5 个：归属 / 已改造 / 名字标签 / 提示条 / 首次日志。

## 三、空引用（别人反馈的第 1 条）

- 上限补丁里读 `player.PlayerCombatState.Stars` 之前判空（非战斗状态直接放行）；
- 遗物 / 药水「扣额外资源量」生成的那句也加了守卫：
  `if (base.Owner.PlayerCombatState is not null) await PlayerCmd.SetStars(...)`。

## 四、关于「复用星星」这个设计（反馈第 2 条）

这一点**承认是设计限制**，这版没有改成独立计数器：

- 本体没有「自定义资源」的扩展点；计数器外观、卡面费用图标、`PlayerCombatState.Stars` 的涨落
  都是本体的星星。要做真正独立的资源，得自己造 HUD 节点 + 自己的一套费用系统（不改本体几乎做不到）；
- 这版做到的是：**两个模组之间**互不干扰（上限 / 图标 / 名字），以及空引用兜底；
- 同一个玩家身上的本体星星卡（例如储君的卡）仍然会读 / 写同一个计数器 —— 这是「复用星星」的固有代价。
  如果以后要做独立计数器，会作为单独的大版本。

## 五、验证

`--uicheck` 新增 5 条断言：

| 断言 | 结果 |
|---|---|
| 上限补丁先判断角色归属（只夹自己角色的玩家） | 通过 |
| 读 `PlayerCombatState.Stars` 之前判空 | 通过 |
| 两个角色的上限补丁各认各的角色类（A 不认 B、B 不认 A） | 通过 |
| 5 个 meta 键都带角色前缀（不再是全局同名键） | 通过 |
| 扣资源之前判空 | 通过 |

```text
V0.3.176 开发版 --uicheck：5164 PASS / 0 FAIL
```

另外真生成了两个角色（`SevenA` 上限 5 / `EightB` 上限 3）的完整工程，各自 `dotnet build`：**0 错误**，
两份 `StarCapPatch.cs` 分别是：

```csharp
if (player.Character is not SevenA) return true;
...
if (player.Character is not EightB) return true;
```

## 六、注意

- 更新后两个模组都要**重新生成 + 重建**（旧 dll 里的补丁还是没有归属判断的）。
- 这版不改变额外资源量的数据载体（还是星星），所以存档里已有的数量不受影响。

## 版本

```text
V0.3.176
```
