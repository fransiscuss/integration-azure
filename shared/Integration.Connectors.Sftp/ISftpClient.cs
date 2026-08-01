using System.Text.RegularExpressions;

namespace Integration.Connectors.Sftp;

public interface ISftpClient
{
    /// <summary>Lists files in <paramref name="directory"/> matching <paramref name="pattern"/>
    /// and at least <paramref name="minAge"/> old — the source repo's guard against reading a
    /// file mid-write, ported from <c>publish</c>'s <c>isOlderThanFiveMins</c> check but with
    /// a configurable age instead of a hard-coded five minutes.</summary>
    public Task<IReadOnlyList<SftpFileInfo>> ListAsync(string directory, Regex pattern, TimeSpan minAge, CancellationToken ct);

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct);

    /// <summary>Uploads to a temp name in the same directory, then renames into place, so a
    /// receiver polling the target directory never observes a partially written file.</summary>
    public Task UploadAtomicAsync(Stream content, string directory, string finalName, CancellationToken ct);

    public Task PutFlagFileAsync(string directory, string forFileName, string suffix, CancellationToken ct);

    public Task RenameAsync(string fromPath, string toPath, CancellationToken ct);

    public Task DeleteAsync(string path, CancellationToken ct);

    public Task EnsureDirectoryAsync(string directory, CancellationToken ct);
}
