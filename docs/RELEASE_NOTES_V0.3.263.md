# V0.3.263 — 自定义状态页的效果下拉不再按 NeedsCard 排除插件效果

## 用户建议

附《生成器建议-自定义状态页漏掉需要目标卡的插件效果.md》。

插件「被攻击命中时机」v1.1 的 `BeePreviewDraw` / `BeePreviewDiscard` 声明了 `needsCard: true`
（需要「目标卡」那一栏）。它们能直接写进配置并生成状态代码，但自定义状态页的
「添加效果」下拉搜不到 —— 因为 `MainWindow.PowerKinds` 把 `NeedsCard` 当成了排除条件。

## 真因

```csharp
public IReadOnlyList<EffectKindOption> PowerKinds =>
    EffectCatalog.AllEffectKinds
        .Where(k => PowerTriggers.Supports(k.Kind)
            || (PluginRegistry.EffectOf(k.Kind) is { NeedsCard: false }))
        .ToList();
```

`NeedsCard` 只表示「界面要显示目标卡那一栏」（供 `{card}` / `{spawncardtype}` 使用），
不代表「不能用在状态链」。插件模板由插件作者提供，只要它能在状态链里生成就是有效的；
校验器本来也显式放行所有插件效果。内置效果的状态白名单 `PowerTriggers.Supports` 才是
真正管「哪些效果不能在状态链里用」的那一层。

## 改法

```csharp
public IReadOnlyList<EffectKindOption> PowerKinds =>
    EffectCatalog.AllEffectKinds
        .Where(k => PowerTriggers.Supports(k.Kind)
            || PluginRegistry.EffectOf(k.Kind) is not null)
        .ToList();
```

- 插件效果不再因 `NeedsCard` 被过滤（`needsCard: true/false` 都能在自定义状态下拉里选）；
- 内置效果仍**只**按 `PowerTriggers.Supports` 原白名单，没有增减；
- 没改生成代码、没改校验器，已有手动填配置的生成结果不变；只恢复界面的可选择项。

## 验证

- 自检临时插件新增一个 `needsCard: true` 的效果 `UiCheckPluginCardFx`，加载后：
  - `PowerKinds.Any(k => k.Kind == "UiCheckPluginCardFx")` 为 true；
  - `PluginRegistry.EffectKinds.All(k => PowerKinds.Any(p => p.Kind == k.Kind))` 为 true；
  - 排除插件后的 PowerKinds 列表与加载前逐项相等（内置白名单不变）；
- 开发版 `--uicheck`：**5397 PASS / 0 FAIL**（新增 V0.3.263 两条断言：needsCard 插件效果进下拉、内置白名单前后一致）；
- 未在真实插件「被攻击命中时机」的 UI 里实际点击复验；该插件效果模板与状态链生成端
  本轮没有改动。

## 生效方式

更新到 V0.3.263 后重启生成器 → 自定义状态 → 任意触发时机 →「添加效果」即可搜到
需要目标卡的插件效果；**无需重新生成 / 安装已有工程**（仅界面下拉改动）。

## 版本

```text
V0.3.263
```
