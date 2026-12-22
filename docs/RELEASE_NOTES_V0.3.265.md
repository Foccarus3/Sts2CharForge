# V0.3.265 — 遗物属性新增「加入公共池（所有角色都能抽到）」

## 用户要求

> 遗物属性加个加入公共池的勾选项

（上一轮已说明：生成器做的遗物默认只进自制角色的 `RelicPool`，其它角色抽不到。）

## 新增

### 1. 界面

遗物属性（普通遗物页 + 锻造遗物模板）在「加入遗物池」下面新增：

```text
☐ 加入公共池（所有角色都能抽到）
```

默认**不勾**（老存档 / 老工程行为不变，遗物仍只进本角色池）。

### 2. 勾上之后做什么

- 通过本体的正规接口 `ModHelper.AddModelToPool`，在生成的 `cs/ModEntry.cs` 的
  `ModInitializer.Initialize()`（游戏初始化之前）里登记进：

  ```csharp
  MegaCrit.Sts2.Core.Models.RelicPools.SharedRelicPool
  ```

  所以本体角色和其它自制角色都能从自己的遗物奖励 / 商店里抽到它；

- **不再放进本角色的专属遗物池**：`RelicPoolSource` 的 `GenerateAllRelics()` 与
  `GetUnlockedRelics` 都会跳过勾了公共池的遗物。一个遗物只属于一个池，否则
  `RelicGrabBag.Populate` 会从「公共池 + 角色池」各拿一次，同一只遗物在奖励袋里重复、
  `RelicModel.Pool` 反查也不确定；
- 勾「加入公共池」时会自动取消该遗物的「加入遗物池」（避免界面显示一个勾着却无效的选项）；
  以后取消公共池时，需要再把「加入遗物池」勾回来才会回到本角色池。
- 先古稀有度仍不会被普通奖励抽到；校验器原先针对「先古 + 加入遗物池」的提示现在也会
  在勾了「公共池」时出现。

### 3. 从生成工程恢复

`ProjectRecovery` 会从 `ModEntry.cs` 里的
`AddModelToPool(__sharedRelicPool, __r<遗物类名>)` 认回 `InSharedRelicPool = true`，
所以从生成工程恢复后复选框不会丢。

## 验证

- 用一个「公共池」遗物探针生成工程：
  - `ModEntry.cs` 出现 `typeof(...SharedRelicPool)` 和
    `ModHelper.AddModelToPool(__sharedRelicPool, __rSharedPoolProbe265)`；
  - 角色专属 `*RelicPool.cs` 里不包含该遗物；
  - 探针工程 `dotnet build`：**0 错误**；
  - `ProjectRecovery.FromProject` 回读：`InSharedRelicPool=True`、`InRelicPool=False`、
    `HasUnparsed=False`；
- 没有勾公共池的旧配置：`ModEntry` 不出现 `__sharedRelicPool`（不污染老输出）；
- 开发版 `--uicheck`：**5402 PASS / 0 FAIL**（新增 V0.3.265 4 条：自动取消角色池、从角色池排除、ModEntry 登记、老存档不写登记）；
- 本机不能启动该游戏，未实际用本体角色 / 另一个角色抽到公共池里的遗物验证。

## 生效方式

更新到 V0.3.265 → 对要公开的遗物勾选「加入公共池」→ **重新生成工程 → 构建 + 安装**即可。
该改动会生成新的 `ModEntry.cs` 登记行，所以必须重新生成与构建。

## 版本

```text
V0.3.265
```
