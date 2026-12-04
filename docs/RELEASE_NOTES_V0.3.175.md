# V0.3.175 — 先古 / 诅咒 / 状态页的卡也能标标签了

用户要求：

> 先古 / 诅咒 / 状态页的卡都没有标签，一起加上

## 一、界面上三页都补上了

「诅咒 / 先古 / 状态」页的两块详情栏（`CurseDetail` / `SpecialCardDetail`）以前没有标签那一栏，
现在和卡牌页一样：

- **本体卡标签** 9 个勾选框（Strike / Defend / Minion / OstyAttack / Shiv / Wah / Cho / Ki / Shoot）；
- **自定义标签** 输入框（逗号 / 顿号 / 分号 / 换行分隔），效果里的「范围界定」会出现「标签：剑」这一档。

这两块详情栏用的本来就是 `CardSpec`，所以直接绑同一套属性，不用另存一份。

## 二、生成端：诅咒以前真的不写标签

普通卡 / 先古卡 / 状态卡都走 `CardSource`（早就会写 `CanonicalTags`），
只有**诅咒**走 `CurseSource` —— 那里漏了这段，所以诅咒页就算能勾也生成不出标签。

这版补上：

```csharp
// 诅咒类里
protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Strike };
```

## 三、验证

`--uicheck` 新增 6 条断言：

| 断言 | 结果 |
|---|---|
| 诅咒卡也会写 CanonicalTags（以前只有另外三种写） | 通过 |
| 诅咒上的自定义标签进「范围界定」下拉、能筛到这张诅咒 | 通过 |
| 诅咒页有「本体卡标签」勾选框，且 Strike 是勾上的 | 通过 |
| 诅咒页有「自定义标签」输入框，内容就是它的标签 | 通过 |
| 先古卡详情也有标签勾选框（Shoot 勾上） | 通过 |
| 先古卡详情的「自定义标签」框绑同一份数据 | 通过 |

```text
V0.3.175 开发版 --uicheck：5159 PASS / 0 FAIL
```

另外真生成了一份「标签诅咒 + 标签先古 + 按『咒』标签消耗」的工程并 `dotnet build`：**0 错误**

```csharp
// 生成的诅咒类
protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Strike };

// 生成的效果（只对带「咒」标签的牌）
... .Cards.Where(c => c.Id == ModelDb.Card<SevenProbeCurseTag>().Id) ...
```

## 四、注意

- 三种特殊卡的「范围界定」筛选口径和其它卡一致：只列**你自己**的牌。
- 老存档一个字都不变（没勾标签就不写 `CanonicalTags`，下拉也不会多出「标签：」）。
- 先古卡 / 状态卡本来就走 `CardSource`，这版只是把界面补上；诅咒是「界面 + 生成」都补。

## 版本

```text
V0.3.175
```
