using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

static partial class EditorRows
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

    /// <summary>
    /// The adjudication editor's rows: the draw rule, the resign rule, both-agree, the move limit, and the tablebase folder with
    /// Browse…, then its problem.
    /// </summary>
    public static FormRows Adjudication(AdjudicationEditor editor, double above)
    {
        var label = Form.Label(AdjudicationLabel, above);

        var draws = Form.Check(DrawRuleLabel, DrawRuleName);
        var drawFrom = Form.Number(DrawRuleLabel, minimum: 0, maximum: 999, step: 1, width: 64);
        var drawMoves = Form.Number(DrawMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var drawCentipawns = Form.Number(DrawCentipawnsName, minimum: 0, maximum: 9999, step: 5, width: 72);
        var drawRow = Form.Row(
            Form.Group(draws, drawFrom),
            Form.Group(Form.Unit(ForUnit), drawMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit(WithinUnit), drawCentipawns, Form.Unit(CentipawnsUnit)));
        drawRow.Margin = label.Margin;

        var resigns = Form.Check(ResignRuleLabel, ResignRuleName);
        var resignMoves = Form.Number(ResignMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var resignCentipawns = Form.Number(ResignCentipawnsName, minimum: 0, maximum: 99_999, step: 50, width: 80);
        var resignRow = Form.Row(
            Form.Group(resigns, resignMoves, Form.Unit(RuleMovesUnit)),
            Form.Group(Form.Unit(BehindByUnit), resignCentipawns, Form.Unit(CentipawnsUnit)));
        resignRow.Margin = new Thickness(0, 6, 0, 0);

        var bothAgree = Form.Check(BothAgreeLabel, BothAgreeLabel);
        bothAgree.Margin = new Thickness(0, 6, 0, 0);

        var limits = Form.Check(MoveLimitLabel, MoveLimitLabel);
        var moveLimit = Form.Number(MoveLimitMovesName, minimum: 1, maximum: 9999, step: 10, width: 72);
        var limitRow = Form.Group(limits, moveLimit, Form.Unit(RuleMovesUnit));
        limitRow.Margin = new Thickness(0, 6, 0, 0);

        var tablebasePath = new TextBox { Width = Form.TextWidth };
        AutomationProperties.SetName(tablebasePath, TablebaseFolderName);
        var browse = Form.Browse(Form.PathKind.Folder, path =>
        {
            editor.Edit(editor.Draft with { TablebasePath = path });
            editor.ReadFolder();
        });
        AutomationProperties.SetName(browse, BrowseTablebaseLabel);
        var tablebaseRow = Form.Group(Form.Unit(TablebaseFolderLabel), tablebasePath, browse);
        tablebaseRow.Margin = new Thickness(0, 6, 0, 0);

        var problem = Form.Problem("AdjudicationProblem");

        var showing = false;
        draws.IsCheckedChanged += (_, _) => Edit(draft => draft with { Draws = draws.IsChecked == true });
        Bind(drawFrom, (draft, value) => draft with { Draw = draft.Draw with { FromMove = value } });
        Bind(drawMoves, (draft, value) => draft with { Draw = draft.Draw with { MoveCount = value } });
        Bind(drawCentipawns, (draft, value) => draft with { Draw = draft.Draw with { Centipawns = value } });
        resigns.IsCheckedChanged += (_, _) => Edit(draft => draft with { Resigns = resigns.IsChecked == true });
        Bind(resignMoves, (draft, value) => draft with { Resign = draft.Resign with { MoveCount = value } });
        Bind(resignCentipawns, (draft, value) => draft with { Resign = draft.Resign with { Centipawns = value } });
        bothAgree.IsCheckedChanged += (_, _) => Edit(draft => draft with { Resign = draft.Resign with { BothAgree = bothAgree.IsChecked == true } });
        limits.IsCheckedChanged += (_, _) => Edit(draft => draft with { Limits = limits.IsChecked == true });
        Bind(moveLimit, (draft, value) => draft with { MoveLimit = value });
        tablebasePath.TextChanged += (_, _) => Edit(draft => draft with { TablebasePath = tablebasePath.Text ?? "" });
        ReadOnLeaveOrEnter(tablebasePath, () =>
        {
            if (!showing)
            {
                editor.ReadFolder();
            }
        });

        void Bind(NumericUpDown field, Func<AdjudicationDraft, int, AdjudicationDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, (int)value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<AdjudicationDraft, AdjudicationDraft> change)
        {
            if (!showing)
            {
                editor.Edit(change(editor.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = editor.Draft;
            draws.IsChecked = draft.Draws;
            drawFrom.Value = draft.Draw.FromMove;
            drawMoves.Value = draft.Draw.MoveCount;
            drawCentipawns.Value = draft.Draw.Centipawns;
            resigns.IsChecked = draft.Resigns;
            resignMoves.Value = draft.Resign.MoveCount;
            resignCentipawns.Value = draft.Resign.Centipawns;
            bothAgree.IsChecked = draft.Resign.BothAgree;
            limits.IsChecked = draft.Limits;
            moveLimit.Value = draft.MoveLimit;
            foreach (var field in (Control[])[drawFrom, drawMoves, drawCentipawns])
            {
                field.IsEnabled = draft.Draws;
            }

            foreach (var field in (Control[])[resignMoves, resignCentipawns, bothAgree])
            {
                field.IsEnabled = draft.Resigns;
            }

            moveLimit.IsEnabled = draft.Limits;
            Form.ShowText(tablebasePath, draft.TablebasePath);
            Form.ShowProblem(problem, editor.Problem);
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return FormRows.Of(new(label, drawRow), new(null, resignRow), new(null, bothAgree), new(null, limitRow), new(null, tablebaseRow), new(null, problem));
    }
}
