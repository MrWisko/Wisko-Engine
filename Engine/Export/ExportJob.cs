namespace Wisko.Engine.Export;

/// <summary>What an <see cref="ExportJob"/> does: checks the project only, or makes the game.</summary>
public enum ExportJobKind
{
    Validate,
    Export
}

/// <summary>
/// One validation or export running on a background thread, so the editor keeps drawing and answering while it works.
/// The editor reads <see cref="Progress"/> every frame and the outcome once <see cref="IsRunning"/>
/// is false. <see cref="Cancel"/> asks the exporter to stop at its next check: a cancelled export leaves the earlier
/// export (if any) as it was and removes its unfinished files. Nothing here touches the editor's state.
/// </summary>
public sealed class ExportJob : IDisposable
{
    private readonly CancellationTokenSource _cancel = new();
    private readonly Task _task;
    private volatile ExportProgress _progress;
    private volatile bool _running = true;

    private ExportJob(ExportJobKind kind, string projectFolder, ExportSettings settings, bool replaceExisting, ExportEnvironment? environment)
    {
        Kind = kind;
        ProjectFolder = projectFolder;
        Settings = settings;
        ReplaceExisting = replaceExisting;
        Started = DateTime.Now;
        _progress = new ExportProgress(kind == ExportJobKind.Validate ? "Checking the project" : "Starting", 0d);
        _task = Task.Factory.StartNew(() => Work(environment), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Checks <paramref name="projectFolder"/> with <paramref name="settings"/> (nothing is written).</summary>
    public static ExportJob StartValidation(string projectFolder, ExportSettings settings, bool replaceExisting, ExportEnvironment? environment = null) =>
        new(ExportJobKind.Validate, projectFolder, settings, replaceExisting, environment);

    /// <summary>Exports the project as <paramref name="settings"/> describe.</summary>
    public static ExportJob StartExport(string projectFolder, ExportSettings settings, bool replaceExisting, ExportEnvironment? environment = null) =>
        new(ExportJobKind.Export, projectFolder, settings, replaceExisting, environment);

    public ExportJobKind Kind { get; }

    public string ProjectFolder { get; }

    /// <summary>The settings the job runs with (a copy: later edits in the editor do not change a running job).</summary>
    public ExportSettings Settings { get; }

    public bool ReplaceExisting { get; }

    public DateTime Started { get; }

    /// <summary>The latest step and how far the whole job is (0-1).</summary>
    public ExportProgress Progress => _progress;

    public bool IsRunning => _running;

    public bool CancelRequested => _cancel.IsCancellationRequested;

    /// <summary>A validation job's outcome (also an export's own check, through <see cref="Result"/>).</summary>
    public ExportValidation? Validation { get; private set; }

    /// <summary>An export job's outcome; null for a validation job.</summary>
    public ExportResult? Result { get; private set; }

    /// <summary>An unexpected failure of the job itself (the exporter reports its own failures in <see cref="Result"/>).</summary>
    public string? Crash { get; private set; }

    public TimeSpan Elapsed => DateTime.Now - Started;

    /// <summary>Asks the job to stop; it ends at the exporter's next check (the earlier export is kept).</summary>
    public void Cancel()
    {
        if (_running)
        {
            _cancel.Cancel();
        }
    }

    /// <summary>Waits up to <paramref name="timeout"/> for the job to end; true when it has.</summary>
    public bool Wait(TimeSpan timeout)
    {
        try
        {
            return _task.Wait(timeout);
        }
        catch (AggregateException)
        {
            return true;
        }
    }

    public void Dispose()
    {
        if (_running)
        {
            _cancel.Cancel();
            Wait(TimeSpan.FromSeconds(15));
        }

        if (!_running)
        {
            _cancel.Dispose();
        }
    }

    private void Work(ExportEnvironment? environment)
    {
        try
        {
            if (Kind == ExportJobKind.Validate)
            {
                Validation = ExportValidator.Validate(ProjectFolder, Settings, environment ?? ExportEnvironment.Current(), ReplaceExisting, _cancel.Token);
                _progress = new ExportProgress("Checked", 1d);
            }
            else
            {
                var exporter = new GameExporter(environment ?? ExportEnvironment.Current(), progress => _progress = progress);
                Result = exporter.Export(new ExportRequest(ProjectFolder, Settings, ReplaceExisting), _cancel.Token);
                Validation = Result.Validation;
            }
        }
        catch (OperationCanceledException)
        {
            if (Kind == ExportJobKind.Export)
            {
                Result = new ExportResult { Cancelled = true, Failure = "The export was cancelled." };
            }
        }
        catch (Exception ex)
        {
            Crash = $"{ex.GetType().Name}: {ExportValidator.ScrubLocalPaths(ex.Message)}";
            Console.WriteLine($"[Export] The {(Kind == ExportJobKind.Validate ? "validation" : "export")} failed unexpectedly: {ex}");
        }
        finally
        {
            _running = false;
        }
    }
}
