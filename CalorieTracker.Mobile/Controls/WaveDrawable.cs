namespace CalorieTracker.Mobile.Controls;

// The water inside the summary card. Its height and colour show how close the day is to the calorie goal.
public class WaveDrawable : IDrawable
{
    private const int Steps = 40;
    private const float RestLevel = 0.06f;
    private const float FullLevel = 0.94f;

    // Every water colour is dark enough for the white text in front of it.
    private static readonly (double Ratio, Color Water, Color Crest)[] Stops =
    {
        (0.00, Color.FromArgb("#1E63F0"), Color.FromArgb("#8FB8FF")),
        (0.50, Color.FromArgb("#4A56E8"), Color.FromArgb("#B7B4FF")),
        (0.90, Color.FromArgb("#7445DE"), Color.FromArgb("#D9C2FF")),
        (1.00, Color.FromArgb("#7B3FD9"), Color.FromArgb("#FFC93C")),
        (1.05, Color.FromArgb("#7B3FD9"), Color.FromArgb("#FFC93C")),
        (1.25, Color.FromArgb("#C2344F"), Color.FromArgb("#FFA08F"))
    };

    private double _targetRatio;
    private double _ratio;
    private float _phase;
    private float _splash;

    public void SetRatio(double ratio, bool animate)
    {
        _targetRatio = Math.Clamp(ratio, 0, 2);
        if (!animate) _ratio = _targetRatio;
    }

    // A short, higher swell after a food is added.
    public void Splash() => _splash = 1;

    public void Tick(float dt)
    {
        _phase += dt;
        _ratio += (_targetRatio - _ratio) * (1 - Math.Exp(-dt * 2.6));
        _splash *= MathF.Exp(-dt * 1.5f);
    }

    public void Draw(ICanvas canvas, RectF rect)
    {
        var (water, crest) = ColorsAt(_ratio);
        float level = RestLevel + (FullLevel - RestLevel) * (float)Math.Min(_ratio, 1);
        float surface = rect.Height * (1 - level);
        float swell = 4f + 9f * _splash;

        canvas.Antialias = true;
        FillLayer(canvas, rect, surface - 7, swell * 1.4f, 1.15f, 0.9f, 2.0f, water.WithAlpha(0.35f));
        FillLayer(canvas, rect, surface - 3, swell * 1.1f, 1.7f, -1.2f, 0.6f, water.WithAlpha(0.55f));

        var front = BuildSurface(rect, surface, swell, 1.35f, 1.6f, 0f);
        canvas.StrokeColor = crest;
        canvas.StrokeSize = 2.5f;
        canvas.DrawPath(front);

        Close(front, rect);
        canvas.FillColor = water;
        canvas.FillPath(front);
    }

    private void FillLayer(ICanvas canvas, RectF rect, float surface, float swell, float waves, float speed, float offset, Color color)
    {
        var path = BuildSurface(rect, surface, swell, waves, speed, offset);
        Close(path, rect);
        canvas.FillColor = color;
        canvas.FillPath(path);
    }

    private PathF BuildSurface(RectF rect, float surface, float swell, float waves, float speed, float offset)
    {
        var path = new PathF();
        for (int i = 0; i <= Steps; i++)
        {
            float t = i / (float)Steps;
            float angle = t * waves * MathF.Tau + _phase * speed + offset;
            // The second sine keeps the surface from looking like a perfect, mechanical curve.
            float y = surface + swell * (0.75f * MathF.Sin(angle) + 0.25f * MathF.Sin(angle * 2.3f + _phase * 0.7f));
            float x = -2 + t * (rect.Width + 4);
            if (i == 0) path.MoveTo(x, y);
            else path.LineTo(x, y);
        }
        return path;
    }

    private static void Close(PathF path, RectF rect)
    {
        path.LineTo(rect.Width + 2, rect.Height + 2);
        path.LineTo(-2, rect.Height + 2);
        path.Close();
    }

    private static (Color Water, Color Crest) ColorsAt(double ratio)
    {
        for (int i = 1; i < Stops.Length; i++)
        {
            if (ratio > Stops[i].Ratio) continue;
            var (from, to) = (Stops[i - 1], Stops[i]);
            float t = (float)((ratio - from.Ratio) / (to.Ratio - from.Ratio));
            return (Mix(from.Water, to.Water, t), Mix(from.Crest, to.Crest, t));
        }
        return (Stops[^1].Water, Stops[^1].Crest);
    }

    private static Color Mix(Color a, Color b, float t) =>
        new(a.Red + (b.Red - a.Red) * t, a.Green + (b.Green - a.Green) * t, a.Blue + (b.Blue - a.Blue) * t);
}
