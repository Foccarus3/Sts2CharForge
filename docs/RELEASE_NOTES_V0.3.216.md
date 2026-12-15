# V0.3.216 — 自定义状态支持「隐藏状态」

用户要求：在「自定义状态」页的状态名字右侧增加「隐藏状态」勾选项，默认不勾；勾上后游戏里不显示这个状态，也不显示它的悬浮描述。

## 界面

「自定义状态」页 → 选中一个状态 → 名字输入框右侧：

```text
名字（游戏里显示的状态名）      [ ] 隐藏状态
```

- 默认**不勾**；
- 勾上后只影响显示，不影响状态本身；
- 改完需要重新「生成工程」→「构建 + 安装」才会生效。

## 生成行为

勾上后生成的 Power 类里多一行：

```csharp
protected override bool IsVisibleInternal => false;
```

这是本体 `PowerModel` 给「后台状态」预留的钩子。生成后的效果：

- 状态栏不显示这个状态的图标 / 层数（`NPowerContainer` 按 `IsVisible` 跳过）；
- 鼠标悬停时不显示它的描述（`PowerModel.HoverTips` 在 `!IsVisible` 时直接返回空列表）；
- 不再播放施加 / 移除 VFX；
- **状态仍然挂在角色身上**，层数、触发时机、效果、衰减、移除等全部照常运行。

不勾时生成结果与以前**逐字一致**（不写 `IsVisibleInternal`）。

## 验证

```text
开发版 --uicheck：5287 PASS / 0 FAIL
```

新增断言：

- 默认 `HideInGame == false`；
- 勾选后生成 `protected override bool IsVisibleInternal => false;`；
- 不勾时生成结果里没有这一行。

另生成一个带隐藏状态 `UiCheckHiddenPower` 的完整工程并构建：**0 错误**。

## 版本

```text
V0.3.216
```
