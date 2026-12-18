namespace CalorieTracker.Mobile.Controls;

// The goal ring: a kitchen-scale dial made of equalizer bars. Lit bars show the progress and move gently.
public class GoalRingDrawable : IDrawable
{
    private const int BarCount = 60;
    private const float RestLength = 7f;
    private const float MoveLength = 6f;

    private static readonly Color UnlitColor = Colors.White.WithAlpha(0.28f);
    private static readonly Color LitColor = Color.FromArgb("#FFC93C");
    private static readonly Color OverColor = Color.FromArgb("#FF8A7A");

    private double _targetRatio;
    private double _ratio;
    private float _phase;

    public void SetRatio(double ratio, bool animate)
    {
        _targetRatio = Math.Clamp(ratio, 0, 2);
        if (!animate) _ratio = _targetRatio;
    }

    public void Tick(float dt)
    {
        _phase += dt;
        _ratio += (_targetRatio - _ratio) * (1 - Math.Exp(-dt * 3.2));
    }

    public void Draw(ICanvas canvas, RectF rect)
    {
        float inner = Math.Min(rect.Width, rect.Height) / 2 - RestLength - MoveLength - 1;
        double lit = _ratio * BarCount;
        double over = lit - BarCount;

        canvas.Antialias = true;
        canvas.StrokeSize = 3;
        canvas.StrokeLineCap = LineCap.Butt;

        for (int i = 0; i < BarCount; i++)
        {
            bool isLit = i + 0.5 < lit;
            float length = RestLength;
            if (isLit)
            {
                // Two waves of different speed, so the bars look like music and not like a spinner.
                float move = 0.6f * MathF.Sin(_phase * 3.1f - i * 0.62f) + 0.4f * MathF.Sin(_phase * 4.7f + i * 1.9f);
                length += MoveLength * (0.5f + 0.5f * move);
            }

            float angle = i * MathF.Tau / BarCount - MathF.PI / 2;
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            canvas.StrokeColor = i + 0.5 < over ? OverColor : isLit ? LitColor : UnlitColor;
            canvas.DrawLine(
                rect.Center.X + cos * inner, rect.Center.Y + sin * inner,
                rect.Center.X + cos * (inner + length), rect.Center.Y + sin * (inner + length));
        }
    }
}
