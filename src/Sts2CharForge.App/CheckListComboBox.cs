using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sts2CharForge.Core.Effects;

namespace Sts2CharForge.App;

/// <summary>
/// V0.3.241：可勾选的多选下拉菜单。
///
/// 用 Button + ContextMenu（MenuItem.IsCheckable + StaysOpenOnClick）实现：
///   · 再点一次取消勾选；
///   · IsExclusive 的选项（全部牌堆 / 不限 / 不限关键词）与其它选项互斥；
///   · 一个都没勾时自动回到 IsExclusive 选项；
///   · SelectedValue 是换行分隔的 Id 串（和 ConditionSpec 的 Pile / Scope / Keyword 持久化一致）。
/// 不用 WPF ComboBox 多选：SelectedValue 单值 / 下拉项点击就关，做不出“勾完立刻继续勾下一个”的菜单。
/// </summary>
public sealed class CheckListComboBox : Button
{
    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable), typeof(CheckListComboBox),
            new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty SelectedValueProperty =
        DependencyProperty.Register(nameof(SelectedValue), typeof(string), typeof(CheckListComboBox),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedValueChanged));

    public static readonly DependencyProperty ExclusiveValueProperty =
        DependencyProperty.Register(nameof(ExclusiveValue), typeof(string), typeof(CheckListComboBox),
            new PropertyMetadata(null));

    /// <summary>V0.3.248：可选的值分隔符（默认换行）。「打出指定牌」的选牌来源用逗号，
    /// 这样整段值留在 // CET 标记行的同一行里。</summary>
    public static readonly DependencyProperty SeparatorProperty =
        DependencyProperty.Register(nameof(Separator), typeof(string), typeof(CheckListComboBox),
            new PropertyMetadata("\n", OnSeparatorChanged));

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public string SelectedValue
    {
        get => (string)(GetValue(SelectedValueProperty) ?? "");
        set => SetValue(SelectedValueProperty, value ?? "");
    }

    public string? ExclusiveValue
    {
        get => (string?)GetValue(ExclusiveValueProperty);
        set => SetValue(ExclusiveValueProperty, value);
    }

    public string Separator
    {
        get => (string)(GetValue(SeparatorProperty) ?? "\n");
        set => SetValue(SeparatorProperty, string.IsNullOrEmpty(value) ? "\n" : value);
    }

    public event EventHandler? SelectionChanged;

    private readonly TextBlock _summary = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    private readonly TextBlock _arrow = new()
    {
        Text = "▾",
        Margin = new Thickness(6, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0.65,
    };
    private readonly ContextMenu _menu = new();

    public CheckListComboBox()
    {
        Padding = new Thickness(5, 2, 5, 2);
        MinHeight = 24;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "UiFieldBg");
        SetResourceReference(ForegroundProperty, "UiFieldFg");
        SetResourceReference(BorderBrushProperty, "UiBorder");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(_summary);
        Grid.SetColumn(_arrow, 1);
        grid.Children.Add(_arrow);
        Content = grid;

        _menu.PlacementTarget = this;
        _menu.Placement = PlacementMode.Bottom;
        _menu.SetResourceReference(Control.BackgroundProperty, "UiFieldBg");
        _menu.SetResourceReference(Control.ForegroundProperty, "UiFieldFg");
        Click += (_, _) => OpenMenu();
        UpdateSummary();
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (CheckListComboBox)d;
        c.UpdateSummary();
        c.RefreshOpenMenuChecks();
    }

    private static void OnSelectedValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (CheckListComboBox)d;
        c.UpdateSummary();
        c.RefreshOpenMenuChecks();
    }

    private static void OnSeparatorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var c = (CheckListComboBox)d;
        c.UpdateSummary();
        c.RefreshOpenMenuChecks();
    }

    private char SeparatorChar => Separator[0];

    private List<MultiSelectOption> OptionList => (ItemsSource ?? Array.Empty<object>()).OfType<MultiSelectOption>().ToList();

    /// <summary>自检/调试用：目前勾选的 Id（不含空串的“不限”）。</summary>
    public IReadOnlyList<string> CheckedIds => ParseSelection(SelectedValue).ToList();
    public string DisplayText => _summary.Text;

    /// <summary>自检也可调用的勾选切换（和点菜单项走同一条路径）。</summary>
    public void ToggleId(string id)
    {
        var o = OptionList.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
        if (o is not null) Toggle(o);
    }

    private List<string> ParseSelection(string? value)
    {
        var ids = (value ?? "").Split(SeparatorChar).Select(x => x.Trim())
            .Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var opts = OptionList;
        // 互斥项和别的项同时存在（手改 JSON）：互斥项优先。
        var ex = opts.FirstOrDefault(o => o.IsExclusive && ids.Contains(o.Id, StringComparer.Ordinal));
        if (ex is not null) return new List<string> { ex.Id };
        if (ids.Count == 0)
        {
            var fallback = opts.FirstOrDefault(o => o.IsExclusive);
            if (fallback is not null) ids.Add(fallback.Id);
        }
        return ids;
    }

    private bool IsChecked(string id) => ParseSelection(SelectedValue).Contains(id, StringComparer.Ordinal);

    private void OpenMenu()
    {
        var opts = OptionList;
        _menu.Items.Clear();
        foreach (var o in opts)
        {
            var item = new MenuItem
            {
                Header = o.Display,
                IsCheckable = true,
                IsChecked = IsChecked(o.Id),
                StaysOpenOnClick = true,
                Tag = o.Id,
            };
            item.SetResourceReference(Control.ForegroundProperty, "UiFieldFg");
            item.Click += (_, _) => Toggle(o);
            _menu.Items.Add(item);
        }
        if (_menu.Items.Count == 0) return;
        _menu.IsOpen = true;
    }

    private void Toggle(MultiSelectOption o)
    {
        var opts = OptionList;
        var selected = ParseSelection(SelectedValue).Where(x => x.Length > 0).ToList();
        if (o.IsExclusive)
        {
            selected = new List<string> { o.Id };
        }
        else
        {
            var ex = opts.FirstOrDefault(x => x.IsExclusive);
            if (ex is not null) selected.Remove(ex.Id);
            if (!selected.Remove(o.Id)) selected.Add(o.Id);
            if (selected.Count == 0 && ex is not null) selected.Add(ex.Id);
        }
        // 不限 / 不限关键词的 Id 是空串；只选它时 SelectedValue 也要写空串。
        string next = selected.Count == 1 && selected[0].Length == 0
            ? ""
            : string.Join(Separator, selected.Distinct(StringComparer.Ordinal));
        if (next == SelectedValue) { RefreshOpenMenuChecks(); return; }
        SelectedValue = next;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshOpenMenuChecks()
    {
        if (!_menu.IsOpen) return;
        foreach (MenuItem item in _menu.Items)
            if (item.Tag is string id) item.IsChecked = IsChecked(id);
    }

    private void UpdateSummary()
    {
        var opts = OptionList;
        var ids = ParseSelection(SelectedValue);
        var selectedOpts = ids.Select(id => opts.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.Ordinal)))
            .Where(o => o is not null).Cast<MultiSelectOption>().ToList();
        _summary.Text = selectedOpts.Count == 0
            ? "请选择…"
            : string.Join("、", selectedOpts.Select(o => o.Display));
        ToolTip = selectedOpts.Count <= 1 ? null : string.Join("\n", selectedOpts.Select(o => "☑ " + o.Display));
    }
}
