using System.Reactive.Linq;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class PositionWorkspaceViewModel : ViewModelBase, IDisposable
{
    private readonly TheoryGateway gateway;
    private readonly IDisposable notesSubscription;
    private readonly string positionId;
    private readonly PitchClass rootPitch;
    private readonly Dictionary<int, int> openMidi;
    private readonly List<FretOverrideEntity> overrides;
    private bool isEditMode;
    private string statusMessage = "";
    private ScaleEntity scale;

    public PositionWorkspaceViewModel(
        TheoryGateway gateway,
        ScaleEntity scale,
        string positionId,
        PitchClass rootPitch,
        TuningEntity tuning,
        IReadOnlyList<FretOverrideEntity> fretOverrides,
        FretboardViewModel fretboard,
        TabStaffViewModel tab,
        KnowledgeViewModel knowledge,
        TheoryEditorViewModel theory,
        NoteAtlasViewModel atlas)
    {
        this.gateway = gateway;
        this.scale = scale;
        this.positionId = positionId;
        this.rootPitch = rootPitch;
        openMidi = tuning.Strings.ToDictionary(item => item.StringIndex, item => item.Midi);
        overrides = [.. fretOverrides];
        Fretboard = fretboard;
        Tab = tab;
        Knowledge = knowledge;
        Theory = theory;
        Atlas = atlas;
        Fretboard.OnActivate = ToggleFretAsync;
        notesSubscription = Tab.WhenAnyValue(x => x.Notes)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(Notes)));
    }

    public void Dispose() => notesSubscription.Dispose();

    public FretboardViewModel Fretboard { get; }

    public TabStaffViewModel Tab { get; }

    public KnowledgeViewModel Knowledge { get; }

    public TheoryEditorViewModel Theory { get; }

    public NoteAtlasViewModel Atlas { get; }

    public IReadOnlyList<PlaybackNote> Notes => Tab.Notes;

    public bool IsEditMode
    {
        get => isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref isEditMode, value);
            Fretboard.IsEditMode = value;
            Tab.IsEditMode = value;
            Knowledge.IsEditMode = value;
            Theory.IsEditMode = value;
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set => this.RaiseAndSetIfChanged(ref statusMessage, value);
    }

    public void ApplyScale(ScaleEntity updated)
    {
        scale = updated;
        Knowledge.RefreshSummary(updated);
        Theory.Refresh(updated);
        Fretboard.RefreshDegrees(updated);
        Tab.RefreshDegrees(updated);
    }

    public void Highlight(int index)
    {
        var notes = Tab.Notes;
        if (index < 0 || index >= notes.Count)
        {
            Fretboard.ClearHighlight();
            Tab.SetCurrentIndex(-1);
            return;
        }

        var note = notes[index];
        Fretboard.Highlight(note.StringIndex, note.Fret);
        Tab.SetCurrentIndex(index);
    }

    private async Task ToggleFretAsync(FretCellViewModel cell)
    {
        if (!IsEditMode)
        {
            if (cell.IsInScale || cell.IsGhost)
                await FretboardPreview(cell.Midi).ConfigureAwait(false);
            return;
        }

        var enable = !cell.IsInScale;
        if (!openMidi.TryGetValue(cell.StringIndex, out var open))
            return;

        var offset = cell.Fret - NoteSpelling.Wrap(rootPitch.Value - NoteSpelling.Wrap(open));
        var match = FindOverride(cell.StringIndex, cell.Fret, offset);
        var write = match is null
            ? new FretOverrideWrite(null, scale.Id, positionId, null, cell.StringIndex, null, offset, enable, null, false)
            : match.RootId is null
                ? new FretOverrideWrite(match.Id, scale.Id, positionId, null, cell.StringIndex, null, offset, enable, match.Finger, match.Accent)
                : new FretOverrideWrite(match.Id, scale.Id, positionId, match.RootId, cell.StringIndex, match.Fret, match.FretOffset, enable, match.Finger, match.Accent);

        try
        {
            FretOverrideEntity? saved = null;
            await gateway.WriteAsync(async (session, token) =>
            {
                saved = await session.Repository.UpsertFretOverrideAsync(write, token).ConfigureAwait(false);
            }, CancellationToken.None).ConfigureAwait(false);

            if (saved is null)
                return;

            overrides.RemoveAll(item => item.Id == saved.Id);
            overrides.Add(saved);
            var refreshTab = !Tab.IsCustom && Tab.LoadGenerated is not null;
            IReadOnlyList<TabEvent>? generated = null;
            if (refreshTab)
                generated = await Tab.LoadGenerated!(CancellationToken.None).ConfigureAwait(false);

            UiThread.Run(() =>
            {
                cell.ApplyState(enable, Fretboard.UseDegrees);
                if (generated is not null)
                    Tab.ShowGenerated(generated);
                Fretboard.StatusMessage = enable ? "Нота записана в базу." : "Нота убрана из позиции.";
                StatusMessage = Fretboard.StatusMessage;
            });
        }
        catch (Exception ex)
        {
            UiThread.Run(() =>
            {
                Fretboard.StatusMessage = "Не удалось сохранить клетку грифа. " + ex.Message;
                StatusMessage = Fretboard.StatusMessage;
            });
        }
    }

    private Task FretboardPreview(int midi) =>
        preview is null ? Task.CompletedTask : preview(midi);

    public Func<int, Task>? preview { get; set; }

    private FretOverrideEntity? FindOverride(int stringIndex, int fret, int offset)
    {
        FretOverrideEntity? global = null;
        FretOverrideEntity? specific = null;
        foreach (var item in overrides)
        {
            if (item.StringIndex != stringIndex)
                continue;
            var same = item.Fret is int absolute && absolute == fret
                || item.FretOffset is int stored && stored == offset;
            if (!same)
                continue;
            if (item.RootId is null)
                global = item;
            else
                specific = item;
        }

        return specific ?? global;
    }
}
