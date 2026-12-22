using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Desktop.Views;

public sealed class ChordDiagram : Control
{
    public static readonly StyledProperty<GuitarChord?> ChordProperty =
        AvaloniaProperty.Register<ChordDiagram, GuitarChord?>(nameof(Chord));
    public static readonly StyledProperty<ChordString?> TargetProperty =
        AvaloniaProperty.Register<ChordDiagram, ChordString?>(nameof(Target));

    public static readonly StyledProperty<ChordTone?> ToneProperty =
        AvaloniaProperty.Register<ChordDiagram, ChordTone?>(nameof(Tone));

    public static readonly StyledProperty<ChordResult?> ResultProperty =
        AvaloniaProperty.Register<ChordDiagram, ChordResult?>(nameof(Result));

    static ChordDiagram() => AffectsRender<ChordDiagram>(ChordProperty, TargetProperty, ToneProperty, ResultProperty);
    public ChordDiagram() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public GuitarChord? Chord { get => GetValue(ChordProperty); set => SetValue(ChordProperty, value); }
    public ChordString? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public ChordTone? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public ChordResult? Result { get => GetValue(ResultProperty); set => SetValue(ResultProperty, value); }

    private IBrush Brush(string key) => this.FindResource(key) as IBrush ?? Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Chord is not { } chord || Bounds.Width < 120 || Bounds.Height < 160) return;
        var ink = Brush("ThemeInkBrush");
        var muted = Brush("ThemeMutedBrush");
        var line = Brush("ThemeStringBrush");
        var accent = Brush("ThemeAccentBrush");
        var accentInk = Brush("ThemeAccentInkBrush");
        var active = Brush("ThemePlayBrush");
        var activeInk = Brush("ThemePlayInkBrush");
        var danger = Brush("ThemeDangerBrush");
        var match = Brush("ThemeMatchBrush");
        var font = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

        void Label(string value, double x, double y, IBrush color, double size = 14)
        {
            var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                font, size, color);
            context.DrawText(text, new(x - text.Width / 2, y - text.Height / 2));
        }

        // Keep open chords at the nut. Higher grips get their absolute fret numbers.
        int first = chord.Played.Max(s => s.Fret) <= 4 ? 1 : chord.Played.Min(s => s.Fret);
        double gap = Math.Min(58, (Bounds.Width - 78) / 5);
        double height = Math.Min(gap * 1.24, (Bounds.Height - 118) / 4);
        double radius = Math.Min(gap, height) * .39;
        double left = (Bounds.Width - gap * 5) / 2 + 10;
        double top = (Bounds.Height - height * 4) / 2;
        double bottom = top + height * 4;
        double X(int tabIndex) => left + (5 - tabIndex) * gap;
        double Y(int fret) => top + (fret - first + .5) * height;

        for (int i = 0; i <= 4; i++)
        {
            double y = top + i * height;
            bool nut = first == 1 && i == 0;
            context.DrawLine(new Pen(nut ? ink : line, nut ? 5 : 1.5), new(left, y), new(X(0), y));
            if (i < 4) Label((first + i).ToString(), left - radius - 13, y + height / 2, muted, 13);
        }
        foreach (var s in chord.Strings)
        {
            double x = X(s.StringIndex);
            bool playing = s == Target || s.Note == Tone?.Name;
            var status = Result?.Strings.FirstOrDefault(c => c.Target == s)?.Status;
            var mark = status switch
            {
                StringStatus.Match => match,
                StringStatus.Uncertain => active,
                StringStatus.WrongFret or StringStatus.Extra or StringStatus.Missing => danger,
                _ => null
            };
            var color = mark ?? (playing ? active : muted);
            bool problem = mark != null && status != StringStatus.Match;
            context.DrawLine(new Pen(problem ? color : playing ? active : line, problem || playing ? 3.5 : 1 + .3 * s.StringIndex),
                new(x, top), new(x, bottom));
            Label(s.String.Id, mark == null ? x : x - 6, top - 44, color);
            if (status == StringStatus.Match)
            {
                var pen = new Pen(match, 1.8);
                context.DrawLine(pen, new(x + 2, top - 44), new(x + 5, top - 41));
                context.DrawLine(pen, new(x + 5, top - 41), new(x + 11, top - 48));
            }
            if (problem) Label(status == StringStatus.Uncertain ? "?" : "!", x + 7, top - 44, color, 16);
            Label(s.Fret < 0 ? "×" : s.Fret.ToString(), x, bottom + 45, mark ?? (playing ? active : accent), 16);
            if (s.Fret < 0) Label("×", x, top - 20, color, 21);
            else
            {
                if (s.Fret == 0) context.DrawEllipse(null, new Pen(mark ?? (playing ? active : accent), 2.2), new(x, top - 20), 6, 6);
                Label(s.Note, x, bottom + 21, mark ?? (playing ? active : ink), gap < 40 ? 13 : 16);
            }
        }

        foreach (var b in chord.Barres)
        {
            double x = X(b.FromString);
            var rect = new Rect(x - radius, Y(b.Fret) - radius, X(b.ThroughString) - x + 2 * radius, 2 * radius);
            context.DrawRectangle(accent, null, rect, radius, radius);
        }
        foreach (var s in chord.Played)
        {
            if (s.Fret == 0) continue;
            bool playing = s == Target || s.Note == Tone?.Name;
            double x = X(s.StringIndex), y = Y(s.Fret);
            context.DrawEllipse(playing ? active : accent, null, new(x, y), radius, radius);
            Label(s.Finger.ToString(), x, y, playing ? activeInk : accentInk, Math.Clamp(radius, 12, 19));
        }
    }
}
