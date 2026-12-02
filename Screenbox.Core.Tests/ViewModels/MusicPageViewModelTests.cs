using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

public sealed partial class MusicPageViewModelTests
{
    private sealed partial class Coordinator : ILibraryCoordinator
    {
        public List<bool> CacheRequests { get; } = [];
        public TaskCompletionSource? Pending { get; set; }
        public Task EnsureWatchingAsync() => Task.CompletedTask;
        public Task RefreshWatchersAsync() => Task.CompletedTask;
        public Task FetchMusicAsync(bool useCache = true)
        {
            CacheRequests.Add(useCache);
            return Pending?.Task ?? Task.CompletedTask;
        }
        public Task FetchVideosAsync(bool useCache = true) => Task.CompletedTask;
        public void Dispose() { }
    }

    [Test]
    public async Task RefreshAsync_BypassesCacheOnEveryReturnToMusic()
    {
        var coordinator = new Coordinator();
        var viewModel = new MusicPageViewModel(new LibraryContext(), coordinator,
            NullLogger<MusicPageViewModel>.Instance);
        await viewModel.RefreshAsync();
        await viewModel.RefreshAsync();
        await Assert.That(coordinator.CacheRequests.Count).IsEqualTo(2);
        await Assert.That(coordinator.CacheRequests.All(useCache => !useCache)).IsTrue();
    }

    [Test]
    public async Task RefreshAsync_OverlappingActivationDoesNotCancelDiscovery()
    {
        var coordinator = new Coordinator { Pending = new TaskCompletionSource() };
        var viewModel = new MusicPageViewModel(new LibraryContext(), coordinator,
            NullLogger<MusicPageViewModel>.Instance);
        Task first = viewModel.RefreshAsync();
        await viewModel.RefreshAsync();
        coordinator.Pending.SetResult();
        await first;
        await Assert.That(coordinator.CacheRequests.Count).IsEqualTo(1);
        await Assert.That(coordinator.CacheRequests[0]).IsFalse();
    }
}