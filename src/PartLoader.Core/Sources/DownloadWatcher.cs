namespace PartLoader.Core.Sources;

/// <summary>Reports Altium libraries as soon as the browser has finished downloading them. Files already there are ignored.</summary>
public sealed class DownloadWatcher : IDisposable
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10), Pause = TimeSpan.FromMilliseconds(300);
    readonly FileSystemWatcher watcher;
    readonly HashSet<string> reported = new(StringComparer.OrdinalIgnoreCase);
    readonly CancellationTokenSource stop = new();

    /// <summary>Raised once per download, on a background thread.</summary>
    public event Action<string>? Found;

    public DownloadWatcher(string folder)
    {
        if (!Directory.Exists(folder)) throw new PartException(T("The downloads folder was not found: ", "Không tìm thấy thư mục tải về: ") + folder);
        watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        watcher.Created += (_, e) => Check(e.FullPath);
        watcher.Changed += (_, e) => Check(e.FullPath);
        watcher.Renamed += (_, e) => Check(e.FullPath); // browsers rename the file when it is complete
        watcher.EnableRaisingEvents = true;
    }

    async void Check(string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is not (".zip" or ".intlib")) return;
        try
        {
            for (var end = DateTime.UtcNow + Patience; DateTime.UtcNow < end; await Task.Delay(Pause, stop.Token).ConfigureAwait(false))
            {
                if (!LibraryFile.HasLibrary(file)) continue;
                var info = new FileInfo(file);
                bool first;
                lock (reported) first = reported.Add($"{file}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
                if (first) Found?.Invoke(file);
                return;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException) { }
    }

    public void Dispose() { stop.Cancel(); watcher.Dispose(); }
}
