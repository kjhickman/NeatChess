using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ChessLite.Uci;

/// <summary>
/// The option table of one engine: a row for each option <see cref="Shown"/> lists, with the option's name, a control for its value,
/// and, when its owner asks, a control beside it. A change the user makes goes to the table's setter. A change the table makes while
/// it shows values goes nowhere.
/// </summary>
sealed class OptionTable : Grid
{
    public const double LabelWidth = 104;
    public const double Gap = 12;

    static readonly string[] LeadingOptions =
    [
        "Threads", "Hash", UciOptionNames.MultiPv, "Move Overhead",
        "SyzygyPath", "SyzygyProbeDepth", "Syzygy50MoveRule", "SyzygyProbeLimit", "EvalFile",
        "UCI_LimitStrength", "UCI_Elo", "UCI_ShowWDL",
    ];

    readonly EngineEntry _entry;
    readonly Func<UciOption, string> _valueOf;
    readonly Action<UciOption, string> _set;
    readonly List<Action> _rows = [];
    bool _showing;

    /// <param name="entry">The engine whose options the table lists.</param>
    /// <param name="valueOf">The value an option shows.</param>
    /// <param name="set">Sets an option to the text the user gave its control.</param>
    /// <param name="beside">Builds the control at the end of an option's row, or null for none.</param>
    public OptionTable(
        EngineEntry entry,
        Func<UciOption, string> valueOf,
        Action<UciOption, string> set,
        Func<UciOption, Control?>? beside = null)
    {
        _entry = entry;
        _valueOf = valueOf;
        _set = set;
        ColumnDefinitions = [new ColumnDefinition { Width = GridLength.Auto, MinWidth = LabelWidth }, new ColumnDefinition(GridLength.Star)];
        if (beside is not null)
        {
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        ColumnSpacing = Gap;
        RowSpacing = 8;
        Margin = new Thickness(0, 0, 16, 0);
        foreach (var option in Shown(entry))
        {
            if (OptionEditor(option) is not { } row)
            {
                continue;
            }

            var (control, show) = row;
            AutomationProperties.SetName(control, $"Option {option.Name}");
            var label = new TextBlock { Text = option.Name, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };
            Place(label, 0);
            Place(control, 1);
            if (beside?.Invoke(option) is { } extra)
            {
                Place(extra, 2);
            }

            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _rows.Add(show);
        }

        Show();
    }

    public bool HasRows => _rows.Count > 0;

    /// <summary>
    /// The options a table shows: all but the engine's Ponder and UCI_Chess960 options, which each game sets. The common options
    /// come first in one order for every engine, then the rest in the order the engine declared them.
    /// </summary>
    public static IEnumerable<UciOption> Shown(EngineEntry entry) =>
        entry.Options.Where(option => !option.Matches(UciOptionNames.Ponder) && !option.Matches(UciOptionNames.Chess960)).OrderBy(Order);

    /// <summary>Whether this table was built for <paramref name="entry"/>'s engine and options, so <see cref="Show"/> can refresh it.</summary>
    public bool Shows(EngineEntry entry) => entry.Id == _entry.Id && ReferenceEquals(entry.Options, _entry.Options);

    /// <summary>Shows every row's value, without setting any.</summary>
    public void Show()
    {
        _showing = true;
        foreach (var show in _rows)
        {
            show();
        }

        _showing = false;
    }

    static int Order(UciOption option) => Array.FindIndex(LeadingOptions, option.Matches) is var at and >= 0 ? at : LeadingOptions.Length;

    void Place(Control control, int column)
    {
        SetRow(control, RowDefinitions.Count);
        SetColumn(control, column);
        Children.Add(control);
    }

    (Control Control, Action Show)? OptionEditor(UciOption option)
    {
        switch (option)
        {
            case UciOption.Check check:
            {
                var box = new CheckBox();
                box.IsCheckedChanged += (_, _) => Set(check, box.IsChecked == true ? "true" : "false");
                return (box, () => box.IsChecked = _valueOf(check) == "true");
            }

            case UciOption.Spin spin:
            {
                var number = new NumericUpDown
                {
                    Minimum = spin.Min,
                    Maximum = spin.Max,
                    Increment = 1,
                    FormatString = "0",
                    ParsingNumberStyle = NumberStyles.Integer,
                    MinWidth = 150,
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                number.ValueChanged += (_, e) => Set(spin, e.NewValue is { } value ? decimal.Truncate(value).ToString(CultureInfo.InvariantCulture) : "");
                return (number, () => number.Value = decimal.TryParse(_valueOf(spin), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null);
            }

            case UciOption.Combo combo:
            {
                var choices = new ComboBox { ItemsSource = combo.Choices, MinWidth = 150 };
                choices.SelectionChanged += (_, _) => Set(combo, choices.SelectedItem as string ?? "");
                return (choices, () => choices.SelectedItem = _valueOf(combo));
            }

            case UciOption.Text text:
            {
                var box = new TextBox();
                Form.OnCommit(box, () => Set(text, box.Text ?? ""));
                return (box, () => Form.ShowText(box, _valueOf(text)));
            }

            default:
                return null;
        }
    }

    void Set(UciOption option, string value)
    {
        if (!_showing)
        {
            _set(option, value);
        }
    }
}
