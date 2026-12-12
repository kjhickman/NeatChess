using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

static partial class NeatTheme
{
    static Styles ClassStyles() =>
    [
        Style(x => x.OfType<Border>().Class(Canvas), (Border.BackgroundProperty, Dynamic(CanvasBrush))),
        Style(x => x.OfType<Border>().Class(Chrome), (Border.BackgroundProperty, Dynamic(ChromeBrush))),
        Style(
            x => x.OfType<Window>().Class(Translucent).Descendant().OfType<Border>().Class(Chrome),
            (Border.BackgroundProperty, Dynamic(TranslucentChromeBrush))),
        Style(
            x => x.OfType<Border>().Class(Panel),
            [(Border.BackgroundProperty, Dynamic(CanvasBrush)), (Border.ClipToBoundsProperty, true), .. Framed]),
        Style(
            x => x.OfType<Border>().Class(Sidebar),
            [(Border.BackgroundProperty, Dynamic(SidebarBrush)), (Border.PaddingProperty, new Thickness(14)), .. Framed]),
        Style(
            x => x.OfType<Border>().Class(EngineRoster),
            (Border.BackgroundProperty, Dynamic(CardBrush)),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0.5)),
            (Border.CornerRadiusProperty, new CornerRadius(10)),
            (Border.ClipToBoundsProperty, true)),
        Style(
            x => x.OfType<Border>().Class(PageNav),
            (Border.BackgroundProperty, Dynamic(SidebarBrush)),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0, 0, 0.5, 0)),
            (Border.PaddingProperty, new Thickness(10, 14))),
        Style(
            x => x.OfType<Border>().Class(DialogFooter),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0, 0.5, 0, 0)),
            (Border.PaddingProperty, new Thickness(24, 12))),
        Style(
            x => x.OfType<TextBlock>().Class(PageTitle),
            (TextBlock.FontSizeProperty, 20.0),
            (TextBlock.FontWeightProperty, FontWeight.Bold),
            (Layoutable.MarginProperty, new Thickness(24, 18, 24, 16))),
        Style(
            x => x.OfType<Border>().Class(EngineRoster).Descendant().OfType<ListBox>(),
            (TemplatedControl.BackgroundProperty, Brushes.Transparent),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.PaddingProperty, new Thickness(6))),
        Style(
            x => x.OfType<ListBox>().Class(Log),
            (TemplatedControl.BackgroundProperty, Brushes.Transparent),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.PaddingProperty, new Thickness(0, 4, 0, 14)),
            (ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto)),
        Style(
            x => x.OfType<ListBox>().Class(Log).Descendant().OfType<ListBoxItem>(),
            (TemplatedControl.PaddingProperty, new Thickness(12, 1)),
            (Layoutable.MinHeightProperty, 0.0),
            (TemplatedControl.FontFamilyProperty, new FontFamily("Menlo, Consolas, DejaVu Sans Mono, monospace")),
            (TemplatedControl.FontSizeProperty, 12.0)),
        Style(
            x => x.OfType<Border>().Class(Card),
            (Border.BackgroundProperty, Dynamic(CardBrush)),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0.5)),
            (Border.CornerRadiusProperty, new CornerRadius(18))),
        Style(
            x => x.OfType<Border>().Class(Divider),
            (Border.BackgroundProperty, Dynamic(HairlineBrush)),
            (Layoutable.HeightProperty, 0.5),
            (Layoutable.MarginProperty, new Thickness(52, 0, 0, 0))),
        Style(
            x => x.OfType<Border>().Class(WhiteAvatar),
            [(Border.BackgroundProperty, Brushes.White), .. Avatar]),
        Style(
            x => x.OfType<Border>().Class(BlackAvatar),
            [(Border.BackgroundProperty, new ImmutableSolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x30))), .. Avatar]),
        Style(
            x => x.OfType<Border>().Class(Popover),
            (Border.BackgroundProperty, Dynamic(PopoverBrush)),
            (Border.BorderBrushProperty, new ImmutableSolidColorBrush(Color.FromArgb(31, 0, 0, 0))),
            (Border.BorderThicknessProperty, new Thickness(0.5)),
            (Border.CornerRadiusProperty, new CornerRadius(30)),
            (Border.PaddingProperty, new Thickness(20, 22, 20, 18)),
            (Border.BoxShadowProperty, BoxShadows.Parse("0 24 60 0 #59000000"))),
        Style(x => x.OfType<Border>().Class(Scrim), (Border.BackgroundProperty, new ImmutableSolidColorBrush(Color.FromArgb(115, 0, 0, 0)))),
        Style(
            x => x.OfType<Border>().Class(PaletteCard),
            (Border.CornerRadiusProperty, new CornerRadius(14)),
            (Border.PaddingProperty, new Thickness(0)),
            (Border.ClipToBoundsProperty, true)),
        Style(
            x => x.OfType<Border>().Class(PaletteSearch),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0, 0, 0, 1)),
            (Border.PaddingProperty, new Thickness(14, 4, 8, 4))),
        Style(
            x => x.OfType<Border>().Class(PaletteSearch).Descendant().OfType<Viewbox>(),
            (TextElement.ForegroundProperty, Dynamic(SecondaryText)),
            (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center)),
        Style(
            x => x.OfType<Border>().Class(PaletteSearch).Descendant().OfType<TextBox>(),
            (TemplatedControl.BackgroundProperty, Brushes.Transparent),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.FontSizeProperty, 14.0),
            (TemplatedControl.PaddingProperty, new Thickness(6, 8))),
        Style(
            x => Selectors.Or(
                x.OfType<Border>().Class(PaletteSearch).Descendant().OfType<TextBox>().Class(":pointerover").Template().OfType<Border>().Name("PART_BorderElement"),
                x.OfType<Border>().Class(PaletteSearch).Descendant().OfType<TextBox>().Class(":focus").Template().OfType<Border>().Name("PART_BorderElement")),
            (Border.BackgroundProperty, Brushes.Transparent),
            (Border.BorderThicknessProperty, new Thickness(0))),
        Style(
            x => x.OfType<Border>().Class(PaletteCard).Descendant().OfType<ListBox>(),
            (TemplatedControl.BackgroundProperty, Brushes.Transparent),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.PaddingProperty, new Thickness(0))),
        Style(
            x => x.OfType<Border>().Class(PaletteCard).Descendant().OfType<ListBoxItem>(),
            (TemplatedControl.PaddingProperty, new Thickness(8, 7)),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
            (TemplatedControl.FontSizeProperty, 13.5),
            (Layoutable.MinHeightProperty, 0.0),
            (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)),
        Style(
            x => Selectors.Or(
                x.OfType<Border>().Class(PaletteCard).Descendant().OfType<ListBoxItem>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                x.OfType<Border>().Class(PaletteCard).Descendant().OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")),
            (ContentPresenter.BackgroundProperty, Dynamic(HairlineBrush)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(
            x => x.OfType<Border>().Class(PaletteCard).Descendant().OfType<ListBoxItem>().Template().OfType<Rectangle>().Name("SelectionIndicator"),
            (Visual.IsVisibleProperty, false)),
        Style(
            x => x.OfType<Border>().Class(Keycap),
            (Border.BackgroundProperty, Dynamic(HairlineBrush)),
            (Border.CornerRadiusProperty, new CornerRadius(4)),
            (Border.PaddingProperty, new Thickness(5, 1)),
            (Layoutable.MinWidthProperty, 18.0),
            (TextElement.FontSizeProperty, 10.5),
            (TextElement.FontWeightProperty, FontWeight.SemiBold),
            (TextElement.ForegroundProperty, Dynamic(SecondaryText))),
        Style(x => x.OfType<Border>().Class(Keycap).Child().OfType<TextBlock>(), (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Center)),
        Style(
            x => x.OfType<Border>().Class(Toast),
            (Border.BackgroundProperty, new ImmutableSolidColorBrush(Color.FromArgb(230, 30, 30, 34))),
            (Border.CornerRadiusProperty, new CornerRadius(20)),
            (Border.PaddingProperty, new Thickness(16, 10)),
            (Border.BoxShadowProperty, BoxShadows.Parse("0 10 30 0 #4D000000")),
            (TextElement.ForegroundProperty, Brushes.White),
            (TextElement.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<Border>().Class(Tinted),
            (Border.BackgroundProperty, Dynamic(AccentTint)),
            (Border.BorderBrushProperty, Dynamic(AccentRing)),
            (Border.BorderThicknessProperty, new Thickness(0.5)),
            (Border.CornerRadiusProperty, new CornerRadius(18)),
            (Border.PaddingProperty, new Thickness(12, 6, 6, 6))),
        Style(
            x => x.OfType<Border>().Class(Tinted).Class(Problem),
            (Border.BackgroundProperty, Dynamic(ProblemTint)),
            (Border.BorderBrushProperty, Dynamic(ProblemRing)),
            (Border.PaddingProperty, new Thickness(12, 9))),
        Style(
            x => x.OfType<Border>().Class(Segmented),
            (Border.BackgroundProperty, Dynamic(CardBrush)),
            (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
            (Border.BorderThicknessProperty, new Thickness(0.5)),
            (Border.CornerRadiusProperty, new CornerRadius(19)),
            (Border.PaddingProperty, new Thickness(3))),
        Style(x => x.OfType<MenuFlyoutPresenter>().Descendant().OfType<Separator>(), (Layoutable.MarginProperty, new Thickness(10, 1))),
        Style(
            x => x.OfType<Button>().Class(Tool),
            [(Layoutable.WidthProperty, 38.0), .. IconOnly]),
        Style(
            x => x.OfType<Button>().Class(Nav),
            [(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch), .. IconOnly]),
        Style(x => x.OfType<Button>().Class(Tool).Class(":disabled"), (Visual.OpacityProperty, 0.3)),
        Style(x => x.OfType<Button>().Class(Nav).Class(":disabled"), (Visual.OpacityProperty, 0.3)),
        Style(
            x => x.OfType<Button>().Class(Tool).Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Brushes.Transparent),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(
            x => x.OfType<Button>().Class(Nav).Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Brushes.Transparent),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(
            x => x.OfType<Button>().Class(Primary),
            (TemplatedControl.BackgroundProperty, Dynamic(AccentBrush)),
            (TemplatedControl.ForegroundProperty, Brushes.White),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(14)),
            (TemplatedControl.PaddingProperty, new Thickness(10, 5)),
            (TemplatedControl.FontSizeProperty, 12.5),
            (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<Button>().Class(Primary).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(AccentBrush)),
            (ContentPresenter.ForegroundProperty, Brushes.White)),
        Style(
            x => x.OfType<Button>().Class(Primary).Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(AccentBrush)),
            (ContentPresenter.ForegroundProperty, Brushes.White),
            (Visual.OpacityProperty, 0.85)),
        Style(
            x => x.OfType<Button>().Class(Primary).Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(AccentBrush)),
            (ContentPresenter.ForegroundProperty, Brushes.White),
            (Visual.OpacityProperty, 0.4)),
        Style(x => x.OfType<TextBox>(), (TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center)),
        Style(x => x.OfType<CheckBox>(), (TemplatedControl.CornerRadiusProperty, new CornerRadius(4))),
        Style(
            x => x.OfType<Button>().Class(Secondary),
            (TemplatedControl.BackgroundProperty, Dynamic(ControlBrush)),
            (TemplatedControl.BorderBrushProperty, Dynamic(HairlineBrush)),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0.5)),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(14)),
            (TemplatedControl.PaddingProperty, new Thickness(10, 7)),
            (TemplatedControl.FontSizeProperty, 13.0),
            (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<Button>().Class(Destructive),
            (TemplatedControl.BackgroundProperty, Dynamic(ProblemText)),
            (TemplatedControl.ForegroundProperty, Brushes.White),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(14)),
            (TemplatedControl.PaddingProperty, new Thickness(10, 7)),
            (TemplatedControl.FontSizeProperty, 13.0),
            (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<Button>().Class(Destructive).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(ProblemText)),
            (ContentPresenter.ForegroundProperty, Brushes.White)),
        Style(
            x => x.OfType<Button>().Class(Destructive).Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(ProblemText)),
            (ContentPresenter.ForegroundProperty, Brushes.White),
            (Visual.OpacityProperty, 0.85)),
        Style(
            x => x.OfType<Button>().Class(Launch),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(20)),
            (TemplatedControl.PaddingProperty, new Thickness(22, 12)),
            (TemplatedControl.FontSizeProperty, 14.0),
            (Layoutable.MinWidthProperty, 190.0),
            (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)),
        Style(
            x => x.OfType<ToggleButton>().Class(Ply),
            [
                .. Quiet,
                (Layoutable.HeightProperty, 26.0),
                (Layoutable.MarginProperty, new Thickness(2, 1)),
                (TemplatedControl.CornerRadiusProperty, new CornerRadius(12)),
                (TemplatedControl.PaddingProperty, new Thickness(8, 0)),
                (TemplatedControl.FontSizeProperty, 13.0),
                (TemplatedControl.FontWeightProperty, FontWeight.Medium),
                (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Left),
            ]),
        Style(x => x.OfType<ToggleButton>().Class(Ply).Class(Book), (TemplatedControl.ForegroundProperty, Dynamic(SecondaryText))),
        Style(x => x.OfType<ToggleButton>().Class(Ply).Class(":checked"), (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<ToggleButton>().Class(Ply).Class(":checked").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(AccentBrush)),
            (ContentPresenter.ForegroundProperty, Brushes.White)),
        Style(
            x => x.OfType<ToggleButton>().Class(TabHeader),
            [
                .. Quiet,
                (Layoutable.HeightProperty, 30.0),
                (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Left),
                (TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
                (TemplatedControl.PaddingProperty, new Thickness(12, 0)),
                (TemplatedControl.FontSizeProperty, 13.0),
                (TemplatedControl.FontWeightProperty, FontWeight.Medium),
                (TemplatedControl.ForegroundProperty, Dynamic(SecondaryText)),
            ]),
        Style(
            x => x.OfType<Grid>().Class(TabPill).Class(":pointerover").Child().OfType<ToggleButton>().Class(TabHeader).Class(Closable),
            (TemplatedControl.PaddingProperty, new Thickness(12, 0, 32, 0))),
        Style(
            x => Selectors.Or(
                x.OfType<Grid>().Class(TabPill).Class(":pointerover").Child().OfType<ToggleButton>().Class(TabHeader).Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                x.OfType<Grid>().Class(TabPill).Child().OfType<ToggleButton>().Class(TabHeader).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")),
            (ContentPresenter.BackgroundProperty, Dynamic(HairlineBrush)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(
            x => x.OfType<ToggleButton>().Class(TabHeader).Class(":checked").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(ControlBrush)),
            (ContentPresenter.BorderBrushProperty, Dynamic(HairlineBrush)),
            (ContentPresenter.BorderThicknessProperty, new Thickness(0.5)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(x => x.OfType<ToggleButton>().Class(TabHeader).Class(":checked"), (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<ToggleButton>().Class(PageLink),
            [
                .. Quiet,
                (Layoutable.HeightProperty, 32.0),
                (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Left),
                (TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
                (TemplatedControl.PaddingProperty, new Thickness(10, 0)),
                (TemplatedControl.FontSizeProperty, 13.0),
                (TemplatedControl.FontWeightProperty, FontWeight.Medium),
                (TemplatedControl.ForegroundProperty, Dynamic(SecondaryText)),
            ]),
        Style(
            x => x.OfType<ToggleButton>().Class(PageLink).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(HairlineBrush)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(
            x => x.OfType<ToggleButton>().Class(PageLink).Class(":checked").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
            (ContentPresenter.BackgroundProperty, Dynamic(ControlBrush)),
            (ContentPresenter.BorderBrushProperty, Dynamic(HairlineBrush)),
            (ContentPresenter.BorderThicknessProperty, new Thickness(0.5)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(x => x.OfType<ToggleButton>().Class(PageLink).Class(":checked"), (TemplatedControl.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<Button>().Class(TabClose),
            [
                .. Quiet,
                (TemplatedControl.PaddingProperty, new Thickness(0)),
                (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
                (Layoutable.WidthProperty, 22.0),
                (Layoutable.HeightProperty, 22.0),
                (Layoutable.MarginProperty, new Thickness(0, 0, 5, 0)),
                (TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
                (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center),
                (TemplatedControl.ForegroundProperty, Dynamic(SecondaryText)),
                (Visual.OpacityProperty, 0.0),
                (InputElement.IsHitTestVisibleProperty, false),
            ]),
        Style(
            x => x.OfType<Grid>().Class(TabPill).Class(":pointerover").Child().OfType<Button>().Class(TabClose),
            (Visual.OpacityProperty, 1.0),
            (InputElement.IsHitTestVisibleProperty, true)),
        Style(
            x => x.OfType<Border>().Class(TitleBar).Descendant().OfType<Button>().Class(Tool),
            (Layoutable.WidthProperty, 34.0),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            (TemplatedControl.ForegroundProperty, Dynamic(SecondaryText))),
        Style(
            x => x.OfType<TextBlock>().Class(MoveNumber),
            (TextBlock.FontSizeProperty, 12.0),
            (TextBlock.ForegroundProperty, Dynamic(TertiaryText)),
            (Layoutable.MinWidthProperty, 30.0),
            (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center)),
        Style(x => x.OfType<TextBlock>().Class(Title), (TextBlock.FontSizeProperty, 13.0), (TextBlock.FontWeightProperty, FontWeight.Bold)),
        Style(
            x => Selectors.Or(x.OfType<TextBlock>().Class(Section), x.OfType<TextBlock>().Class(Lead)),
            (TextBlock.FontSizeProperty, 11.0),
            (TextBlock.FontWeightProperty, FontWeight.Bold),
            (TextBlock.ForegroundProperty, Dynamic(SecondaryText))),
        Style(x => x.OfType<TextBlock>().Class(Caption), (TextBlock.FontSizeProperty, 11.5), (TextBlock.ForegroundProperty, Dynamic(SecondaryText))),
        Style(x => x.OfType<TextBlock>().Class(Emphasis), (TextBlock.FontSizeProperty, 12.5), (TextBlock.FontWeightProperty, FontWeight.SemiBold)),
        Style(x => x.OfType<TextBlock>().Class(Problem), (TextBlock.FontSizeProperty, 12.5), (TextBlock.ForegroundProperty, Dynamic(ProblemText))),
        Style(
            x => x.OfType<Button>().Class(ProblemLink),
            [
                .. Quiet,
                (TemplatedControl.PaddingProperty, new Thickness(0)),
                (TemplatedControl.FontSizeProperty, 12.5),
                (TemplatedControl.ForegroundProperty, Dynamic(ProblemText)),
                (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Left),
            ]),
        Style(
            x => Selectors.Or(
                x.OfType<Button>().Class(ProblemLink).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                x.OfType<Button>().Class(ProblemLink).Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")),
            (ContentPresenter.BackgroundProperty, Brushes.Transparent),
            (ContentPresenter.ForegroundProperty, Dynamic(ProblemText))),
        Style(
            x => x.OfType<Button>().Class(ProblemLink).Class(":pointerover").Descendant().OfType<TextBlock>(),
            (TextBlock.TextDecorationsProperty, TextDecorations.Underline)),
        Style(
            x => x.OfType<TextBlock>().Class(Cell),
            (TextBlock.FontSizeProperty, 12.5),
            (TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)),
        Style(
            x => x.OfType<TextBlock>().Class(Figure),
            (TextBlock.FontSizeProperty, 12.5),
            (TextBlock.FontFeaturesProperty, FontFeatureCollection.Parse("tnum")),
            (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Right)),
        Style(
            x => x.OfType<TextBlock>().Class(Kicker),
            (TextBlock.FontSizeProperty, 12.0),
            (TextBlock.FontWeightProperty, FontWeight.Bold),
            (TextBlock.LetterSpacingProperty, 1.0),
            (TextBlock.ForegroundProperty, Dynamic(SecondaryText)),
            (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Center)),
        Style(
            x => x.OfType<TextBlock>().Class(Headline),
            (TextBlock.FontSizeProperty, 28.0),
            (TextBlock.FontWeightProperty, FontWeight.Heavy),
            (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Center)),
        Style(
            x => x.OfType<TextBlock>().Class(Detail),
            (TextBlock.FontSizeProperty, 14.0),
            (TextBlock.ForegroundProperty, Dynamic(SecondaryText)),
            (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Center)),
        Style(x => x.OfType<TextBlock>().Class(PlayerName), (TextBlock.FontSizeProperty, 13.0), (TextBlock.FontWeightProperty, FontWeight.SemiBold)),
        Style(
            x => x.OfType<TextBlock>().Class(ToMove),
            (TextBlock.FontSizeProperty, 11.0),
            (TextBlock.FontWeightProperty, FontWeight.SemiBold),
            (TextBlock.ForegroundProperty, Dynamic(AccentBrush))),
        Style(
            x => x.OfType<TextBlock>().Class(Clock),
            (TextBlock.FontSizeProperty, 17.0),
            (TextBlock.FontWeightProperty, FontWeight.SemiBold),
            (TextBlock.FontFeaturesProperty, FontFeatureCollection.Parse("tnum, -kern"))),
        Style(x => x.OfType<TextBlock>().Class(Clock).Class(Running), (TextBlock.ForegroundProperty, Dynamic(AccentBrush))),
        Style(
            x => x.OfType<TextBlock>().Class(Evaluation),
            (TextBlock.FontSizeProperty, 13.0),
            (TextBlock.FontWeightProperty, FontWeight.SemiBold),
            (TextBlock.FontFeaturesProperty, FontFeatureCollection.Parse("tnum"))),
        Style(
            x => x.OfType<TextBlock>().Class(Variation),
            (TextBlock.FontSizeProperty, 12.0),
            (TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)),
        Style(
            x => x.OfType<Border>().Class(Rule),
            (Border.BackgroundProperty, Dynamic(HairlineBrush)),
            (Layoutable.HeightProperty, 0.5)),
        Style(x => x.OfType<Viewbox>().Class(Accent), (TextElement.ForegroundProperty, Dynamic(AccentBrush))),
        Style(x => x.OfType<Viewbox>().Class(Problem), (TextElement.ForegroundProperty, Dynamic(ProblemText))),
        Style(
            x => x.OfType<Ellipse>().Class(Accent),
            (Shape.FillProperty, Dynamic(AccentBrush)),
            (Layoutable.WidthProperty, 7.0),
            (Layoutable.HeightProperty, 7.0)),
        Style(x => x.OfType<Board>(), (Board.AccentProperty, Dynamic(AccentColor))),
        Style(x => x.OfType<Board>().Class(Thumbnail), (Board.CompactProperty, true)),
        Style(
            x => x.OfType<Button>().Class(Tile),
            (TemplatedControl.BackgroundProperty, Dynamic(CardBrush)),
            (TemplatedControl.BorderBrushProperty, Dynamic(HairlineBrush)),
            (TemplatedControl.BorderThicknessProperty, new Thickness(0.5)),
            (TemplatedControl.CornerRadiusProperty, new CornerRadius(14)),
            (TemplatedControl.PaddingProperty, new Thickness(10, 8)),
            (Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
            (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Stretch),
            (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
            (ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Stretch)),
        Style(
            x => Selectors.Or(
                x.OfType<Button>().Class(Tile).Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                x.OfType<Button>().Class(Tile).Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")),
            (ContentPresenter.BackgroundProperty, Dynamic(CardBrush)),
            (ContentPresenter.BorderBrushProperty, Dynamic(AccentRing)),
            (ContentPresenter.ForegroundProperty, Dynamic(PrimaryText))),
        Style(x => x.OfType<Button>().Class(Tile).Descendant().OfType<TextBlock>().Class(PlayerName), (TextBlock.FontSizeProperty, 12.0)),
        Style(x => x.OfType<Button>().Class(Tile).Descendant().OfType<TextBlock>().Class(Clock), (TextBlock.FontSizeProperty, 12.5)),
        Style(
            x => x.OfType<WindowDrawnDecorations>().Template().OfType<StackPanel>().Name("PART_OverlayPanel").Child().OfType<Button>(),
            (Layoutable.HeightProperty, TitleBarHeight),
            (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Top)),
    ];

    static (AvaloniaProperty, object?)[] Avatar =>
    [
        (Border.WidthProperty, 30.0),
        (Border.HeightProperty, 30.0),
        (Border.CornerRadiusProperty, new CornerRadius(15)),
        (Border.BorderBrushProperty, new ImmutableSolidColorBrush(Color.FromArgb(51, 0, 0, 0))),
        (Border.BorderThicknessProperty, new Thickness(0.5)),
        (Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center),
    ];

    static (AvaloniaProperty, object?)[] Framed =>
    [
        (Border.BorderBrushProperty, Dynamic(HairlineBrush)),
        (Border.BorderThicknessProperty, new Thickness(0.5)),
        (Border.CornerRadiusProperty, new CornerRadius(12)),
    ];

    static (AvaloniaProperty, object?)[] Quiet =>
    [
        (TemplatedControl.BackgroundProperty, Brushes.Transparent),
        (TemplatedControl.BorderThicknessProperty, new Thickness(0)),
        (ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center),
    ];

    static (AvaloniaProperty, object?)[] IconOnly =>
    [
        .. Quiet,
        (TemplatedControl.PaddingProperty, new Thickness(0)),
        (TemplatedControl.CornerRadiusProperty, new CornerRadius(15)),
        (Layoutable.HeightProperty, 30.0),
        (ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
    ];

    static Style Style(Func<Selector?, Selector> selector, params (AvaloniaProperty Property, object? Value)[] setters)
    {
        var style = new Style(selector);
        foreach (var (property, value) in setters)
        {
            style.Setters.Add(new Setter(property, value));
        }

        return style;
    }

    static DynamicResourceExtension Dynamic(string key) => new(key);
}
