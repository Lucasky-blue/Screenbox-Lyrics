using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <inheritdoc/>
public sealed class LyricsService(IFilesService filesService, ILogger<LyricsService> logger) : ILyricsService
{
    /// <inheritdoc/>
    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    public async Task<LrcDocument?> FindAsync(IMediaSource source, CancellationToken cancellationToken)
    {
        if (source is not IFileMediaSource fileSource) return null;
        StorageFile? lyrics = null;
        StorageFile? audio = null;
        try
        {
            audio = await filesService.ResolveFileAsync(fileSource);
            cancellationToken.ThrowIfCancellationRequested();
            if (audio is null) return null;
            StorageFolder? folder = await audio.GetParentAsync();
            if (folder is not null)
            {
                lyrics = await folder.TryGetItemAsync(Path.ChangeExtension(audio.Name, ".lrc")) as StorageFile;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // File activation may grant access to the audio alone; the picker is the fallback.
            logger.LogDebug(exception, "Could not discover neighboring lyrics.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (lyrics is not null) return await ReadAsync(lyrics, cancellationToken);
        if (audio is not null && audio.FileType.Equals(".flac", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using Stream stream = await audio.OpenStreamForReadAsync();
                return await Task.Run(() => FlacLyricsReader.ReadAsync(stream, cancellationToken), cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogDebug(exception, "Could not read embedded FLAC lyrics.");
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<LrcDocument> ReadAsync(StorageFile file, CancellationToken cancellationToken)
    {
        using Stream stream = await file.OpenStreamForReadAsync();
        if (stream.Length > LrcDocument.MaxTextLength) throw new InvalidDataException("Lyrics file is too large.");
        using var memory = new MemoryStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            if (memory.Length + count > LrcDocument.MaxTextLength) throw new InvalidDataException("Lyrics file is too large.");
            memory.Write(buffer, 0, count);
        }

        byte[] bytes = memory.ToArray();
        return await Task.Run(() => LrcDocument.Parse(Decode(bytes)), cancellationToken);
    }

    /// <summary>Decodes UTF-8/UTF-16 BOM files, falling back to GB18030 for legacy Chinese LRC.</summary>
    public static string Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        try
        {
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 1024, true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(54936)
                ?? throw new InvalidDataException("Unsupported lyrics encoding.");
            return encoding.GetString(bytes);
        }
    }
}