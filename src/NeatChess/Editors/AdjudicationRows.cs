using Avalonia.Controls;

/// <summary>
/// The adjudication editor's rows: the draw rule, the resign rule, both-agree, the move limit, and the tablebase folder with
/// Browse…, then its problem. Each rule's values are enabled only while it is on.
/// </summary>
static class AdjudicationRows
{
    const string DrawRuleLabel = "Draw from move";
    const string BothAgreeLabel = "Both engines must agree";
    const string MoveLimitLabel = "Move limit";
    const string RuleMovesUnit = "moves";
    const string CentipawnsUnit = "cp";

    /// <param name="files">Answers the tablebase folder's Browse… button.</param>
    public static FormRows For(AdjudicationEditor editor, IFileDialogs files, double above)
    {
        var bind = new DraftBinder<AdjudicationDraft>(editor);
        var label = Form.Label("Adjudication", above);

        var draws = bind.Check(Form.Check(DrawRuleLabel, "Draw adjudication"), draft => draft.Draws, (draft, on) => draft with { Draws = on });
        var drawFrom = bind.Number(
            Form.Number(DrawRuleLabel, 0, 999, 1, 64),
            draft => draft.Draw.FromMove,
            (draft, value) => draft with { Draw = draft.Draw with { FromMove = (int)value } });
        var drawMoves = bind.Number(
            Form.Number("Draw moves", 1, 999, 1, 64),
            draft => draft.Draw.MoveCount,
            (draft, value) => draft with { Draw = draft.Draw with { MoveCount = (int)value } });
        var drawCentipawns = bind.Number(
            Form.Number("Draw centipawns", 0, 9999, 5, 72),
            draft => draft.Draw.Centipawns,
            (draft, value) => draft with { Draw = draft.Draw with { Centipawns = (int)value } });
        var drawRow = Form.Row(
            Form.Group(draws, drawFrom),
            Form.Group(Form.Unit("for"), drawMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit("within"), drawCentipawns, Form.Unit(CentipawnsUnit)));
        drawRow.Margin = label.Margin;

        var resigns = bind.Check(Form.Check("Resign for", "Resign adjudication"), draft => draft.Resigns, (draft, on) => draft with { Resigns = on });
        var resignMoves = bind.Number(
            Form.Number("Resign moves", 1, 999, 1, 64),
            draft => draft.Resign.MoveCount,
            (draft, value) => draft with { Resign = draft.Resign with { MoveCount = (int)value } });
        var resignCentipawns = bind.Number(
            Form.Number("Resign centipawns", 0, 99_999, 50, 80),
            draft => draft.Resign.Centipawns,
            (draft, value) => draft with { Resign = draft.Resign with { Centipawns = (int)value } });
        var resignRow = Form.Below(Form.Row(
            Form.Group(resigns, resignMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit("behind by"), resignCentipawns, Form.Unit(CentipawnsUnit))));

        var bothAgree = Form.Below(bind.Check(
            Form.Check(BothAgreeLabel, BothAgreeLabel),
            draft => draft.Resign.BothAgree,
            (draft, on) => draft with { Resign = draft.Resign with { BothAgree = on } }));

        var limits = bind.Check(Form.Check(MoveLimitLabel, MoveLimitLabel), draft => draft.Limits, (draft, on) => draft with { Limits = on });
        var moveLimit = bind.Number(Form.Number("Move limit moves", 1, 9999, 10, 72), draft => draft.MoveLimit, (draft, value) => draft with { MoveLimit = (int)value });
        var limitRow = Form.Below(Form.Group(limits, moveLimit, Form.Unit(RuleMovesUnit)));

        var tablebasePath = bind.Text(
            Form.TextField("Tablebase folder", Form.TextWidth),
            draft => draft.TablebasePath,
            (draft, path) => draft with { TablebasePath = path },
            editor.ReadFolder);
        var browse = Form.Browse("Browse for a tablebase folder", files.OpenFolder, path =>
        {
            editor.Edit(editor.Draft with { TablebasePath = path });
            editor.ReadFolder();
        });
        var tablebaseRow = Form.Below(Form.Group(Form.Unit("Tablebases"), tablebasePath, browse));

        var problem = Form.Problem("AdjudicationProblem");

        EnabledWhile(draft => draft.Draws, drawFrom, drawMoves, drawCentipawns);
        EnabledWhile(draft => draft.Resigns, resignMoves, resignCentipawns, bothAgree);
        EnabledWhile(draft => draft.Limits, moveLimit);
        bind.Show(_ => Form.ShowProblem(problem, editor.Problem));
        bind.Follow();
        return FormRows.Of(new(label, drawRow), new(null, resignRow), new(null, bothAgree), new(null, limitRow), new(null, tablebaseRow), new(null, problem));

        void EnabledWhile(Func<AdjudicationDraft, bool> on, params Control[] fields) => bind.Show(draft =>
        {
            foreach (var field in fields)
            {
                field.IsEnabled = on(draft);
            }
        });
    }
}
