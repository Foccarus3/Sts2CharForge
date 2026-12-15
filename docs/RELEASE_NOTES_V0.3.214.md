# V0.3.214 — 修复多个生成器角色同时安装时，百科角色筛选器头像都用铁甲战士

用户报告：同时安装多个 CharForge 制作的角色 mod 后，百科（卡牌图鉴）的角色筛选器里只有第一个头像正确，其他角色都显示铁甲战士头像。

## 真因

生成器为了给别的 mod 的角色补上卡牌图鉴筛选器，生成了一段 `AddOtherCustomCharacters`：

```csharp
foreach (CharacterModel ch in ModelDb.AllCharacters)
{
    ...
    Texture2D? icon = ResourceLoader.Load<Texture2D>(VanillaIcon);   // ← 固定铁甲战士
    ...
}
```

而 `VanillaIcon` 是：

```text
res://images/ui/top_panel/character_icon_ironclad.png
```

第一次打开的 mod 会：

1. 给自己建一个正确的筛选器（用自己的 `OurIcon`）；
2. 遍历 `ModelDb.AllCharacters`，给**其他所有 mod 的角色**补筛选器；
3. 这些补出来的筛选器全部拿铁甲战士头像；
4. 后面那个 mod 再跑时，`map` 里已经有这些角色，直接跳过，头像就固定在铁甲战士。

所以：

```text
第一个 mod 自己的筛选器 → 正确
第一个 mod 替别的角色补的 → 全是铁甲战士
后面的 mod 不再重做 → 一直错
```

## 改法

给别的角色补筛选器时用那只角色自己的头像：

```csharp
Texture2D? icon = ch.IconTexture ?? ResourceLoader.Load<Texture2D>(VanillaIcon);
```

- `ch` 是 `ModelDb.AllCharacters` 里的那只角色；
- `ch.IconTexture` 会按 `CharacterModel.Id.Entry` 去找 `character_icon_<id>.png`；
- 只有那只角色确实没有头像时才回退到铁甲战士占位；
- 自己的筛选器逻辑不变（`OurIcon` 优先）。

## 验证

```text
开发版 --uicheck：5286 PASS / 0 FAIL
```

新增断言：

- 生成代码里「别的 mod 角色」的图标是 `ch.IconTexture`，不再是固定的 `VanillaIcon`。

## 使用提醒

这不是「只更新一个 mod」就能解决的事：**最先加载的那个生成器 mod** 会替其他角色建筛选器。

建议：

1. 更新到 V0.3.214；
2. 把同时安装的**每个 CharForge 角色 mod**都重新「生成工程」→「构建 + 安装」；
3. 再进百科确认每个角色头像。

如果暂时只更新一个，至少要更新**最先加载的那个**；其他旧 mod 仍可能用旧代码先建出铁甲战士头像。

## 版本

```text
V0.3.214
```
