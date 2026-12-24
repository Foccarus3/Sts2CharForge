# V0.3.273 — 角色页新增「卡牌拖尾颜色」

## 需求

卡牌在回合结束，或因事件移入右上角牌堆时，飞行动画的拖尾始终是默认铁甲战士红。
在「角色」页增加可配置的卡牌拖尾颜色。

## 实现

- `CharacterProfile.TrailColor`（JSON 字段，默认空字符串）：
  - 留空 = 原样复制本体的 `card_trail_ironclad.tscn`，继续保持默认红色（老存档 / 基线逐字不变）。
  - 填 6 位十六进制 `RRGGBB`（可带 `#`）= 保存该颜色，生成时重着色拖尾场景。
- 角色页（地图画线颜色下面）新增「卡牌拖尾颜色」：
  - 输入框绑定 `Profile.TrailColor`，右侧带 `HexBrush` 色块预览。
  - 留空提示：默认铁甲战士红色。
- 校验器：
  - 非法颜色报 **错误**；只接受 6 位 RRGGBB（不接受 8 位透明度）。
  - 留空不提示。
- `ArtGenerator`：利用角色类固有的
  `CharacterModel.TrailPath => scenes/vfx/card_trail_<角色ID>.tscn`，
  生成 `scenes/vfx/card_trail_{slug}.tscn` 时：
  - 对场景里所有彩色的 `modulate = Color(...)` 和粒子
    `colors = PackedColorArray(...)` 用 HSV 转换重着色；
  - 保留原色阶的饱和度 / 明度相对层次与 alpha；
  - 饱和度 0 的白色 / 灰色渐变保持不变。
  - 这覆盖所有走 `Character.TrailPath` 的卡牌飞行动画（回合结束、事件移入右上角牌堆、
    洗牌 / 抽牌等），不是只改某一个调用点。

## 验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5451 PASS / 0 FAIL**。
  - 新增角色页输入框 / 标签断言。
  - 新增 `ArtGenerator.RecolorCardTrailScene` 重着色、留空不改、灰度不变、alpha 保留断言。
  - 新增非法颜色校验与 JSON 存档往返断言。
  - 新增 `ArtGenerator.Generate` 实际写出重着色后的 `card_trail_{slug}.tscn` 的集成断言。
- 未在游戏里实际逐次查看不同颜色的飞行拖尾（以生成场景内容和自检断言为准）。
