using Microsoft.Maui.Layouts;

namespace CalorieTracker.Mobile.Controls;

// A coloured area that grows from the left or from the bottom to a share of its space.
public class FillBar : AbsoluteLayout
{
    private readonly BoxView _fill = new() { CornerRadius = 0 };
    private readonly bool _isVertical;
    private double _ratio;

    public FillBar(bool isVertical)
    {
        _isVertical = isVertical;
        InputTransparent = true;
        SetLayoutFlags((BindableObject)_fill, AbsoluteLayoutFlags.All);
        Add(_fill);
        Apply(0);
    }

    public Color FillColor { get => _fill.BackgroundColor; set => _fill.BackgroundColor = value; }

    public void AnimateTo(double ratio)
    {
        this.AbortAnimation("Fill");
        if (Math.Abs(ratio - _ratio) < 0.001) return;
        new Animation(Apply, _ratio, Math.Clamp(ratio, 0, 1), Easing.CubicOut).Commit(this, "Fill", 16, 600);
    }

    private void Apply(double ratio)
    {
        _ratio = ratio;
        SetLayoutBounds((BindableObject)_fill, _isVertical ? new Rect(0, 1, 1, ratio) : new Rect(0, 0, ratio, 1));
    }
}
