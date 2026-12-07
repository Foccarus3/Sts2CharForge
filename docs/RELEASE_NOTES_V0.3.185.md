# V0.3.185 — 深色模式下公式参数 / 参数参考窗看不清（浅底浅字）

用户报（截图：深色主窗右侧一整块白底、上面是很淡的灰字，内容是 `ThisCardDamage` / `A` / `X` / `Y` …）：

> 深色模式下，公式里的参数看不清

## 一、真因：三处「独立弹窗 / 独立窗口」没被深色模式刷到

主窗的深色模式是**递归遍历主窗可视树**、把浅色画刷换成深色（`ApplyDarkTheme`）。但下面这三处不在主窗树里：

### ① 公式框「…」的插入菜单（ContextMenu）

那 80+ 条参数就是 `ContextMenu` + `MenuItem`，它是**自己的弹窗可视树**：

- 模板默认还是系统浅色底（白）；
- 而深色模式把 `SystemColors.MenuTextBrush` 换成了浅灰 `#E8E8E8` → **浅底 + 浅字**。

### ② 参数参考窗（ParamReferenceWindow）

它是独立 `Window`，主题靠 `ApplyThemeToAuxWindow` 刷 —— 而它以前只认：

```csharp
if (Application.Current?.MainWindow is MainWindow main) ...
```

`Application.Current.MainWindow` 是「**第一个显示过的窗口**」：启动时先弹的「配置存档」对话框会把它占住，
对话框关掉也不会换回来 → 这个判断**永远不成立**，参考窗从来没被刷成深色（窗口底仍是 `#F5F5F5`，
文字却已经跟着 `UiText` 变成浅色）。

### ③ 可搜索下拉（SearchComboBox）的建议弹窗

同样是 `Popup` 独立树：文字继承不到主题色、`ScrollViewer` 也没有底色 → 深色下容易浅底浅字。

## 二、改法

1. **App.xaml 增加隐式样式**（`ContextMenu` / `MenuItem` / `Separator`）：

```xml
<Style TargetType="ContextMenu">
    <Setter Property="Background" Value="{DynamicResource UiFieldBg}"/>
    <Setter Property="Foreground" Value="{DynamicResource UiText}"/>
    <Setter Property="BorderBrush" Value="{DynamicResource UiBorder}"/>
</Style>
<Style TargetType="MenuItem">
    <Setter Property="Foreground" Value="{DynamicResource UiText}"/>
</Style>
```

2. **运行时新建的菜单再显式绑一次**：`ThemeContextMenu(menu)` 给菜单和每一项
   `SetResourceReference(…, "UiFieldBg" / "UiText" / "UiBorder")` —— 公式「…」插入菜单和
   「填入参数…」两个菜单都接了（不依赖隐式样式是否被模板吃掉）。

3. **参数参考窗**：

   - `ApplyThemeToAuxWindow` 改成在 `Application.Current.Windows` 里找真正的 `MainWindow`
     （排除自己）→ 参考窗现在真的会被 `ApplyAuxTheme` 刷深；
   - `CategoryHint` 里写死的 `Foreground="#666"` 换成 `{DynamicResource UiMuted}`（深色 = #B0B0B0）；
   - 左侧分类 `ListBox` 的底色 / 文字色绑主题资源。

4. **SearchComboBox 建议弹窗**：`ScrollViewer` 底色绑 `UiFieldBg`、面板文字色绑 `UiText`
   （浅色 = 白底黑字，深色 = 深底浅字）。

## 三、验证

`--uicheck` 新增 2 条断言（在 V0.3.132 的深色模式块里，切到深色后实测）：

| 断言 | 结果 |
|---|---|
| 深色模式下参数参考窗跟着主窗变深（窗底 / 分类列表 / 提示文字） | 窗底=深 列表=深 提示=浅 |
| 公式「…」插入菜单（ContextMenu）深色模式下也是深底浅字 | 样式=有 底=深 字=浅 |

```text
V0.3.185 开发版 --uicheck：5199 PASS / 0 FAIL
```

## 四、说明

- 浅色模式的外观**不变**（这些资源在浅色下就是白底 / 黑字）；
- 这三处都是「弹窗 / 独立窗」，以后再加类似的弹出界面，记得也给它绑 `UiFieldBg` / `UiText`，
  别只依赖主窗递归换色。

## 版本

```text
V0.3.185
```
