using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Stores files on the local disk under FileStorage:LocalPath (the api-data volume in docker-compose). Callers store
/// only encrypted content. TODO(deploy): the production storage is not decided yet (constitution leaves the deploy
/// target open); S3/Blob can implement <see cref="IFileStorageAppService"/> (skill dotnet-s3).
/// </summary>
public class LocalFileStorageAppService : IFileStorageAppService
{
    private readonly string _root;
    private readonly string _rootPrefix;

    public LocalFileStorageAppService(IOptions<FileStorageSettings> settings)
    {
        // Without the trailing separator, so "./data/files/" and "./data/files" resolve the same keys.
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.Value.LocalPath));
        _rootPrefix = Path.EndsInDirectorySeparator(_root) ? _root : _root + Path.DirectorySeparatorChar;
    }

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write to a temp file first so a failed upload never leaves a half-written file behind.
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await content.CopyToAsync(file, cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        Stream? stream = File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    /// <summary>Defense in depth: keys are server-generated, but a key never resolves outside the storage root.</summary>
    internal string Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || Path.IsPathRooted(key))
            throw new ArgumentException("Invalid storage key.", nameof(key));

        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_rootPrefix, StringComparison.Ordinal))
            throw new ArgumentException("Invalid storage key.", nameof(key));
        return path;
    }
}
