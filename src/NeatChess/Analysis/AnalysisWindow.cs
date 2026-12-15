using Avalonia.Controls;

/// <summary>
/// The Analysis Settings dialog, opened modally by the Analysis Settings… command: a picker for the engine, a picker for the
/// number of lines, a hint while no engine is saved, then Cancel and Save. Save closes with the <see cref="AnalysisChoice"/> from
/// <see cref="AnalysisSetup.Save"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class AnalysisWindow : Window
{
    public AnalysisWindow(AnalysisSetup setup)
    {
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

        var hint = Form.Note("Hint", setup.Hint);
        var save = Dialog.Default(this, "Save", setup.Save);

        bind.Show(_ => save.IsEnabled = setup.CanSave);
        bind.Follow();

        var form = FormRows.Of(new(engineLabel, engine), new(linesLabel, lines)).Grid();
        Dialog.Small(this, "Analysis Settings", [form, hint], Dialog.Cancel(this, null), save);
        Opened += (_, _) => save.Focus();
    }
}
