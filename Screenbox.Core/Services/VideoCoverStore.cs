using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <summary>Durable, per-location user artwork; never stored in rebuildable thumbnail caches.</summary>
public sealed class VideoCoverStore
{
    /// <summary>Optional application storage override for unpackaged hosts.</summary>
    public string? FolderPath { get; set; }

    /// <summary>Returns a stable file key without exposing media paths in file names.</summary>
    public static string GetKey(string location) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(location.ToUpperInvariant()))) + ".png";

    private string GetPath(string location) => Path.Combine(
        FolderPath ?? Path.Combine(ApplicationData.Current.LocalFolder.Path, "VideoCovers"), GetKey(location));

    /// <summary>Reads the saved cover, or null if none was chosen.</summary>
    public async Task<byte[]?> ReadAsync(string location, CancellationToken token = default)
    {
        try { return await File.ReadAllBytesAsync(GetPath(location), token).ConfigureAwait(false); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    /// <summary>Atomically replaces one normalized PNG, preserving the previous cover on failure.</summary>
    public async Task SaveAsync(string location, byte[] png, CancellationToken token = default)
    {
        string path = GetPath(location);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, png, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Removes only the selected video's custom cover, not the source image or video.</summary>
    public void Remove(string location) => File.Delete(GetPath(location));
}