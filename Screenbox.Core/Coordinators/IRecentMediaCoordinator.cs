using System.Threading.Tasks;

namespace Screenbox.Core.Coordinators;

/// <summary>
/// Coordinates the lifecycle, library linking, and persistence of Recent Media entries.
/// </summary>
public interface IRecentMediaCoordinator
{
    /// <summary>
    /// Loads recent media entries from persistent storage into <see cref="Contexts.RecentContext"/>.
    /// </summary>
    /// <param name="forceReload">
    /// <see langword="true"/> to bypass the cached loaded state and reload entries from storage.
    /// </param>
    Task LoadAsync(bool forceReload = false);

    /// <summary>
    /// Loads metadata details for single media items in the recent media list.
    /// </summary>
    Task LoadDetailsAsync();

    /// <summary>Reconciles local entries with disk, retaining unavailable storage for recovery.</summary>
    Task SynchronizeAsync();

    /// <summary>Observes imported locations only while their view is loaded.</summary>
    void StartWatching();

    /// <summary>Releases OS subscriptions and pending refresh callbacks.</summary>
    void StopWatching();

    /// <summary>
    /// Removes a single recent entry from the list and persistent storage.
    /// </summary>
    Task RemoveAsync(IRecentItem item);

    /// <summary>
    /// Clears all recent entries from the list and persistent storage.
    /// </summary>
    Task ClearAsync();
}
