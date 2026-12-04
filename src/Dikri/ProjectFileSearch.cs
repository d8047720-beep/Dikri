using System.IO;

namespace ListAgent;

public sealed record ProjectFileMatches(IReadOnlyList<string> Paths, int Scanned, bool Truncated);

public static class ProjectFileSearch
{
    const int ScanLimit = 12_000;
    const int MaxDepth = 32;

    public static IReadOnlyList<string> Find(string root, string query, int limit = 50, CancellationToken cancellationToken = default)
        => Scan(root, query, limit, cancellationToken).Paths;

    public static ProjectFileMatches Scan(string root, string query, int limit = 50, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        query = query.Trim().Replace('\\', '/');
        if (query.Length == 0) return new([], 0, false);
        if (query.Length > 240) throw new ArgumentException("Для поиска по пути укажи до 240 символов.");

        root = Path.GetFullPath(root);
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
            if (FileService.Protected(dir.Name) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Защищённая папка или ссылка.");

        limit = Math.Clamp(limit, 1, 100);
        var matches = new List<string>();
        var pending = new Queue<(string Path, int Depth)>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        pending.Enqueue((root, 0));
        int scanned = 0;
        bool truncated = false;
        while (pending.TryDequeue(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (File.GetAttributes(directory.Path).HasFlag(FileAttributes.ReparsePoint)) continue;
                foreach (var entry in new DirectoryInfo(directory.Path).EnumerateFileSystemInfos("*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (scanned == ScanLimit) return Result(true);
                    scanned++;
                    if (FileService.Protected(entry.Name)) continue;
                    if (entry is DirectoryInfo)
                    {
                        if (directory.Depth < MaxDepth) pending.Enqueue((entry.FullName, directory.Depth + 1));
                        else truncated = true;
                        continue;
                    }

                    var relative = Path.GetRelativePath(root, entry.FullName).Replace('\\', '/');
                    if (!relative.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    if (matches.Count == limit) return Result(true);
                    matches.Add(relative);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { truncated = true; }
        }
        return Result(truncated);

        ProjectFileMatches Result(bool partial) => new(matches.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(), scanned, partial);
    }
}
