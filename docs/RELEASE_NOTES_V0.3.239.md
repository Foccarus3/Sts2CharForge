# V0.3.239 — 修复自定义状态钩子里 choiceContext 兜底代码的编译回归

## 用户报告（截图 / 构建日志）

- V0.3.234 更新后，本质（万物皆空、愤懑在心、红皇后）与 CipherMod（封闭内心、小贼英雄、穿靴子的猫）
  的构建双双失败；
- 报错是生成出来的 `*.cs` 里出现了：

  ```csharp
  choiceContext ??= new BlockingPlayerChoiceContext();
  ```

- 作用域里的 `choiceContext` 是具体的 `HookPlayerChoiceContext`（或没有这个变量）时报：
  - `CS0019`：`HookPlayerChoiceContext` 与 `BlockingPlayerChoiceContext` 不能互相赋值；
  - `CS0103`：作用域里根本没有 `choiceContext`。
- 另外的 bzpower / C 组插件本身没有报错。

**这是生成器的回归，不是 C 组 / 插件作者的问题。** V0.3.234 里带入的是 V0.3.232 的敌人回合选牌上下文改动；
V0.3.235 只压住了「不选牌的钩子」的同类问题，选牌钩子的无条件兜底仍然在，V0.3.238 也未彻底消掉。

## 真因

`CustomPowerGen.EmitItemsWithAmountGate` 在 V0.3.235 后对**所有会选牌的触发时机**都写：

```csharp
choiceContext ??= new BlockingPlayerChoiceContext();
```

但没有确认当前钩子里的 `choiceContext` 是：

1. **可重新赋值的 base 类型**（参数 `PlayerChoiceContext`，或生成端自己声明的 base 类型变量）——
   此时 `??=` / 赋值 Blocking 才合法；
2. **具体的 `var choiceContext = new HookPlayerChoiceContext(...)`** —— 不能赋 Blocking；
3. **根本没有声明**（例如插件自定义 signature 的 `BeforeCardPlayed(CardPlay cardPlay)` 没有
   `PlayerChoiceContext choiceContext` 参数）—— `??=` 就是 CS0103。

## 改法

1. 新增生成期状态 `_choiceContextCanReassignToBlocking`：
   - 钩子签名带 `PlayerChoiceContext choiceContext` → true；
   - `EmitChoiceContextBootstrap` 自己声明 `PlayerChoiceContext choiceContext = new Blocking...` → true；
   - 自己声明 `var choiceContext = new HookPlayerChoiceContext(...)`（非 base 类型）或没有 → false。
2. `EmitItemsWithAmountGate` / `EmitEffects` 只有在状态为 true 时，才写：
   - `if (CurrentSide == CombatSide.Enemy) choiceContext = new BlockingPlayerChoiceContext();`
   - `choiceContext ??= new BlockingPlayerChoiceContext();`
   对具体 Hook 类型 / 没有变量的钩子不再写。
3. 插件自定义 signature 钩子在**没有声明 choiceContext 参数、但效果需要它**时，按本体做法补一个
   base 类型的局部上下文：
   - 有选牌（必须当场等）→ `PlayerChoiceContext choiceContext = new BlockingPlayerChoiceContext();`
   - 只要普通 context、无选牌 → `var choiceContext = new HookPlayerChoiceContext(...)`（原来的做法）。
   有 `PlayerChoiceContext choiceContext` 参数的签名继续直接用参数；参数是具体
   `HookPlayerChoiceContext` 的签名不尝试赋值 Blocking。
4. 保持 V0.3.232 的敌人回合选牌阻塞式修复：带 base 类型上下文的敌人回合钩子仍生成原守卫。
5. 其他未涉及此次问题的「游戏 v0.115.0 / 工具 v0.114.0 适配」警告是独立问题，本轮未改。

## 验证

- 开发版 `--uicheck`：**5343 PASS / 0 FAIL**；
- 新增断言：
  - 用插件自定义签名 `async Task BeforeCardPlayed(CardPlay cardPlay)` + 选牌效果，
    生成源码必须自动补 `PlayerChoiceContext choiceContext = new BlockingPlayerChoiceContext();`，
    并且不能再出现旧的未声明 `??=`；
  - 原有敌人回合 Blocking 守卫 / 玩家回合保留引擎上下文 / 无选牌钩子不写 `choiceContext` 的断言都保持通过；
- 把上述无 `choiceContext` 参数的自定义 `BeforeCardPlayed` 选牌样例生成到探针工程并 `dotnet build`：**0 错误**；
- 未在你提供的两个完整工程上重新跑（那两份工程和原始日志不在本机）；验证用的是同结构的探针样例。
- 未在游戏内实际验证。

## 你需要做什么

1. 更新到 **V0.3.239**；
2. 用新版本重新生成工程 → 构建 + 安装（旧生成源码不要复用）；
3. 之前临时加的「编译前清理 choiceContext 行」脚本可停用；若保留，它会掩盖同类问题——新版生成器
   应直接生成可编译的 `*.cs`。

## 版本

```text
V0.3.239
```
