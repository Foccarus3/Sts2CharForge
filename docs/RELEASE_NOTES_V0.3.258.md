# V0.3.258 — 升级后图独有的钩子（如「这张牌被消耗时」）不再对未升级牌生效

## 用户反馈（DebtorMod (4).json）

> 串联效果的第一个效果为消耗卡牌时，当自身为带有消耗关键词卡牌，打出后尽管没有消耗
> 对应效果一所消耗的其他卡牌，还是会因为自己是消耗而执行效果2的效果。

## 真因：V0.3.242 只说明了旧升级后图，还漏了一个生成器 bug

「锻造卡 4」（`SevenCard14`，自带 `Exhausts=true`）这份存档：

- **升级前图**：`打出时 → 消耗卡牌 6 张诅咒 → 从抽牌堆拿 1 张攻击牌`
  - 生成代码里门控是对的：`bool __fgDid... = false; foreach (...) { Exhaust(...); __fgDid = true; }`
    → `if (__fgDid) { ... 拿牌 ... }`。没选到诅咒时第二条不会执行。
- **升级后图**：除了 `打出时 → 消耗卡牌 6 张`，还留着一条独立旧链：
  `这张牌被消耗时 → 抽 1 张牌 + 从弃牌堆拿 1 张牌`。

V0.3.242 说明了这条是「升级后图」里的旧链；但生成端其实还有个 bug：
**`ForgeGraphGen.EmitHook` 给升级后图独有的非 OnPlay 钩子生成直接 override 时，没有生成
`base.IsUpgraded` 守卫**。所以即使牌**没升级**，它带着 `Exhausts=true` 打出后自己进了消耗堆，
也会触发那个本应只在升级后生效的 `AfterCardExhausted` → 执行「抽 1 + 从弃牌堆拿 1」。
于是看起来就是：升级前图的串联门控明明是 false，效果2却还是跑了。

（`OnPlay` 分支本来就是 `if (base.IsUpgraded) ForgeGraphOnPlayUpgraded(...) else ...`，
所以只有「被消耗时 / 被丢弃时 / 被抽到时 …」这些直接 override 的升级后钩子会漏版本判定。）

## 改法

`ForgeGraphGen.EmitHook` 在 `ctx.Scope == "Card" && ctx.Upgraded` 时，方法体最前面生成：

```csharp
if (!base.IsUpgraded) return;   // V0.3.258：此钩子来自升级后图，未升级时不执行
```

覆盖所有升级后图独有的卡牌钩子（不只 `AfterCardExhausted`）。
`ForgeGraphOnPlayUpgraded` 也带上这个守卫（原来 OnPlay 已经在外面二选一，多一层无影响）。

用 `DebtorMod (4).json` 重新生成 `SevenCard14` 后：

- 升级前 `ForgeGraphOnPlay` 的 `if (__fgDid...)` 门控保持不变；
- 升级后 `AfterCardExhausted` 方法体第一句现在是 `if (!base.IsUpgraded) return;`；
- 未升级卡不会再触发升级后图的「这张牌被消耗时」链。

## 还需要你确认 / 处理的一件事

如果你测试的其实是**升级后的**「锻造卡 4」，它在升级后图里确实还存着旧的
`这张牌被消耗时 → 抽 1 / 从弃牌堆拿 1` 链 —— 那是**升级后**真实配置，会继续触发。
不需要的话请在生成器选中这张牌 → 切到「升级后」图 → 删掉那条旧链，或点
「⧉ 一键复制「升级前」的内容」覆盖成新的消耗→拿牌串联。

## 验证

- 用 `DebtorMod (4).json` 读入重新生成 `SevenCard14` 源码：升级后 `AfterCardExhausted`
  带 `if (!base.IsUpgraded) return;`，升级前 `ForgeGraphOnPlay` 的 `__fgDid` 门控仍在；
- 新建「仅升级后有『被消耗时抽牌』钩子」的探针工程并 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5388 PASS / 0 FAIL**（新增 V0.3.258 一条）；
- 未在游戏内实际打牌验证。

## 生效方式

更新到 V0.3.258 → **重新生成工程 → 构建 + 安装**。

## 版本

```text
V0.3.258
```
