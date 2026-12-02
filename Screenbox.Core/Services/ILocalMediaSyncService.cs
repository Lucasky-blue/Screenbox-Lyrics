using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Screenbox.Core.Services;

/// <summary>Availability is separate from absence: disconnected storage must not erase history.</summary>
public enum LocalMediaAvailability { Available, Missing, Unavailable, NotLocal }

/// <summary>A lightweight file version; no media decoding is needed to compare snapshots.</summary>
public sealed record LocalMediaSnapshot(LocalMediaAvailability Availability, DateTimeOffset Modified = default, long Size = 0);

/// <summary>Probes and observes only explicitly imported local locations.</summary>
public interface ILocalMediaSyncService
{
    /// <summary>Checks an existing location without treating permission or device errors as deletion.</summary>
    Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null);

    /// <summary>Returns a disposable subscription. Notifications may arrive on a worker thread.</summary>
    IDisposable Watch(IEnumerable<string> locations, Action changed);

    /// <summary>Observes explicitly configured library folders, including their descendants.</summary>
    IDisposable WatchLibrary(IEnumerable<string> folders, Action changed) => Watch(folders, changed);
}