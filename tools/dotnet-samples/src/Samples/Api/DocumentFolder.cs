namespace Samples.Api;

public sealed class DocumentFolder(string root)
{
    private readonly string _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;

    /// <summary>Returns null for a name that leaves the folder.</summary>
    public string? PathOf(string name)
    {
        if (name.Contains('\0')) return null;

        var path = Path.GetFullPath(name, _root);
        return path.StartsWith(_root, StringComparison.Ordinal) && path.Length > _root.Length ? path : null;
    }
}
