# V0.3.205 — 锻造【效果】里「作用对象」和「变量对象」重叠

用户截图：锻造图【效果】模块选「变量」时，「作用对象（本条效果对谁生效）」和新的「变量对象」两行叠在同一格。

## 真因

`ShowTargetSideRow` 的判据是：

```csharp
public bool ShowTargetSideRow => IsForgeChain || UsesTargetSideEffective;
```

锻造链（`IsForgeChain = true`）**对所有效果种类都强制显示**旧的「作用对象」行。
但「变量」在 V0.3.200 已经有了自己的「变量对象」行；
「播放原版特效」在 V0.3.202 也有了「播放位置」行。

两行都绑在 `Grid.Row="2"`，于是叠在一起。

## 改法

锻造链下，这两档不再显示旧的「作用对象」：

```csharp
public bool ShowTargetSideRow =>
    (IsForgeChain && Kind is not ("VarWrite" or "PlayVanillaVfx"))
    || UsesTargetSideEffective;
```

- 「变量」：只显示「变量对象（私有变量对谁生效）」；
- 「播放原版特效」：只显示「原版特效 / 播放位置 / 等待秒数」；
- 其它锻造效果照旧显示「作用对象」。

## 验证

```text
开发版 --uicheck：5271 PASS / 0 FAIL
部署版 --uicheck：5271 PASS / 0 FAIL
```

新增断言：

- 锻造【变量】：`ShowTargetSideRow = false`、`IsVarWrite = true`（只留变量对象）；
- 锻造【播放原版特效】：`ShowTargetSideRow = false`、`IsPlayVfx = true`（只留特效栏）。

## 版本

```text
V0.3.205
```
