using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Analysis Settings dialog, opened modally by the Analysis Settings… command: a picker for the engine, a picker for the
/// number of lines, a hint while no engine is saved, then Cancel and Save. Save closes with the <see cref="AnalysisChoice"/> from
/// <see cref="AnalysisSetup.Save"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class AnalysisWindow : Window
{
    public AnalysisWindow(AnalysisSetup setup)
    {
        Title = "Analysis Settings";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var bind = new DraftBinder<AnalysisDraft>(setup);
        var engineLabel = Form.Label(AnalysisSetup.EngineLabel, above: 0);
        var engine = bind.Pick<EngineEntry?>(
            Form.Picker(AnalysisSetup.EngineLabel, engineLabel),
            () => [.. setup.Engines],
            offered => offered?.Name ?? "",
            draft => draft.Engine,
            (draft, picked) => draft with { Engine = picked });
        var linesLabel = Form.Label(AnalysisSetup.LinesLabel, Form.SideGap);
        var lines = bind.Pick(
            Form.Picker(AnalysisSetup.LinesLabel, linesLabel),
            () => AnalysisSetup.LineChoices,
            count => $"{count}",
            draft => draft.Lines,
            (draft, count) => draft with { Lines = count });

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
        };

        var save = Form.Action("Save", NeatTheme.Primary);
        save.IsDefault = true;
        save.Click += (_, _) =>
        {
            if (setup.Save() is { } choice)
            {
                Close(choice);
            }
        };
        var cancel = Form.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, save]);

        bind.Show(_ => save.IsEnabled = setup.CanSave);
        bind.Follow();

        var form = FormRows.Of(new(engineLabel, engine), new(linesLabel, lines)).Grid();
        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([form, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => save.Focus();
    }
}
