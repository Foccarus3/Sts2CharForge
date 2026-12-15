# V0.3.218 — 美味饼干图标只替换本模组角色

用户报告：美味饼干（YummyCookie）图标补丁是「暴力替换所有图标」，应该只替换对应模组的。

## 真因

生成出来的 `YummyCookieIconPatch` 用 Harmony 前缀无条件覆盖 `YummyCookie.IconBaseName`：

```csharp
static bool Prefix(YummyCookie __instance, ref string __result)
{
    __result = "模组_yummy_cookie";
    return false;
}
```

它没有判断这只遗物属于谁，所以：

- 玩原版角色时，原版的美味饼干图标也被换掉；
- 图鉴 / 奖励预览里的规范模型也被盖掉；
- 多个生成器 mod 同时装时，每个 mod 的补丁都会抢这个 getter，最后谁生效取决于加载 / 补丁顺序，图标变成「不是自己的」那只。

## 改法

只替换属于本模组角色的那一只：

```csharp
static bool Prefix(YummyCookie __instance, ref string __result)
{
    if (__instance.IsCanonical) return true;                      // 图鉴 / 预览等规范模型：交回本体
    if (__instance.Owner?.Character is not 我们的角色类) return true;   // 别的角色：交回本体
    __result = "模组_yummy_cookie";
    return false;
}
```

- 我们的角色持有美味饼干 → 用我们上传的图标；
- 原版角色 / 别的 mod 角色 → 原版自己的美味饼干图标；
- 图鉴 / 奖励预览等 `Owner == null` 的规范实例 → 原版自己的规则；
- 多个 mod 同时装时，每个补丁只认自己的角色，不再互相覆盖。

## 验证

```text
开发版 --uicheck：5292 PASS / 0 FAIL
```

新增断言：

- 生成补丁包含 `IsCanonical` 守卫；
- 生成补丁包含 `Owner?.Character is not <角色类>` 守卫。

另生成带美味饼干图标的完整工程并构建：**0 错误**；生成的补丁里确实有这两道守卫。

## 使用提醒

更新生成器后，需要重新「生成工程」→「构建 + 安装」，旧 mod 里仍是旧的无条件替换补丁。

## 版本

```text
V0.3.218
```
