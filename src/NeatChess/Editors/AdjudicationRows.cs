using Avalonia.Controls;

/// <summary>
/// The adjudication editor's rows: the draw rule, the resign rule, both-agree, the move limit, and the tablebase folder with
/// Browse…, then its problem. Each rule's values are enabled only while it is on.
/// </summary>
static class AdjudicationRows
{
    public const string AdjudicationLabel = "Adjudication";
    public const string DrawRuleLabel = "Draw from move";
    public const string DrawRuleName = "Draw adjudication";
    public const string DrawMovesName = "Draw moves";
    public const string DrawCentipawnsName = "Draw centipawns";
    public const string ResignRuleLabel = "Resign for";
    public const string ResignRuleName = "Resign adjudication";
    public const string ResignMovesName = "Resign moves";
    public const string ResignCentipawnsName = "Resign centipawns";
    public const string BothAgreeLabel = "Both engines must agree";
    public const string MoveLimitLabel = "Move limit";
    public const string MoveLimitMovesName = "Move limit moves";
    public const string ForUnit = "for";
    public const string WithinUnit = "within";
    public const string BehindByUnit = "behind by";
    public const string RuleMovesUnit = "moves";
    public const string CentipawnsUnit = "cp";
    public const string TablebaseFolderLabel = "Tablebases";
    public const string TablebaseFolderName = "Tablebase folder";
    public const string BrowseTablebaseLabel = "Browse for a tablebase folder";

    /// <param name="files">Answers the tablebase folder's Browse… button.</param>
    public static FormRows For(AdjudicationEditor editor, IFileDialogs files, double above)
    {
        var bind = new DraftBinder<AdjudicationDraft>(editor);
        var label = Form.Label(AdjudicationLabel, above);

        var draws = bind.Check(Form.Check(DrawRuleLabel, DrawRuleName), draft => draft.Draws, (draft, on) => draft with { Draws = on });
        var drawFrom = bind.Number(
            Form.Number(DrawRuleLabel, 0, 999, 1, 64),
            draft => draft.Draw.FromMove,
            (draft, value) => draft with { Draw = draft.Draw with { FromMove = (int)value } });
        var drawMoves = bind.Number(
            Form.Number(DrawMovesName, 1, 999, 1, 64),
            draft => draft.Draw.MoveCount,
            (draft, value) => draft with { Draw = draft.Draw with { MoveCount = (int)value } });
        var drawCentipawns = bind.Number(
            Form.Number(DrawCentipawnsName, 0, 9999, 5, 72),
            draft => draft.Draw.Centipawns,
            (draft, value) => draft with { Draw = draft.Draw with { Centipawns = (int)value } });
        var drawRow = Form.Row(
            Form.Group(draws, drawFrom),
            Form.Group(Form.Unit(ForUnit), drawMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit(WithinUnit), drawCentipawns, Form.Unit(CentipawnsUnit)));
        drawRow.Margin = label.Margin;

        var resigns = bind.Check(Form.Check(ResignRuleLabel, ResignRuleName), draft => draft.Resigns, (draft, on) => draft with { Resigns = on });
        var resignMoves = bind.Number(
            Form.Number(ResignMovesName, 1, 999, 1, 64),
            draft => draft.Resign.MoveCount,
            (draft, value) => draft with { Resign = draft.Resign with { MoveCount = (int)value } });
        var resignCentipawns = bind.Number(
            Form.Number(ResignCentipawnsName, 0, 99_999, 50, 80),
            draft => draft.Resign.Centipawns,
            (draft, value) => draft with { Resign = draft.Resign with { Centipawns = (int)value } });
        var resignRow = Form.Below(Form.Row(
            Form.Group(resigns, resignMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit(BehindByUnit), resignCentipawns, Form.Unit(CentipawnsUnit))));

        var bothAgree = Form.Below(bind.Check(
            Form.Check(BothAgreeLabel, BothAgreeLabel),
            draft => draft.Resign.BothAgree,
            (draft, on) => draft with { Resign = draft.Resign with { BothAgree = on } }));

        var limits = bind.Check(Form.Check(MoveLimitLabel, MoveLimitLabel), draft => draft.Limits, (draft, on) => draft with { Limits = on });
        var moveLimit = bind.Number(Form.Number(MoveLimitMovesName, 1, 9999, 10, 72), draft => draft.MoveLimit, (draft, value) => draft with { MoveLimit = (int)value });
        var limitRow = Form.Below(Form.Group(limits, moveLimit, Form.Unit(RuleMovesUnit)));

        var tablebasePath = bind.Text(
            Form.TextField(TablebaseFolderName, Form.TextWidth),
            draft => draft.TablebasePath,
            (draft, path) => draft with { TablebasePath = path },
            editor.ReadFolder);
        var browse = Form.Browse(BrowseTablebaseLabel, files.OpenFolder, path =>
        {
            editor.Edit(editor.Draft with { TablebasePath = path });
            editor.ReadFolder();
        });
        var tablebaseRow = Form.Below(Form.Group(Form.Unit(TablebaseFolderLabel), tablebasePath, browse));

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
