namespace Screenbox.Core.Messages;

/// <summary>Requests a library recheck after a local playback source cannot be opened.</summary>
public sealed record LocalMediaUnavailableMessage(string Location);