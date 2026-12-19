# V0.3.251 — 选人背景视频节点名改为每个模组唯一

## 用户反馈

> 如果同时安装多个由 CharForge 生成、并且都带背景视频的 mod，它们生成的视频节点都叫
> `__forge_select_bg_video`，挂在同一个游戏界面节点 `AnimatedBg` 下，节点名可能冲突
> （Godot 会自动改名）。只装自己的 mod 就不受影响。

## 真因

`SelectBackgroundVideoGen` 生成的运行时类把节点名写死为：

```csharp
private const string NodeName = "__forge_select_bg_video";
```

多个带背景视频的模组都一样，Godot 在同一父节点 `AnimatedBg` 下可能会把后加入的重名节点自动改名。
而同一份生成代码里的 `HideVanilla()` / `ShowVanilla()` 用 `ci.Name != NodeName` 来保护自己的视频节点；
一旦自己的节点被自动改名，它也会被自己藏掉，并且可能和别的模组互相隐藏/恢复节点。

## 改法

每个模组的 `NodeName` 改为带稳定唯一后缀：

```text
__forge_select_bg_video_<CharEntry>_<ModId 的 8 位十六进制短哈希>
```

例如示例工程：

```text
__forge_select_bg_video_SEVEN_F9533DEF
```

- 同一个模组每次生成名字相同（FNV-1a 稳定哈希，不是随机数）；
- 不同模组（CharEntry 或 ModId 不同）得到不同的节点名，不再让 Godot 自动改名；
- `HideVanilla()` / `ShowVanilla()` 继续按 `NodeName` 保护自己；
- 只有带背景视频的模组会变；其它生成内容不受影响。

## 验证

- 开发版 `--uicheck`：**5370 PASS / 0 FAIL**；
- 新增 V0.3.251 自检：两个不同 ModId 的工程生成出不同的 `NodeName` 常量，旧的无后缀节点名不再出现；
- 单独探针：
  - `Seven` 示例角色 → `__forge_select_bg_video_SEVEN_F9533DEF`
  - 改 `ModId` 的第二个角色 → `...SEVEN_8F7585D1`
- 未在游戏内同时安装两个真实模组验证。

## 生效方式

更新到 V0.3.251 后需要**重新生成工程 → 构建 + 安装**；
旧工程里的 `NodeName` 常量不会自动变。

## 版本

```text
V0.3.251
```
