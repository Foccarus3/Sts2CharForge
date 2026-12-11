# V0.3.196 —— 全体「失去格挡」包 try/catch 时，行尾注释把 `catch` 吞掉（CS1524 / CS1513）

> 用户报来的构建日志 + 存档（`TheDemon (2).json`）：
> ```
> cs\Cards\TheDemonCard33.cs(25,13): error CS1524 应输入 catch 或 finally
> cs\Cards\TheDemonCard33.cs(36,6):  error CS1513 应输入 }
> ```

## 复现（用他的存档原样生成那张卡）

卡「破甲」`TheDemonCard33`，两条效果：

| # | 效果 | 数值 | 对象 |
|---|---|---|---|
| 1 | 格挡 `Block`（负数 = 失去格挡） | −13 | **所有敌人** |
| 2 | 造成伤害 | 8 | 单个敌人 |

生成出来的 `OnPlay` 里第一条是这样：

```csharp
foreach (Creature foe in base.CombatState.HittableEnemies) {
    try { await CreatureCmd.LoseBlock(choiceContext, foe, …, base.Owner.Creature);   // 负数 = 失去格挡 } catch (Exception __fxEx) { Log.Warn("格挡：对一个目标施加失败（已继续下一个）：" + __fxEx.Message); }
}
```

注意 `// 负数 = 失去格挡` 后面紧跟的 `} catch (…) { … }` —— C# 的 `//` 一直吃到**行尾**，于是：

- 真正生效的只有 `try { await …;`（`try` 的 `{` 永远没关）；
- `} catch …` 全在注释里 → **CS1524**；
- 方法体少一层 `}` → 结尾 **CS1513**。

## 真因

V0.3.190 给「所有友方 / 所有敌方 / 全体单位 / 随机敌人」这类**循环**里的每一下加了保护：

```csharp
internal static string GuardBlockPerTarget(EffectSpec e, string line)   // CSharpCodeGen.cs
    => e.TargetSide is "AllEnemies" or "AllAllies" or "AllUnits" or "RandomEnemies"
        ? $"try {{ {line} }} catch (Exception __fxEx) {{ Log.Warn("格挡：…" + __fxEx.Message); }}"
        : line;
```

而「失去格挡」那条调用点传进来的 `line` **自带行尾注释**：

```csharp
c => GuardBlockPerTarget(e, $"await CreatureCmd.LoseBlock(…);   // 负数 = 失去格挡")
```

于是 `} catch (…) { … }` 被这个 `//` 注释掉了。

**触发条件**：效果是「失去格挡」（格挡填负数）+ 作用对象是「所有敌人 / 所有友方 / 全体单位 / 随机敌人」。
（其它几条调用点传的语句没有行尾注释，所以不会炸。）

## 修法

把行尾注释**摘出来**，接在整段 try/catch **后面**（语义不变，编译得起来、注释也还在）：

```csharp
internal static string GuardBlockPerTarget(EffectSpec e, string line)
{
    if (e.TargetSide is not ("AllEnemies" or "AllAllies" or "AllUnits" or "RandomEnemies")) return line;
    int cmt = line.IndexOf("//", StringComparison.Ordinal);
    string code    = cmt >= 0 ? line.Substring(0, cmt).TrimEnd() : line;
    string comment = cmt >= 0 ? "   " + line.Substring(cmt) : "";
    return $"try {{ {code} }} catch (Exception __fxEx) {{ Log.Warn("格挡：对一个目标施加失败（已继续下一个）：" + __fxEx.Message); }}{comment}";
}
```

修好后生成的是：

```csharp
try { await CreatureCmd.LoseBlock(choiceContext, foe, …, base.Owner.Creature); } catch (Exception __fxEx) { Log.Warn("…" + __fxEx.Message); }   // 负数 = 失去格挡
```

## 验证

- 用他的存档重新生成 `TheDemonCard33`：`catch` 在注释之前、大括号平衡（{ = 11，} = 11）
- `--uicheck` **5239 PASS / 0 FAIL**，新增 2 条：
  - 全体「失去格挡」包 try/catch 时 `catch` 不被注释吞掉、大括号差 0
  - 红线：原来那句「负数 = 失去格挡」的注释仍然保留
- 部署版自检：见发版记录

## 用户侧

升级后重新「生成工程 / 一键构建 + 安装」即可，配置不用改。
（旧版本上的临时绕法：把那条「失去格挡」的作用对象改成单个敌人 / 自己，或把数值改成正数。）

## 版本

- `V0.3.196`
