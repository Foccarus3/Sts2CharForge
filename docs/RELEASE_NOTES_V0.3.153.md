# V0.3.153 — 自定义描述里能写算术了（`{=Damage*2}` / `{Damage:diff()*2}`）

## 一、用户问

> `{Damage:diff()*2}` 可以让这种写法生效吗

结论：**以前不行**（`{=Damage*2}` 其实也不行 —— 见下面真因），**V0.3.153 起两种都能用**。

## 二、真因（两个）

1. **`:diff()` 是本体 SmartFormat 的格式化器，不是表达式**：它只会拿变量现成的
   BaseValue / PreviewValue 去染色，`*2` 这种算式它不会算。
2. **`{=Damage*2}` 一直显示 0**：工具那条「描述里的公式」以前只认得**自定义参数 / X / Y / 内置读数**，
   `Damage` 这种**动态变量名**认不出来 → 整条公式退回 `0m`（README 里举的 `{=Damage*2}` 是错的，
   这版一起修了）。

## 三、改法

1. **动态变量名进公式**：描述公式解析时，认不出的标识符退一步读**这张卡自己的**
   `DynamicVars`（`TryGetValue`，没声明的按 0，**不会** KeyNotFound）：

   ```csharp
   (card.DynamicVars.TryGetValue("Damage", out var __fgD0) ? __fgD0.PreviewValue : 0m)
   ```

   于是 `{=Damage*2}` = 2 × 当前伤害（升级后就是升级后的值）。

2. **`{名字:diff()<算术>}` 支持高亮**：生成一个**两个 lambda** 的描述变量
   —— 一个算 BaseValue（升级前）、一个算 PreviewValue（当前），再把文案改写成
   `{ForgeCardDescN:diff()}`，让本体那个 formatter 自己去比差值染色：

   ```csharp
   new ForgeCardDescVar("ForgeCardDesc0",
       (card, target) => 2 × 当前伤害,     // PreviewValue
       (card, target) => 2 × 升级前伤害),  // BaseValue
   ```

3. 「高亮字段…」开关**保住算术**：关掉高亮时 `{Damage:diff()*2}` → `{Damage*2}`（工具认这种裸写法），
   而不是变成 `{Damage}`（那会静默改掉数值）。

4. 校验器：`{Damage:diff()*2}` 不再报「不是合法公式」；描述里写了带算术的高亮占位符也算「有占位符」
   （不会再误报「写了 `:diff()` 却一个占位符都没有」）。

## 四、验证

`--uicheck` 新增 5 条断言：

| 断言 | 结果 |
|---|---|
| `{Damage:diff()*2}` 被认出来（内部编码 `diff:Damage*2`），普通 `{Damage:diff()}` 不被误改 | 通过 |
| 改写后是 `{ForgeCardDescN:diff()}`，普通 `{Damage:diff()}` 原样留着 | 通过 |
| `{=Damage*2}` 真的读卡自己的 `DynamicVars`（以前恒 0） | 通过 |
| `:diff()*2` 那个变量有 BaseValue + PreviewValue 两个 lambda | 通过 |
| 校验器认得这两种写法（不再报「不是合法公式」） | 通过 |
| 「高亮字段」开关保住算术（关 → `{Damage*2}`，开 → `{Damage:diff()*2}`） | 通过 |

```text
V0.3.153 开发版 --uicheck：5069 PASS / 0 FAIL
```

另外真生成了一份工程（描述里同时写了 `{=Damage*2}` / `{Damage:diff()*2}` / `{Damage:diff()}`），
`dotnet build`：**0 错误**。

## 五、用法

在「自定义描述 / 升级后的自定义描述」里：

| 写法 | 效果 |
|---|---|
| `{Damage}` | 当前数值，普通颜色 |
| `{Damage:diff()}` | 当前数值，升级后按差值变绿 |
| `{=Damage*2}` | **2 × 当前伤害**（算术；当前值，不高亮） |
| `{Damage:diff()*2}` | **2 × 伤害**，升级后按差值变绿 |
| `{=A+2}` | 自定义参数 A + 2（和以前一样） |

写 `{=Damage + Block}` 这种组合也行；变量名就是卡上真的声明过的那些（`{填入参数…}` 菜单里那批），
没声明的按 0 算。

## 版本

```text
V0.3.153
```
