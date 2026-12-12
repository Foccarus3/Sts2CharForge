# V0.3.204 — 自定义音频：战斗 / 对局结束时停止 + 循环播放开关

用户要求：

1. 「播放音频文件（我上传的）」在对局结束后还在响，希望结束时停掉；
2. 增加「循环播放」勾选项，**默认不勾**。

## 一、结束播放

### 真因

自定义音频用的是 Godot `AudioStreamPlayer`，挂在场景根节点上；
只有 `Finished` 事件触发（音频自然播完）才会 `QueueFree`。

- 循环音频永远不会 `Finished`；
- 非循环音频如果比战斗长，也会继续放到播完；
- 没有任何「战斗结束 / 对局结束」的停止逻辑。

### 改法

只要存档里有**任何一条**「播放音频文件」，就生成 `cs/ForgeSfx.cs`，统一登记所有播放器：

```csharp
private static readonly List<AudioStreamPlayer> Active = new();

public static void StopAll()
{
    for (int i = Active.Count - 1; i >= 0; i--)
    {
        AudioStreamPlayer sfx = Active[i];
        if (!GodotObject.IsInstanceValid(sfx)) continue;
        sfx.Stop();
        sfx.QueueFree();
    }
    Active.Clear();
    Replaceable.Clear();
}
```

并在三个时机统一停：

- `CombatManager.Reset(bool)` → **战斗结束 / 切换战斗**（Postfix）
- `RunManager.Abandon()` → 玩家放弃本局（Prefix）
- `RunManager.OnEnded(bool)` → 对局正常结束（Postfix）

这样循环音频、长音频都不会跨战斗 / 跨对局继续响。

## 二、循环播放

效果「播放音频文件（我上传的）」下面新增：

```text
☐ 循环播放（战斗 / 对局结束时自动停止）
```

**默认不勾**。勾上后：

```csharp
ForgeSfx.Play("res://audio/xxx.ogg", volumeDb, replaceable: false, loop: true);
```

按 Godot 的音频格式分别设置：

- `AudioStreamOggVorbis.Loop`
- `AudioStreamMP3.Loop`
- `AudioStreamWav.LoopMode = Forward / Disabled`

三种格式都覆盖。

## 三、兼容性

- 没勾循环的音频行为不变（放完自动回收），只是现在也走 `ForgeSfx` 登记，以便结束时统一停止；
- 「会被下一个自定义音频顶替 / 仅能被同组音频顶替」逻辑保持不变；
- 回读：`CET:SfxLoop=1` 标记会写进生成的代码，`ProjectRecovery` 能认回来。

## 四、验证

```text
开发版 --uicheck：5269 PASS / 0 FAIL
部署版 --uicheck：5269 PASS / 0 FAIL
```

新增断言：

- 自定义音频默认不循环；
- 勾循环 → `ForgeSfx.Play(..., loop: true)` + `CET:SfxLoop=1`；
- 小助手含 `StopAll` + `CombatManager.Reset` / `RunManager.Abandon` / `RunManager.OnEnded` 三个停止补丁；
- 循环按 Ogg / MP3 / Wav 三种格式设置。

另生成一份带循环音频的完整工程并构建：**0 错误**。

## 版本

```text
V0.3.204
```
