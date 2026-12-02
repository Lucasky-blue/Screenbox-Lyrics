using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.AccessCache;
using Screenbox.Core.Helpers;
using FileAttributes = System.IO.FileAttributes;

namespace Screenbox.Core.Services;

/// <summary>Bounded file probes and OS notifications, with no background disk scans.</summary>
public sealed partial class LocalMediaSyncService : ILocalMediaSyncService
{
    /// <inheritdoc/>
    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    public async Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null)
    {
        LocalMediaSnapshot snapshot = await Task.Run(() => Inspect(location));
        if (snapshot.Availability != LocalMediaAvailability.Unavailable) return snapshot;
        // File pickers can grant brokered access without granting Win32 access to the path.
        try
        {
            IStorageItem? item = null;
            if (!string.IsNullOrEmpty(token))
            {
                if (StorageApplicationPermissions.MostRecentlyUsedList.ContainsItem(token))
                    item = await StorageApplicationPermissions.MostRecentlyUsedList.GetItemAsync(token);
                else if (StorageApplicationPermissions.FutureAccessList.ContainsItem(token))
                    item = await StorageApplicationPermissions.FutureAccessList.GetItemAsync(token);
            }
            if (item is null && GetLocalPath(location) is { } path)
                item = await StorageFile.GetFileFromPathAsync(path);
            if (item is not null)
            {
                var properties = await item.GetBasicPropertiesAsync();
                return new(LocalMediaAvailability.Available, properties.DateModified, (long)properties.Size);
            }
        }
        catch (Exception)
        {
            // A broker failure still does not establish that a file was deleted.
        }
        return snapshot;
    }

    private static string? GetLocalPath(string location)
    {
        if (Uri.TryCreate(location, UriKind.Absolute, out Uri? uri))
            return uri.IsFile ? uri.LocalPath : null;
        return Path.IsPathFullyQualified(location) ? location : null;
    }

    private static LocalMediaSnapshot Inspect(string location)
    {
        string? path = GetLocalPath(location);
        if (path is null) return new(LocalMediaAvailability.NotLocal);
        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.Directory) != 0)
                return new(LocalMediaAvailability.Available, Directory.GetLastWriteTimeUtc(path));
            var info = new FileInfo(path);
            return new(LocalMediaAvailability.Available, info.LastWriteTimeUtc, info.Length);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // A missing drive/share is unavailable, not proof that a file was deleted.
            try
            {
                // Require the immediate parent to be reachable too. A missing ancestor may
                // be an offline mount/junction; it is not safe to erase tracking information.
                File.GetAttributes(Path.GetDirectoryName(path)!);
                return new(LocalMediaAvailability.Missing);
            }
            catch (Exception rootError) when (rootError is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return new(LocalMediaAvailability.Unavailable);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(LocalMediaAvailability.Unavailable);
        }
    }

    /// <inheritdoc/>
    public IDisposable Watch(IEnumerable<string> locations, Action changed)
        => WatchCore(locations, changed, false);

    /// <inheritdoc/>
    public IDisposable WatchLibrary(IEnumerable<string> folders, Action changed)
        => WatchCore(folders, changed, true);

    private static IDisposable WatchCore(IEnumerable<string> locations, Action changed, bool recursive)
    {
        var watchers = new List<FileSystemWatcher>();
        // Watching parents also detects a watched file/folder being renamed or deleted.
        var directories = new Dictionary<string, HashSet<string>?>(StringComparer.OrdinalIgnoreCase);
        foreach (string location in locations.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string? path = GetLocalPath(location);
            if (path is null) continue;
            if (Directory.Exists(path)) directories[path] = null;
            if (Path.GetDirectoryName(path) is { Length: > 0 } parent)
            {
                if (!directories.TryGetValue(parent, out var targets))
                    directories[parent] = targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                targets?.Add(path);
            }
        }
        foreach (var (directory, targets) in directories)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(directory)
                {
                    // Parent watches only observe the selected target, never the whole drive.
                    IncludeSubdirectories = recursive && targets is null,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                FileSystemEventHandler onChanged = (_, args) =>
                {
                    if (targets is null || targets.Contains(args.FullPath)) changed();
                };
                watcher.Changed += onChanged;
                watcher.Created += onChanged;
                watcher.Deleted += onChanged;
                watcher.Renamed += (_, args) =>
                {
                    if (targets is null || targets.Contains(args.FullPath) || targets.Contains(args.OldFullPath)) changed();
                };
                watcher.Error += (_, _) => changed();
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
            }
        }
        return new Subscription(watchers);
    }

    private sealed partial class Subscription(List<FileSystemWatcher> watchers) : IDisposable
    {
        public void Dispose()
        {
            foreach (FileSystemWatcher watcher in watchers) watcher.Dispose();
            watchers.Clear();
        }
    }
}