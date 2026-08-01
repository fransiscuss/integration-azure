namespace Integration.Connectors.Sftp;

public sealed record SftpFileInfo(string FullPath, string Name, long Length, DateTime LastModifiedUtc);
