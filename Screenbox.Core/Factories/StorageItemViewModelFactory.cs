using Screenbox.Core.Services;
using Windows.Storage;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using StorageItemViewModel = Screenbox.Core.ViewModels.StorageItemViewModel;

namespace Screenbox.Core.Factories;

public sealed class StorageItemViewModelFactory
{
    private readonly IFilesService _filesService;
    private readonly ISourceMetadataService _sourceMetadataService;
    private readonly MediaViewModelFactory _mediaFactory;
    private readonly ILogger<StorageItemViewModel> _logger;

    public StorageItemViewModelFactory(
        IFilesService filesService,
        ISourceMetadataService sourceMetadataService,
        MediaViewModelFactory mediaFactory,
        ILogger<StorageItemViewModel> logger)
    {
        _filesService = filesService;
        _sourceMetadataService = sourceMetadataService;
        _mediaFactory = mediaFactory;
        _logger = logger;
    }

    public StorageItemViewModel GetInstance(IStorageItem storageItem)
    {
        return new StorageItemViewModel(_filesService, _sourceMetadataService, _mediaFactory, _logger, storageItem);
    }

    /// <summary>Refreshes the shared media before capturing its display name in a folder item.</summary>
    public async Task<StorageItemViewModel> GetRefreshedInstanceAsync(StorageFile file, ViewModels.MediaViewModel? existing = null)
    {
        var media = existing ?? _mediaFactory.GetOrCreate(file);
        media.UpdateSource(file);
        media.InvalidateFileDetails();
        await media.LoadDetailsAsync(_sourceMetadataService);
        // Non-library files have no canonical factory cache: retain the same freshly read instance.
        return new StorageItemViewModel(_filesService, _sourceMetadataService, _mediaFactory, _logger, file, media);
    }
}
