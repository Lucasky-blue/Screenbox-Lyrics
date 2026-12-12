using System.Collections.Specialized;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Core.Tests.ViewModels;

public sealed partial class FolderViewPageViewModelTests
{
    private sealed class Navigation : INavigationService
    {
        public event EventHandler? Navigated { add { } remove { } }
        public void Navigate(Type type, object? parameter = null) { }
        public void NavigateChild(Type parent, Type target, object? parameter = null) { }
        public void NavigateExisting(Type type, object? parameter = null) { }
        public bool TryGetPageType(Type type, out Type page) { page = type; return false; }
    }

    private sealed partial class Sync : ILocalMediaSyncService
    {
        private readonly LocalMediaSyncService _inner = new();
        public int WatchCount { get; private set; }
        public int DisposeCount { get; private set; }
        public int InspectCount { get; private set; }
        public List<Action> Notifications { get; } = [];
        public TaskCompletionSource? Block { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null)
        {
            InspectCount++;
            if (Block is { } block)
            {
                Entered.TrySetResult();
                await block.Task;
            }
            return await _inner.InspectAsync(location, token);
        }
        public IDisposable Watch(IEnumerable<string> locations, Action changed)
        {
            WatchCount++;
            Notifications.Add(changed);
            return new Subscription(this);
        }
        private sealed partial class Subscription(Sync owner) : IDisposable
        {
            public void Dispose() => owner.DisposeCount++;
        }
    }

    private static FolderViewPageViewModel Create(Sync sync)
    {
        var files = new FilesService(NullLogger<FilesService>.Instance);
        var factory = new MediaViewModelFactory(new MediaSourceFactory(files), new LibraryContext());
        var storage = new StorageItemViewModelFactory(files, new TestMetadataService(), factory,
            NullLogger<StorageItemViewModel>.Instance);
        return new FolderViewPageViewModel(files, new Navigation(), storage, sync);
    }

    // These tests use WinRT storage and a dispatcher, but do not instantiate XAML types.
    private static Task OnDispatcherAsync(Func<Task> action) => DispatcherQueueTestHelper.RunAsync(action);

    [Test]
    public Task Navigation_ShowsAllPagesBeforeFileInspectionCompletes() => OnDispatcherAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        for (int i = 0; i < 65; i++)
            await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, $"video-{i:D3}.mp4"), "fixture");
        var sync = new Sync { Block = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var vm = Create(sync);
        Task? navigation = null;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long? firstVisible = null;
            vm.Items.CollectionChanged += (_, _) =>
            {
                if (vm.Items.Count > 0) firstVisible ??= clock.ElapsedMilliseconds;
            };
            navigation = vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath) });
            await sync.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Console.WriteLine($"Folder first visible: {firstVisible} ms; visible before inspection completes: {vm.Items.Count}/65");
            await Assert.That(vm.Items.Count).IsEqualTo(65);
            await Assert.That(navigation.IsCompleted).IsFalse();
            sync.Block.TrySetResult();
            await navigation;
            await Assert.That(vm.Items.Count).IsEqualTo(65);
            await Assert.That(vm.Items.Select(item => item.Path).Distinct().Count()).IsEqualTo(65);
        }
        finally
        {
            sync.Block.TrySetResult();
            if (navigation is not null) await navigation;
            vm.OnNavigatedFrom();
        }
    });

    [Test]
    public Task RefreshAsync_UnchangedSnapshotPreservesItemsAndSubscriptions() => OnDispatcherAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "video.mp4"), "fixture");
        Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "folder"));
        var sync = new Sync();
        var vm = Create(sync);
        try
        {
            await vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath) });
            var original = vm.Items.ToArray();
            var changes = new List<NotifyCollectionChangedEventArgs>();
            vm.Items.CollectionChanged += (_, e) => changes.Add(e);
            for (int i = 0; i < 4; i++) await vm.RefreshAsync();
            await Assert.That(vm.Items.SequenceEqual(original)).IsTrue();
            await Assert.That(changes.Count).IsEqualTo(0);
            await Assert.That(sync.WatchCount).IsEqualTo(1);
            await Assert.That(sync.DisposeCount).IsEqualTo(0);
            await Assert.That(vm.IsLoading).IsFalse();
        }
        finally { vm.OnNavigatedFrom(); }
        await Assert.That(sync.DisposeCount).IsEqualTo(1);
    });

    [Test]
    public Task RefreshAsync_AddDeleteUpdatesOnlyAffectedItemsWithoutReset() => OnDispatcherAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        string first = Path.Combine(fixture.DirectoryPath, "first.mp4");
        string second = Path.Combine(fixture.DirectoryPath, "second.mp4");
        await File.WriteAllTextAsync(first, "fixture");
        var vm = Create(new Sync());
        try
        {
            await vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath) });
            var retained = vm.Items.Single();
            var changes = new List<NotifyCollectionChangedAction>();
            vm.Items.CollectionChanged += (_, e) => changes.Add(e.Action);
            await File.WriteAllTextAsync(second, "fixture");
            await vm.RefreshAsync();
            await Assert.That(vm.Items.Count).IsEqualTo(2);
            await Assert.That(vm.Items.Contains(retained)).IsTrue();
            File.Delete(second);
            await vm.RefreshAsync();
            await Assert.That(vm.Items.Single()).IsSameReferenceAs(retained);
            await Assert.That(changes.Contains(NotifyCollectionChangedAction.Reset)).IsFalse();
            await Assert.That(changes.Count).IsEqualTo(2);
        }
        finally { vm.OnNavigatedFrom(); }
    });

    [Test]
    public Task RefreshAsync_ConcurrentRequestsShareOnePendingScan() => OnDispatcherAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "video.mp4"), "fixture");
        var sync = new Sync();
        var vm = Create(sync);
        try
        {
            await vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath) });
            int before = sync.InspectCount;
            sync.Block = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task running = vm.RefreshAsync();
            await sync.Entered.Task;
            Task[] pending = Enumerable.Range(0, 20).Select(_ => vm.RefreshAsync()).ToArray();
            await Assert.That(pending.All(task => ReferenceEquals(task, running))).IsTrue();
            sync.Block.SetResult();
            await running;
            await Assert.That(sync.InspectCount - before).IsEqualTo(2);
            await Assert.That(sync.WatchCount).IsEqualTo(1);
        }
        finally { sync.Block?.TrySetResult(); vm.OnNavigatedFrom(); }
    });

    [Test]
    public Task Notifications_DebounceWithoutRepeatingWhenIdle() => OnDispatcherAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "video.mp4"), "fixture");
        var sync = new Sync();
        var vm = Create(sync);
        try
        {
            await vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath) });
            await Task.Delay(1200); // Allow initial Windows query notifications to settle.
            var original = vm.Items.Single();
            int changes = 0;
            vm.Items.CollectionChanged += (_, _) => changes++;
            for (int i = 0; i < 20; i++) sync.Notifications.Single()();
            await Task.Delay(1200);
            int after = sync.InspectCount;
            await Task.Delay(2200);
            await Assert.That(sync.InspectCount).IsEqualTo(after);
            await Assert.That(changes).IsEqualTo(0);
            await Assert.That(vm.Items.Single()).IsSameReferenceAs(original);
            await Assert.That(sync.WatchCount).IsEqualTo(1);
        }
        finally { vm.OnNavigatedFrom(); }
    });

    [Test]
    public Task Navigation_RejectsOldScanAndDisposedWatcherNotifications() => OnDispatcherAsync(async () =>
    {
        using var first = new TestDirectoryFixture();
        using var second = new TestDirectoryFixture();
        await File.WriteAllTextAsync(Path.Combine(first.DirectoryPath, "old.mp4"), "fixture");
        await File.WriteAllTextAsync(Path.Combine(second.DirectoryPath, "new.mp4"), "fixture");
        var sync = new Sync();
        var vm = Create(sync);
        try
        {
            await vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(first.DirectoryPath) });
            sync.Block = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task old = vm.RefreshAsync();
            await sync.Entered.Task;
            Task navigation = vm.OnNavigatedTo(new[] { await StorageFolder.GetFolderFromPathAsync(second.DirectoryPath) });
            sync.Block.SetResult();
            await Task.WhenAll(old, navigation);
            await Assert.That(vm.Items.Single().Path).IsEqualTo(Path.Combine(second.DirectoryPath, "new.mp4"));
            // Windows can deliver the initial query notification after two seconds.
            // Let it settle before attributing a refresh to the disposed watcher.
            await Task.Delay(3000);
            int before = sync.InspectCount;
            sync.Notifications[0]();
            await Task.Delay(1200);
            await Assert.That(sync.InspectCount).IsEqualTo(before);
            await Assert.That(sync.WatchCount).IsEqualTo(2);
            await Assert.That(sync.DisposeCount).IsEqualTo(1);
        }
        finally { sync.Block?.TrySetResult(); vm.OnNavigatedFrom(); }
    });
}