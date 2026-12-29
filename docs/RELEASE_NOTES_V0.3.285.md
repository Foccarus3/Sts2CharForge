# V0.3.285 — 修复第 2、3 幕篝火动画不显示

## 问题

用户配置里 `Animation.RestSite` 已填「篝火.gif」，第一幕篝火也能正常播放；但第二、三幕篝火
只剩待机动画。

日志对应关系：

- 第一幕篝火：`场景 id: VioletCrtstalGolemRestSite` → 请求并播放 `overgrowth_loop`，缩放 6、位置 (0,1)。
- 第二幕篝火：只挂载并播放 `idle_loop`，没有专属篝火动画的播放记录。
- 第三幕篝火：同样只有 `idle_loop`。

根因不在 GIF / 帧资源，也不在场景文件：

1. 动画页只有「篝火」一个 GIF 槽位，`AnimationSpec.Slots` 把它固定生成成 `overgrowth_loop`
   一套帧，生成的 `ModEntry.cs` 也只注册这一条。
2. 本体篝火按当前幕请求动画：第一幕 `overgrowth_loop`、第二幕 `hive_loop`、第三幕 `glory_loop`
   （生成的篝火补丁 `FrameAnimRestSiteAct` 也是这么转发的）。
3. 生成的运行时 `FrameAnimRegistry.CharDef.FallbackFor` 把缺失的 `hive_loop` / `glory_loop`
   都直接映射到 `idle_loop`，所以第二、三幕请求全部落回待机。

## 修复

在生成的逐帧动画运行时里调整缺失动作的回退链：

```
hive_loop  -> overgrowth_loop -> idle_loop
glory_loop -> overgrowth_loop -> idle_loop
```

- 第二、三幕篝火请求现在会复用第一幕的 `overgrowth_loop` 帧资源，不再直接掉回待机。
- 复用同一份 `AnimDef`，因此三个幕都会使用用户为「篝火」单独设置的参数
  （本存档里是缩放 6、Y 偏移 1、速度 1），不会误用全局待机参数（1.7 / -80）。
- 帧资源仍然只生成和打包一份，不变大；**不需要改存档 JSON 或重新上传 GIF**。
- 以后如果某存档真的单独生成了 `hive_loop` / `glory_loop` 帧，精确命中会优先，本回退不拦它。
- 篝火补丁的按幕请求逻辑保持原样。

## 验证

- `--uicheck`：**5512 PASS / 0 FAIL**。
- 新增回归用例：生成含篝火素材的工程，确认 `ModEntry.cs` 只注册 `overgrowth_loop`，
  而生成的运行时把 `hive_loop` / `glory_loop` 回退到 `overgrowth_loop`；
  篝火补丁仍按 0/1/2 幕请求三套动作名。
- 改动只涉及生成器模板与自检；本机没有用户游戏安装与生成工程，**未在游戏内实机复测**。

## 更新后怎么让它生效

1. 完全关闭并重新打开 Sts2CharForge（确保是新版 V0.3.285）。
2. 打开 VioletGem 存档，点「① 生成工程」→「② 一键构建 + 安装」。
3. 重启游戏，进入第二、三幕篝火查看。已有的 GIF 和 JSON 配置不用改。

## 附带说明

用户日志里另有一条 `Attempted to add a creature outside of combat`（召唤物 `VioletCrtstalGolemPet`
在 `BeforeSideTurnStart` 召唤时抛错），出现在 `DevConsole: win` 之后。它不是第二、三幕篝火
掉回待机的原因，本次没有改动；如果正常战斗也会复现，请另附新日志。
