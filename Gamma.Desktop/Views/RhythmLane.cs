using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Gamma.Core.Training;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

/// <summary>Render the visible interval only. The audio clock positions the score, not UI frame count.</summary>
public sealed class RhythmLane : Control
{
    private RhythmViewModel? model;
    private readonly Dictionary<(string, double, IBrush), FormattedText> labels = [];

    public RhythmLane()
    {
        ResourcesChanged += (_, _) =>
        {
            labels.Clear();
            InvalidateVisual();
        };
        DataContextChanged += (_, _) =>
        {
            if (model != null) model.Frame -= InvalidateVisual;
            model = DataContext as RhythmViewModel;
            if (model != null) model.Frame += InvalidateVisual;
            InvalidateVisual();
        };
    }

    private IBrush Brush(string name) => this.FindResource(name) as IBrush ?? Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (model == null || Bounds.Height < 80) return;
        var plan = model.Plan;
        var ink = Brush("ThemeInkBrush");
        var neutral = Brush("ThemeMutedBrush");
        var grid = Brush("ThemeLineBrush");
        var paper = Brush("ThemePanelBrush");
        var accent = Brush("ThemeAccentBrush");
        var accentInk = Brush("ThemeAccentInkBrush");
        var play = Brush("ThemePlayBrush");
        var playInk = Brush("ThemePlayInkBrush");
        var warning = Brush("ThemeDangerBrush");
        var guide = new Pen(grid, 1);
        var bar = new Pen(neutral, 1.5);
        var needle = new Pen(play, 2);
        double width = Bounds.Width;
        double height = Math.Min(Bounds.Height, 310);
        double top = (Bounds.Height - height) / 2;
        double cursor = width * .21;
        int beatTicks = plan.TicksPerBeat;
        double beatWidth = Math.Clamp(width / 6.5, plan.Pattern == RhythmPattern.SixteenthTriplets ? 180 : 116, 208);
        double unit = beatWidth / beatTicks;
        double head = top + height * .41;
        double beam = head - Math.Min(44, height * .19);
        double tab = top + height * .63;
        double stroke = top + height * .84;
        double position = Math.Max(-plan.BarTicks, model.Position);
        double X(double t) => cursor + (t - position) * unit;

        void Label(string value, double x, double y, IBrush color, double size)
        {
            var key = (value, size, color);
            if (!labels.TryGetValue(key, out var text))
            {
                text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), size, color);
                labels[key] = text;
            }
            context.DrawText(text, new(x - text.Width / 2, y - text.Height / 2));
        }

        long first = Math.Max(-plan.BarTicks, (long)Math.Floor(position - cursor / unit) - 2 * beatTicks);
        long end = (long)Math.Ceiling(position + (width - cursor) / unit) + 1;
        end = Math.Min(end, plan.EndTick - 1);
        double from = model.HasSession ? X(-plan.BarTicks) : X(0);
        context.DrawLine(guide, new(Math.Max(0, from), tab), new(width, tab));
        for (long tick = first; tick <= end; tick++)
        {
            if (tick < 0 && !model.HasSession) continue;
            double x = X(tick);
            bool start = tick % plan.BarTicks == 0;
            if (start)
                context.DrawLine(bar, new(x - unit * .5, beam - 5), new(x - unit * .5, stroke + 14));
            if (tick % beatTicks == 0)
            {
                int number = (int)((tick + plan.BarTicks) % plan.BarTicks / beatTicks) + 1;
                if (!start) context.DrawLine(guide, new(x - unit * .5, beam), new(x - unit * .5, stroke + 12));
                Label(number.ToString(), x, top + 14, start ? accent : neutral, 16);
                if (tick < 0)
                {
                    bool current = tick <= position && position < tick + beatTicks;
                    context.DrawEllipse(current ? play : grid, null, new(x, head), 19, 19);
                    Label(number.ToString(), x, head, current ? playInk : ink, 19);
                }
            }
            else if (plan.PatternAt(tick) is RhythmPattern.EighthTriplets or RhythmPattern.QuarterTriplets or RhythmPattern.Shuffle)
            {
                if (tick % 2 == 0) context.DrawEllipse(neutral, null, new(x, top + 15), 1.5, 1.5);
            }
            else if (tick % (beatTicks / 2) == 0) Label("и", x, top + 14, neutral, 13);
            else if (beatTicks == 4 || plan.PatternAt(tick) == RhythmPattern.SixteenthTriplets)
                context.DrawEllipse(neutral, null, new(x, top + 15), 1.3, 1.3);
        }

        if (model.Checking && model.HasSession)
        {
            double row = (head + tab) / 2;
            context.DrawLine(guide, new(0, row), new(cursor, row));
            for (long tick = Math.Max(0, first); tick <= position && tick <= end; tick++)
                if (plan.At(tick).Length > 0)
                    context.DrawEllipse(paper, bar, new(X(tick), row), 6, 6);
            foreach (double heard in model.Heard)
                if (heard >= first && heard <= end)
                    context.DrawEllipse(play, null, new(X(heard), row), 4, 4);
        }
        context.DrawLine(needle, new(cursor, top + 28), new(cursor, top + height - 4));
        context.DrawEllipse(play, null, new(cursor, top + 29), 4, 4);
        for (long tick = Math.Max(0, first); tick <= end; tick++)
        {
            var hit = plan.At(tick);
            if (hit.Length == 0) continue;
            double x = X(tick);
            bool current = tick <= position && tick + hit.Length > position;
            bool past = tick + hit.Length <= position;
            var mark = model.Mark(tick);
            var color = current ? play : past ? neutral : ink;
            var stem = new Pen(color, 2);
            context.DrawEllipse(color, null, new(x, head), 7.5, 5.3);
            context.DrawLine(stem, new(x + 6.5, head), new(x + 6.5, beam));
            int group = plan.TripletGroupTicks(tick);
            if (group > 0 && tick % group == 0)
            {
                double leftX = x + 6.5;
                double rightX = leftX + unit * group * 2 / 3;
                double center = (leftX + rightX) / 2;
                double y = beam - Math.Min(14, height * .057);
                var bracket = new Pen(neutral, 1.3);
                context.DrawLine(bracket, new(leftX, y + 5), new(leftX, y));
                context.DrawLine(bracket, new(leftX, y), new(center - 9, y));
                context.DrawLine(bracket, new(center + 9, y), new(rightX, y));
                context.DrawLine(bracket, new(rightX, y), new(rightX, y + 5));
                Label("3", center, y, accent, 14);
            }
            if (hit.Length <= beatTicks / 2)
            {
                // Sixteenth triplets have two independent groups of three per beat.
                int span = group == 0 ? beatTicks : group;
                int previous = plan.PreviousLength(tick);
                bool left = tick % span != 0 && previous <= beatTicks / 2;
                bool right = (tick + hit.Length) % span != 0 && plan.At(tick + hit.Length).Length <= beatTicks / 2;
                double startX = x + 5.5;
                if (right) context.DrawRectangle(color, null, new Rect(startX, beam, unit * hit.Length + 2, 4));
                if (!left && !right)
                    context.DrawLine(new Pen(color, 3.5), new(startX + 1, beam), new(startX + 11, beam + 12));
                if (hit.Length == 1 && right && plan.At(tick + 1).Length == 1)
                    context.DrawRectangle(color, null, new Rect(startX, beam + 8, unit + 2, 4));
            }
            string text = plan.Sound switch
            {
                RhythmSound.Muted => "×", RhythmSound.Em => "Em", _ => hit.Fret.ToString()
            };
            var fill = current ? play : past ? grid : accent;
            context.DrawRectangle(paper, null, new Rect(x - 15, tab - 15, 30, 30));
            context.DrawRectangle(fill, null, new Rect(x - 13, tab - 13, 26, 26), 6, 6);
            Label(text, x, tab, current ? playInk : past ? neutral : accentInk, text.Length > 1 ? 14 : 16);
            double dir = hit.Up ? -1 : 1;
            var arrow = new Pen(current ? play : past ? neutral : accent, 2.4);
            var tip = new Point(x, stroke + 10 * dir);
            context.DrawLine(arrow, new(x, stroke - 10 * dir), tip);
            context.DrawLine(arrow, new(x - 7, stroke + 3 * dir), tip);
            context.DrawLine(arrow, new(x + 7, stroke + 3 * dir), tip);
            if (mark is { } result)
            {
                var sign = result.Grade switch
                {
                    RhythmGrade.Early => "‹", RhythmGrade.Late => "›", RhythmGrade.Missed => "×",
                    _ => result.Extras > 0 ? "+" : "✓"
                };
                Label(sign, x, top + height - 12, sign == "✓" ? accent : warning, 18);
            }
        }
    }
}
