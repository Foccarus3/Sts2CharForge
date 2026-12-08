# V0.3.188 — 深色模式下鼠标悬浮提示（ToolTip）看不清

用户报（截图：鼠标停在「自定义标签」输入框上，提示框是浅底、文字浅灰，基本看不清）：

> 鼠标悬浮的提示在深色模式下也看不清

## 一、真因：ToolTip 是独立弹窗，主窗的深色递归刷不到它

深色模式是遍历**主窗可视树**、把浅色画刷换成深色（`ApplyDarkTheme`）。但 `ToolTip` 和右键菜单一样，
是 WPF 单独开的**弹窗可视树**，不在主窗里：

- 它的模板默认用系统的提示框底色（浅色，`Info` 那套画刷）；
- 文字却跟着主窗主题变成浅色（`UiText` = `#E8E8E8`）；
- 结果就是「浅底 + 浅字」。

（V0.3.185 修的是同一个坑里的 `ContextMenu` 和参数参考窗，这次轮到 `ToolTip`。）

## 二、改法

`App.xaml` 增加一条 **ToolTip 的隐式样式**，颜色全部绑主题资源：

```xml
<Style TargetType="ToolTip">
    <Setter Property="Background" Value="{DynamicResource UiFieldBg}"/>
    <Setter Property="Foreground" Value="{DynamicResource UiText}"/>
    <Setter Property="BorderBrush" Value="{DynamicResource UiBorder}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Padding" Value="6,4"/>
    <Setter Property="HasDropShadow" Value="False"/>
</Style>
```

- 浅色主题：白底 + 黑字（和以前一样）；
- 深色主题：`#252525` 底 + `#E8E8E8` 字 + `#3A3A3A` 边框；
- 所有 `ToolTip="…"` 都走这条隐式样式（`DynamicResource` 会随主题实时刷）。

## 三、验证

`--uicheck` 新增 1 条断言（在 V0.3.132 的深色模式块里，切到深色后实测）：

| 断言 | 结果 |
|---|---|
| 悬浮提示（ToolTip）深色模式下也是深底浅字 | 样式=有 底=深 字=浅 |

```text
V0.3.188 开发版 --uicheck：5213 PASS / 0 FAIL
```

## 四、说明

- 浅色模式外观不变；
- 如果还有某个提示框是浅底浅字，多半是它的内容里**写死了颜色**（自定义 `ToolTip` 内容），
  把截图发我，我按那一处单独改。

## 版本

```text
V0.3.188
```
