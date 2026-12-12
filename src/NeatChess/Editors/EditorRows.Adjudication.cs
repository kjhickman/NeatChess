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
    public static (Control? Label, Control Field)[] Adjudication(AdjudicationEditor editor, double above)
    {
        var label = Label(AdjudicationLabel, above);

        var draws = Check(DrawRuleLabel, DrawRuleName);
        var drawFrom = Number(DrawRuleLabel, minimum: 0, maximum: 999, step: 1, width: 64);
        var drawMoves = Number(DrawMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var drawCentipawns = Number(DrawCentipawnsName, minimum: 0, maximum: 9999, step: 5, width: 72);
        var drawRow = Row(
            Group(draws, drawFrom),
            Group(Unit(ForUnit), drawMoves, Unit(RuleMovesUnit)),
            Group(Unit(WithinUnit), drawCentipawns, Unit(CentipawnsUnit)));
        drawRow.Margin = label.Margin;

        var resigns = Check(ResignRuleLabel, ResignRuleName);
        var resignMoves = Number(ResignMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var resignCentipawns = Number(ResignCentipawnsName, minimum: 0, maximum: 99_999, step: 50, width: 80);
        var resignRow = Row(
            Group(resigns, resignMoves, Unit(RuleMovesUnit)),
            Group(Unit(BehindByUnit), resignCentipawns, Unit(CentipawnsUnit)));
        resignRow.Margin = new Thickness(0, 6, 0, 0);

        var bothAgree = Check(BothAgreeLabel, BothAgreeLabel);
        bothAgree.Margin = new Thickness(0, 6, 0, 0);

        var limits = Check(MoveLimitLabel, MoveLimitLabel);
        var moveLimit = Number(MoveLimitMovesName, minimum: 1, maximum: 9999, step: 10, width: 72);
        var limitRow = Group(limits, moveLimit, Unit(RuleMovesUnit));
        limitRow.Margin = new Thickness(0, 6, 0, 0);

        var tablebasePath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(tablebasePath, TablebaseFolderName);
        var browse = Browse(PathKind.Folder, path =>
        {
            editor.Edit(editor.Draft with { TablebasePath = path });
            editor.ReadFolder();
        });
        AutomationProperties.SetName(browse, BrowseTablebaseLabel);
        var tablebaseRow = Group(Unit(TablebaseFolderLabel), tablebasePath, browse);
        tablebaseRow.Margin = new Thickness(0, 6, 0, 0);

        var problem = Problem("AdjudicationProblem");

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
            ShowText(tablebasePath, draft.TablebasePath);
            ShowProblem(problem, editor.Problem);
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return [(label, drawRow), (null, resignRow), (null, bothAgree), (null, limitRow), (null, tablebaseRow), (null, problem)];
    }
}
