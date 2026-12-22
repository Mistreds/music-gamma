using System.Globalization;
using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public sealed class TheoryCalculator(ITheoryRepository repository)
{
    public async Task<IReadOnlyList<FretCell>> BoxCellsAsync(
        PitchClass root,
        int boxIndex,
        CancellationToken cancellationToken = default)
    {
        var tuning = await repository.GetDefaultTuningAsync(cancellationToken).ConfigureAwait(false);
        return await BoxCellsAsync(root, boxIndex, tuning, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<FretCell>> VisibleCellsAsync(
        string scaleId,
        PitchClass root,
        string positionId,
        CancellationToken cancellationToken = default) =>
        VisibleCellsAsync(scaleId, root, positionId, rootId: null, cancellationToken);

    public async Task<IReadOnlyList<FretCell>> VisibleCellsAsync(
        string scaleId,
        PitchClass root,
        string positionId,
        string? rootId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var scale = await repository.GetScaleAsync(scaleId, cancellationToken).ConfigureAwait(false);
        var tuning = await repository.GetDefaultTuningAsync(cancellationToken).ConfigureAwait(false);
        return await VisibleCellsAsync(scale, root, positionId, tuning, rootId, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<TabEvent>> BuildRunAsync(
        string scaleId,
        PitchClass root,
        bool flat,
        string positionId,
        RunDirection direction,
        CancellationToken cancellationToken = default) =>
        BuildRunAsync(scaleId, root, flat, positionId, direction, rootId: null, cancellationToken);

    public async Task<IReadOnlyList<TabEvent>> BuildRunAsync(
        string scaleId,
        PitchClass root,
        bool flat,
        string positionId,
        RunDirection direction,
        string? rootId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var scale = await repository.GetScaleAsync(scaleId, cancellationToken).ConfigureAwait(false);
        var tuning = await repository.GetDefaultTuningAsync(cancellationToken).ConfigureAwait(false);
        var cells = await VisibleCellsAsync(scale, root, positionId, tuning, rootId, cancellationToken).ConfigureAwait(false);
        return BuildRun(scale, root, flat, direction, cells, tuning);
    }

    public async Task<IReadOnlyList<Triad>> DiatonicTriadsAsync(
        PitchClass root,
        string scaleId,
        bool flat,
        CancellationToken cancellationToken = default)
    {
        var scale = await repository.GetScaleAsync(scaleId, cancellationToken).ConfigureAwait(false);
        return Harmony.DiatonicTriads(root, scale, flat);
    }

    public async Task<IReadOnlyList<string>> ConsecutiveIntervalsAsync(
        IReadOnlyList<int> steps,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var names = await repository.GetIntervalNamesAsync(cancellationToken).ConfigureAwait(false);
        var lookup = names.ToDictionary(interval => interval.SemitoneOffset, interval => interval.Name);
        return Harmony.ConsecutiveIntervals(steps, lookup);
    }

    public async Task<string?> RelativeHintAsync(
        string scaleId,
        PitchClass root,
        bool flat,
        CancellationToken cancellationToken = default)
    {
        var scale = await repository.GetScaleAsync(scaleId, cancellationToken).ConfigureAwait(false);
        return Harmony.RelativeHint(scale, root, flat);
    }

    private async Task<IReadOnlyList<FretCell>> VisibleCellsAsync(
        ScaleEntity scale,
        PitchClass root,
        string positionId,
        TuningEntity tuning,
        string? rootId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<FretCell> cells;
        if (positionId == PositionIds.Neck)
            cells = NeckCells(root, scale, tuning);
        else if (scale.Id == "major-pentatonic")
        {
            var relativeMinor = new PitchClass(root.Value - 3);
            cells = await BoxCellsAsync(relativeMinor, MajorPentatonicBoxIndex(positionId), tuning, cancellationToken)
                .ConfigureAwait(false);
        }
        else if (scale.Id == "minor-pentatonic")
            cells = await BoxCellsAsync(root, BoxIndex(positionId), tuning, cancellationToken).ConfigureAwait(false);
        else
            cells = await ScaleBoxCellsAsync(root, BoxIndex(positionId), scale, tuning, cancellationToken).ConfigureAwait(false);

        return await ApplyOverridesAsync(cells, scale, root, positionId, tuning, rootId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<FretCell>> ApplyOverridesAsync(
        IReadOnlyList<FretCell> cells,
        ScaleEntity scale,
        PitchClass root,
        string positionId,
        TuningEntity tuning,
        string? rootId,
        CancellationToken cancellationToken)
    {
        var globals = await repository.GetFretOverridesAsync(scale.Id, positionId, null, cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyList<FretOverrideEntity> specific = string.IsNullOrEmpty(rootId)
            ? []
            : await repository.GetFretOverridesAsync(scale.Id, positionId, rootId, cancellationToken).ConfigureAwait(false);
        if (globals.Count == 0 && specific.Count == 0)
            return cells;

        var edited = new List<FretCell>(cells);
        ApplyOverrideList(edited, globals, root, tuning);
        ApplyOverrideList(edited, specific, root, tuning);
        return edited;
    }

    private static void ApplyOverrideList(
        List<FretCell> cells,
        IReadOnlyList<FretOverrideEntity> overrides,
        PitchClass root,
        TuningEntity tuning)
    {
        foreach (var item in overrides)
        {
            if (!FretOverridePlacement.TryResolve(item, tuning, root, out var fret))
                continue;
            if (!item.IsEnabled)
            {
                cells.RemoveAll(cell => cell.StringIndex == item.StringIndex && cell.Fret == fret);
                continue;
            }

            AddCell(cells, item.StringIndex, fret, tuning.FretCount);
        }
    }

    private async Task<IReadOnlyList<FretCell>> BoxCellsAsync(
        PitchClass root,
        int boxIndex,
        TuningEntity tuning,
        CancellationToken cancellationToken)
    {
        var offsets = await LoadBoxAsync(boxIndex, cancellationToken).ConfigureAwait(false);
        var rootFret = NoteSpelling.RootFretOnLowE(root.Value);
        var shift = BoxOctaveShift(rootFret, offsets, tuning.FretCount);
        var cells = new List<FretCell>();
        foreach (var group in offsets.GroupBy(cell => cell.LowStringIndex).OrderBy(group => group.Key))
        {
            var ordered = group.OrderBy(cell => cell.SortOrder).ToArray();
            var stringIndex = ordered[0].StringIndex;
            foreach (var offset in ordered)
                AddCell(cells, stringIndex, rootFret + offset.FretOffset + shift, tuning.FretCount);
        }

        return cells;
    }

    private async Task<IReadOnlyList<FretCell>> ScaleBoxCellsAsync(
        PitchClass root,
        int boxIndex,
        ScaleEntity scale,
        TuningEntity tuning,
        CancellationToken cancellationToken)
    {
        var offsets = await LoadBoxAsync(boxIndex, cancellationToken).ConfigureAwait(false);
        var rootFret = NoteSpelling.RootFretOnLowE(root.Value);
        var shift = BoxOctaveShift(rootFret, offsets, tuning.FretCount);
        var pitchClasses = Harmony.PitchClassSet(root, scale.Steps.Select(step => step.SemitoneOffset).ToArray());
        var midiByString = tuning.Strings.ToDictionary(guitarString => guitarString.StringIndex, guitarString => guitarString.Midi);
        var cells = new List<FretCell>();

        foreach (var group in offsets.GroupBy(cell => cell.LowStringIndex).OrderBy(group => group.Key))
        {
            var ordered = group.OrderBy(cell => cell.SortOrder).ToArray();
            var stringIndex = ordered[0].StringIndex;
            if (!midiByString.TryGetValue(stringIndex, out var midi))
                continue;

            var min = ordered[0].FretOffset;
            var max = ordered[0].FretOffset;
            foreach (var offset in ordered)
            {
                if (offset.FretOffset < min)
                    min = offset.FretOffset;
                if (offset.FretOffset > max)
                    max = offset.FretOffset;
            }

            for (var semitone = min - 1; semitone <= max + 1; semitone++)
            {
                var fret = rootFret + semitone + shift;
                if ((uint)fret > (uint)tuning.FretCount)
                    continue;
                if (!pitchClasses.Contains(NoteSpelling.Wrap(midi + fret)))
                    continue;
                AddCell(cells, stringIndex, fret, tuning.FretCount);
            }
        }

        return cells;
    }

    private async Task<IReadOnlyList<PositionBoxCellEntity>> LoadBoxAsync(int boxIndex, CancellationToken cancellationToken)
    {
        var positionId = PositionIdForBox(boxIndex);
        var offsets = await repository.GetPositionBoxCellsAsync(positionId, cancellationToken).ConfigureAwait(false);
        if (offsets.Count > 0 || positionId == PositionIds.One)
            return offsets;

        return await repository.GetPositionBoxCellsAsync(PositionIds.One, cancellationToken).ConfigureAwait(false);
    }

    private static List<FretCell> NeckCells(PitchClass root, ScaleEntity scale, TuningEntity tuning)
    {
        var pitchClasses = Harmony.PitchClassSet(root, scale.Steps.Select(step => step.SemitoneOffset).ToArray());
        var cells = new List<FretCell>();
        foreach (var guitarString in tuning.Strings.OrderBy(item => item.StringIndex))
        {
            for (var fret = 0; fret <= tuning.FretCount; fret++)
            {
                if (pitchClasses.Contains(NoteSpelling.Wrap(guitarString.Midi + fret)))
                    cells.Add(new FretCell(guitarString.StringIndex, fret));
            }
        }

        return cells;
    }

    private static IReadOnlyList<TabEvent> BuildRun(
        ScaleEntity scale,
        PitchClass root,
        bool flat,
        RunDirection direction,
        IReadOnlyList<FretCell> cells,
        TuningEntity tuning)
    {
        var midiByString = tuning.Strings.ToDictionary(guitarString => guitarString.StringIndex, guitarString => guitarString.Midi);
        var events = new List<TabEvent>(cells.Count);
        foreach (var cell in cells)
        {
            var midi = midiByString[cell.StringIndex] + cell.Fret;
            var pitchClass = NoteSpelling.Wrap(midi);
            events.Add(new TabEvent(
                $"{cell.StringIndex}-{cell.Fret}",
                cell.StringIndex,
                cell.Fret,
                midi,
                new PitchClass(pitchClass),
                NoteSpelling.Name(pitchClass, flat),
                Harmony.DegreeAt(root, pitchClass, scale) ?? ""));
        }

        events.Sort(static (left, right) =>
        {
            var byMidi = left.Midi.CompareTo(right.Midi);
            if (byMidi != 0)
                return byMidi;
            var byString = right.StringIndex.CompareTo(left.StringIndex);
            if (byString != 0)
                return byString;
            return left.Fret.CompareTo(right.Fret);
        });

        var unique = new List<TabEvent>(events.Count);
        foreach (var tabEvent in events)
        {
            if (unique.Count > 0 && unique[^1].Midi == tabEvent.Midi)
                continue;
            unique.Add(tabEvent);
        }

        if (unique.Count == 0 || direction == RunDirection.Up)
            return unique;
        if (direction == RunDirection.Down)
            return [.. Enumerable.Reverse(unique)];

        var both = new List<TabEvent>((unique.Count * 2) - 1);
        both.AddRange(unique);
        for (var i = unique.Count - 2; i >= 0; i--)
            both.Add(unique[i]);
        return both;
    }

    private static int BoxOctaveShift(int rootFret, IReadOnlyList<PositionBoxCellEntity> offsets, int fretCount)
    {
        ReadOnlySpan<int> shifts = [0, 12, -12];
        foreach (var shift in shifts)
        {
            var fits = true;
            foreach (var offset in offsets)
            {
                var fret = rootFret + offset.FretOffset + shift;
                if ((uint)fret > (uint)fretCount)
                {
                    fits = false;
                    break;
                }
            }

            if (fits)
                return shift;
        }

        return 0;
    }

    private static void AddCell(List<FretCell> cells, int stringIndex, int fret, int fretCount)
    {
        if ((uint)fret > (uint)fretCount)
            return;
        foreach (var cell in cells)
        {
            if (cell.StringIndex == stringIndex && cell.Fret == fret)
                return;
        }

        cells.Add(new FretCell(stringIndex, fret));
    }

    private static string PositionIdForBox(int boxIndex) =>
        boxIndex is >= 0 and <= 4
            ? (boxIndex + 1).ToString(CultureInfo.InvariantCulture)
            : PositionIds.One;

    private static int BoxIndex(string positionId) =>
        int.TryParse(positionId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number - 1
            : 0;

    private static int MajorPentatonicBoxIndex(string positionId)
    {
        if (!int.TryParse(positionId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return 0;
        var index = number % 5;
        return index < 0 ? index + 5 : index;
    }
}
