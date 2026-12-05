# V0.3.178 — 敌人身上的「玩家回合开始时」在联机里状态分叉（StateDivergence）

用户报（3 人联机，附 godot 日志）：

> 玩家回合开始时 + 效果是给敌人扣层数，联机里导致状态不同步，游戏退回主菜单。
> 状态在敌人身上时 base.Owner.Player 是 null → 走 `LocalContext.IsMe(player)`，
> 那是**本机**判断：主机在自己回合开始时扣了 1 层、客机收到「主机的回合开始」时 IsMe=false 不扣 →
> 两端层数差 1、checksum 不一致 → `StateDivergence`。

不是个例：生成目录里 29 个状态文件都带着这段模板，凡是「可能挂在敌人身上 + 时机为玩家回合开始时」的都会中招。

## 一、真因

`EmitPlayerTurnStartOwnerGuard` 以前这么写：

```csharp
if (base.Owner.Player is not null) {
    if (player != base.Owner.Player) return;
}
else if (!LocalContext.IsMe(player)) {
    return;   // 状态在敌人身上：按本地玩家回合触发
}
```

`LocalContext.IsMe` 只认**本机**玩家 —— 挂着状态的敌人两端都有，但两端的「我」不是同一个人，
于是同一时刻一端扣层数、另一端不扣。V0.3.118 加这个分支是为了修「敌人身上永远不触发」，
但它在联机里引入了状态分叉。

## 二、改法：不按本地玩家过滤，改用**联机同步的回合号**去重

状态挂在敌人身上时（生成时会判断这只状态**有没有被施加到敌方**的效果）：

```csharp
else {
    // 所有客户端都进同一分支（不再按本地玩家过滤）
    if (player.PlayerCombatState is not { } __enemyTurnState) return;
    if (__enemyTurnState.TurnNumber == __lastEnemyTurn) return;   // 这个回合已经跑过
    __lastEnemyTurn = __enemyTurnState.TurnNumber;
}
```

- `TurnNumber` 是**联机同步**的回合号：两端算出来的判断完全一样 → 不会再分叉；
- 同一个回合号只跑一次：3 人局里每轮也只扣一次（和「玩家回合开始时」的直觉一致）；
- 三档时机（回合开始 / 开始后 / 最晚）各记一个字段（`__lastEnemyTurnEarly` / `__lastEnemyTurn` / `__lastEnemyTurnLate`），
  同时配三条也不会互相把对方的回合吃掉；
- **只挂给自己**的状态完全不改（还是 `LocalContext.IsMe`）—— 玩家身上的状态本来就没有分叉问题。

判断「可能挂在敌人身上」的判据：整份存档里有没有一条 `ApplyPower` / `TempPower` 效果指向这只状态的类、
且作用对象是敌方（Enemy / AllEnemies / RandomEnemies / AllUnits）。没被施加到敌方的一律走老文本（红线）。

> 没有改成「敌方阵营回合结束」那个钩子：那会把**玩家自己身上**的同类状态也挪到回合结束才跑，
> 语义变了（例如回合开始拿格挡会变成回合结束才拿）。这里选的是「钩子不变、只把判断换成两端一致的量」。

## 三、验证

`--uicheck` 新增 4 条断言：

| 断言 | 结果 |
|---|---|
| 会挂在敌人身上的「玩家回合开始时」不再出现 `LocalContext.IsMe(player)` | 通过 |
| 改成同步回合号去重（`__lastEnemyTurn` 字段 + 比较） | 通过 |
| 早 / 正常 / 晚三档各用一个去重字段 | 通过 |
| （红线）只挂给自己的状态照旧用 `LocalContext.IsMe`、文本不变 | 通过 |

```text
V0.3.178 开发版 --uicheck：5171 PASS / 0 FAIL
```

另外真生成了一份「卡牌给敌人施加自定义状态、该状态在玩家回合开始时扣血」的工程并 `dotnet build`：**0 错误**，
生成出来的守卫就是上面那段；同时对照生成「只给自己上状态」的那只，仍然保留 `LocalContext.IsMe`。

## 四、注意

- 更新后**重新生成 + 重建**才会生效（旧 dll 里还是 IsMe 判断）；
- 只有「可能挂到敌人身上」的状态生成文本会变，其它状态一个字都不变；
- 如果某个状态是**插件页面运行时**才施加到敌人身上的（编辑器里看不到那条 ApplyPower），
  生成器判断不到 —— 这种请把「施加」写在卡牌 / 状态 / 图里，或者告诉我再加一个手动开关。

## 版本

```text
V0.3.178
```
