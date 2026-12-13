using Avalonia.Input;

sealed partial class Board
{
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (_hand is not null && press.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
        {
            Apply(_hand.Press(press.Position, Map), e.Pointer);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_hand is { IsDragging: true })
        {
            Apply(_hand.MoveTo(e.GetPosition(this), Map), e.Pointer);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_hand is not null && e.InitialPressMouseButton == MouseButton.Left)
        {
            Apply(_hand.Release(e.GetPosition(this), Map), e.Pointer);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_hand?.LetGo() == true)
        {
            InvalidateVisual();
        }
    }

    public void Cancel()
    {
        if (_hand?.Clear() == true)
        {
            InvalidateVisual();
        }
    }

    void Apply(HandEffect effect, IPointer pointer)
    {
        if ((effect & HandEffect.Capture) != 0)
        {
            pointer.Capture(this);
        }

        if ((effect & HandEffect.Redraw) != 0)
        {
            InvalidateVisual();
        }
    }
}
