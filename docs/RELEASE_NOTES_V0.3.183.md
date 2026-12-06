# V0.3.183 — 初始卡「份数」改回本体做法：同一个类重复 N 次（不再生成 XxxCopyN），旧行为保留成开关

用户转来一份《初始卡牌副本类问题》的说明，核心结论：

> 初始卡牌的「份数」应该编译成「同一个类重复 N 次」，而不是「生成 N 个不同的类」。

核对本体源码后确认这个结论是对的：

- `ModelDb.Card<T>()` 每次返回**同一个规范实例**；
- 但 `Player.PopulateStartingDeck()` 对 `Character.StartingDeck` 的**每一项**都调 `item.ToMutable()` ——
  所以本体 `Ironclad.cs` 里写 5 次 `ModelDb.Card<StrikeIronclad>()` 得到的是 5 张独立可变牌；
- 因此根本不需要为第 2..N 份起不同的类名。

## 一、改了什么

**默认**：`StartingCopies = N` → 生成 `ModelDb.Card<X>()` 重复 N 次：

```csharp
public override IEnumerable<CardModel> StartingDeck =>
[
    ModelDb.Card<SevenStrike>(),
    ModelDb.Card<SevenStrike>(),
    ModelDb.Card<SevenStrike>(),
    ModelDb.Card<SevenStrike>(),
    ModelDb.Card<SevenDefend>(),
    ...
];
```

因此：

- 存档里只有 `CARD.XXX`，**没有** `_COPY2/3/4`；
- 改份数不会留下未知 ID / 丢卡；
- 卡池、图鉴、本地化里**不会**多出副本条目（也不再需要那几处隐藏补丁）；
- 同一张牌的 N 份是**连续排列**的（打 打 打 打 防 防 防 防 …）。

## 二、旧行为保留成开关（重要）

V0.3.83 当初是为了修一个多人不同步报告才拆副本的。这次虽然核对了本体做法，但没法在游戏里复测联机，
所以把旧行为保留成角色页的一个勾选框：

> ☐ **初始卡份数拆成独立副本 CardModel（XxxCopy2 / Copy3…，旧做法）**

- **默认不勾**（新存档 / 新角色都是干净的本体做法）；
- 勾上 = V0.3.83~V0.3.182 的行为（生成 `XxxCopyN` 类、进卡池、副本隐藏补丁都照旧）；
- 恢复旧工程时：工程里带 `CET:StarterCopyOf` 标记 → 恢复出来的存档自动勾上（保住那局）；
  新式工程（同类重复）恢复成不勾。

⚠ **旧存档注意**：如果你正在进行的这一局里已经写入了 `_COPYn` 卡，
更新后默认生成会把那些类删掉（日志里会出现 Unknown card ID，那几张牌会丢）。二选一：

1. 想保住这一局 → 勾上「拆成独立副本」再生成 / 重建（模型 ID 和旧存档一致）；
2. 不想要这局了 → 直接开新的一局（推荐，之后存档就永久干净了）。

## 三、验证

`--uicheck` 新增 6 条断言：

| 断言 | 结果 |
|---|---|
| 默认「不拆副本类」 | 通过 |
| 不拆时初始卡组 = 同一个类重复 N 次 | 通过 |
| 不拆时图鉴补丁 / 本地化里没有副本条目 | 通过 |
| 全量生成（不拆）→ 没有 `XxxCopyN.cs`、初始卡组同类 ×3 | 通过 |
| 勾选后仍按旧行为生成 `XxxCopy2/3`（保旧存档） | 通过 |
| （旧）V0.3.83~V0.3.166 的副本测试（手动 `Expand`） | 通过 |

```text
V0.3.183 开发版 --uicheck：5191 PASS / 0 FAIL
```

另外真生成两种模式的工程各一份并检查产物：

```text
split=False → copy files=（空）  deck: ModelDb.Card<SevenStrike>() ×4  pool copy=False  图鉴补丁=False
              恢复：strikeCopies=4  splitFlag=False
split=True  → SevenStrikeCopy2/3/4.cs   deck: 原卡 + 3 副本   恢复：strikeCopies=4  splitFlag=True
```

## 四、说明

- 这份说明里提到的「改份数破坏存档」「存档污染」「排序错乱」三个问题，默认模式下都不再存在；
- 旧存档兼容（把 `_COPYn` 静默映射回 `CARD.XXX`）没有做运行时补丁：只影响**正在进行的那一局**，
  按上面「想保住这一局」的办法处理即可，开新档后不会再产生；
- 「拆独立副本」只建议作为过渡 / 排障用，新开一局后请关掉。

## 版本

```text
V0.3.183
```
