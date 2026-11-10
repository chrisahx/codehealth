using CodeHealth.Cli.Errors;
using ErrorOr;

namespace CodeHealth.Cli.Input;

public interface IReferenceResolver
{
    ErrorOr<IReadOnlyList<string>> Resolve(string path, CancellationToken cancellationToken);
}

/// <summary>Explicit C# comparison discovery, independent of target input resolution.</summary>
public sealed class ReferenceResolver(IInputFileSystem files) : IReferenceResolver
{
    public ErrorOr<IReadOnlyList<string>> Resolve(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = path;
        try
        {
            var root = Path.GetFullPath(path);
            var attributes = files.GetAttributes(root);
            if ((attributes & FileAttributes.Directory) == 0)
                return new[] { root };
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                return CliErrors.Arguments("The reference directory must not be a symbolic link.");

            var result = new List<string>();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                current = pending.Pop();
                // Enumerating can fail after yielding entries; don't return partial coverage.
                var entries = files.EnumerateEntries(current).Order(StringComparer.Ordinal).ToArray();
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(entry);
                    if (IsExcludedDirectory(name))
                        continue;
                    current = entry;
                    var entryAttributes = files.GetAttributes(entry);
                    if ((entryAttributes & FileAttributes.Directory) != 0)
                    {
                        if ((entryAttributes & FileAttributes.ReparsePoint) == 0)
                            pending.Push(entry);
                    }
                    else if ((entryAttributes & FileAttributes.ReparsePoint) == 0 && IsEligibleFile(name))
                        result.Add(Path.GetFullPath(entry));
                }
            }
            return result.Order(StringComparer.Ordinal).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return exception is FileNotFoundException or DirectoryNotFoundException
                ? CliErrors.FileNotFound(current) : CliErrors.ReferenceReadFailure(current);
        }
    }

    private static bool IsExcludedDirectory(string name) =>
        name.Equals(".git", StringComparison.OrdinalIgnoreCase)
        || name.Equals("bin", StringComparison.OrdinalIgnoreCase)
        || name.Equals("obj", StringComparison.OrdinalIgnoreCase);

    private static bool IsEligibleFile(string name) =>
        name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase);
}
