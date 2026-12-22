using Gamma.Core.Theory;
using Gamma.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data;

public sealed partial class TheoryRepository
{
    public Task SaveExerciseAsync(ExerciseEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentException.ThrowIfNullOrWhiteSpace(edit.ScaleId);
        if (edit.Overrides.Any(o => o.ScaleId != edit.ScaleId) ||
            edit.Tab is { } tab && tab.ScaleId != edit.ScaleId)
            throw new ArgumentException("Изменения относятся к разным гаммам.", nameof(edit));

        return InTransactionAsync(async token =>
        {
            if (edit.Text is not null)
                await UpdateScaleTextAsync(edit.ScaleId, edit.Text, token).ConfigureAwait(false);
            if (edit.Formula is not null)
                await ReplaceScaleStepsAsync(edit.ScaleId, edit.Formula, token).ConfigureAwait(false);
            foreach (var item in edit.Overrides)
                await UpsertFretOverrideAsync(item, token).ConfigureAwait(false);
            if (edit.Tab is not null)
                await SaveCustomTabAsync(edit.Tab, token).ConfigureAwait(false);
            foreach (var lesson in edit.Lessons)
                await UpdateLessonAsync(lesson.Id, lesson.Title, lesson.Body, token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task UpdateScaleTextAsync(string scaleId, ScaleTextUpdate update, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentNullException.ThrowIfNull(update);
        return InTransactionAsync(async token =>
        {
            var id = await RequireScaleIdAsync(scaleId, token).ConfigureAwait(false);
            var scale = await context.Scales.FirstOrDefaultAsync(item => item.Id == id, token).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Scale '{scaleId}' was not found.");
            scale.NameRu = update.NameRu;
            scale.NameEn = update.NameEn;
            scale.Character = update.Character;
            scale.GuitarUse = update.GuitarUse;
            scale.Source = update.Source;
            scale.RelativeHintTemplate = update.RelativeHintTemplate;
            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task UpdateScaleStepAsync(
        string scaleId,
        int stepOrder,
        int semitoneOffset,
        string degreeLabel,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(degreeLabel);
        return InTransactionAsync(async token =>
        {
            var id = await RequireScaleIdAsync(scaleId, token).ConfigureAwait(false);
            var step = await context.ScaleSteps
                .FirstOrDefaultAsync(item => item.ScaleId == id && item.StepOrder == stepOrder, token)
                .ConfigureAwait(false);
            if (step is null)
                throw new InvalidOperationException($"Scale '{scaleId}' has no step {stepOrder}.");

            step.SemitoneOffset = semitoneOffset;
            step.DegreeLabel = degreeLabel;
            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task ReplaceScaleStepsAsync(
        string scaleId,
        IReadOnlyList<ScaleStepWrite> steps,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentNullException.ThrowIfNull(steps);
        foreach (var step in steps)
            ArgumentException.ThrowIfNullOrWhiteSpace(step.DegreeLabel);

        return InTransactionAsync(async token =>
        {
            var id = await RequireScaleIdAsync(scaleId, token).ConfigureAwait(false);
            var existing = await context.ScaleSteps.Where(step => step.ScaleId == id).ToListAsync(token).ConfigureAwait(false);
            context.ScaleSteps.RemoveRange(existing);
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            for (var index = 0; index < steps.Count; index++)
            {
                var step = steps[index];
                context.ScaleSteps.Add(new ScaleStepRow
                {
                    ScaleId = id,
                    StepOrder = index,
                    SemitoneOffset = step.SemitoneOffset,
                    DegreeLabel = step.DegreeLabel,
                });
            }

            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task UpdateLessonAsync(string lessonId, string title, string body, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lessonId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(body);
        return InTransactionAsync(async token =>
        {
            var lesson = await context.Lessons.FirstOrDefaultAsync(item => item.Id == lessonId, token).ConfigureAwait(false);
            if (lesson is null)
                throw new InvalidOperationException($"Lesson '{lessonId}' was not found.");

            lesson.Title = title;
            lesson.Body = body;
            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task UpdateUserSettingAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        return InTransactionAsync(async token =>
        {
            var setting = await context.UserSettings.FirstOrDefaultAsync(item => item.Key == key, token).ConfigureAwait(false);
            if (setting is null)
            {
                context.UserSettings.Add(new UserSettingRow { Key = key, Value = value });
            }
            else
            {
                setting.Value = value;
            }

            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken);
    }

    public async Task<FretOverrideEntity> UpsertFretOverrideAsync(
        FretOverrideWrite write,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentException.ThrowIfNullOrWhiteSpace(write.ScaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(write.PositionId);
        FretOverrideRow? saved = null;
        await InTransactionAsync(async token =>
        {
            var scaleId = await RequireScaleIdAsync(write.ScaleId, token).ConfigureAwait(false);
            if (write.Id is long existingId)
            {
                saved = await context.FretOverrides.FirstOrDefaultAsync(item => item.Id == existingId, token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"Fret override {existingId} was not found.");
                ApplyOverride(saved, scaleId, write);
            }
            else
            {
                saved = new FretOverrideRow();
                ApplyOverride(saved, scaleId, write);
                context.FretOverrides.Add(saved);
            }

            await context.SaveChangesAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return saved is null
            ? throw new InvalidOperationException("Fret override was not saved.")
            : MapOverride(saved);
    }

    public async Task<CustomTabSequenceEntity> SaveCustomTabAsync(
        CustomTabWrite write,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(write.Steps);
        ArgumentException.ThrowIfNullOrWhiteSpace(write.ScaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(write.PositionId);
        if (write.Steps.Any(s => s.Fret is < 0 or > Fretboard.FretCount ||
                s.StringIndex is < 0 or > 5 || s.Finger is < 1 or > 4 || (s.Fret == 0 && s.Finger != null)))
            throw new ArgumentException("Проверьте струну, лад и палец.", nameof(write));
        CustomTabSequenceEntity? saved = null;
        await InTransactionAsync(async token =>
        {
            var scaleId = await RequireScaleIdAsync(write.ScaleId, token).ConfigureAwait(false);
            var rootKey = write.RootId ?? "";
            var sequence = await context.CustomTabSequences
                .Include(item => item.Steps)
                .FirstOrDefaultAsync(
                    item => item.ScaleId == scaleId && item.PositionId == write.PositionId && (item.RootId ?? "") == rootKey,
                    token)
                .ConfigureAwait(false);
            if (sequence is null)
            {
                sequence = new CustomTabSequenceRow
                {
                    ScaleId = scaleId,
                    PositionId = write.PositionId,
                    RootId = write.RootId,
                };
                context.CustomTabSequences.Add(sequence);
            }
            else
            {
                context.CustomTabSteps.RemoveRange(sequence.Steps);
                await context.SaveChangesAsync(token).ConfigureAwait(false);
            }

            foreach (var step in write.Steps)
            {
                sequence.Steps.Add(new CustomTabStepRow
                {
                    StepOrder = step.StepOrder,
                    StringIndex = step.StringIndex,
                    Fret = step.Fret,
                    Duration = step.Duration,
                    Finger = step.Finger,
                });
            }

            await context.SaveChangesAsync(token).ConfigureAwait(false);
            var steps = await LoadTabStepsAsync(sequence.Id, token).ConfigureAwait(false);
            saved = new CustomTabSequenceEntity(sequence.Id, scaleId, write.PositionId, write.RootId, steps);
        }, cancellationToken).ConfigureAwait(false);

        return saved ?? throw new InvalidOperationException("Custom tab was not saved.");
    }

    public async Task<CustomTabStepEntity> UpdateCustomTabStepAsync(
        long stepId,
        int stringIndex,
        int fret,
        string? duration,
        CancellationToken cancellationToken = default)
    {
        CustomTabStepEntity? saved = null;
        await InTransactionAsync(async token =>
        {
            var step = await context.CustomTabSteps.FirstOrDefaultAsync(item => item.Id == stepId, token).ConfigureAwait(false);
            if (step is null)
                throw new InvalidOperationException($"Tab step {stepId} was not found.");

            step.StringIndex = stringIndex;
            step.Fret = fret;
            step.Duration = duration;
            await context.SaveChangesAsync(token).ConfigureAwait(false);
            saved = MapTabStep(step);
        }, cancellationToken).ConfigureAwait(false);

        return saved ?? throw new InvalidOperationException($"Tab step {stepId} was not found.");
    }

    private async Task InTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        // The serialized session may already be saving all parts of one draft.
        if (context.Database.CurrentTransaction is not null)
        {
            await action(cancellationToken).ConfigureAwait(false);
            return;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await action(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // A rollback does not revert EF's tracked entities in this long-lived session.
            context.ChangeTracker.Clear();
        }
    }

    private static void ApplyOverride(FretOverrideRow row, string scaleId, FretOverrideWrite write)
    {
        row.ScaleId = scaleId;
        row.PositionId = write.PositionId;
        row.RootId = write.RootId;
        row.StringIndex = write.StringIndex;
        row.Fret = write.Fret;
        row.FretOffset = write.FretOffset;
        row.IsEnabled = write.IsEnabled;
        row.Finger = write.Finger;
        row.Accent = write.Accent;
    }
}
