namespace TaskParser.Pkg;

/// <summary>Пишет пакет в папку на диске (создаётся при необходимости).</summary>
public sealed class DirectoryPackageSink : IPackageSink
{
    private readonly string root;
    private readonly HashSet<string> written = new(StringComparer.Ordinal);

    public DirectoryPackageSink(string root)
    {
        this.root = root;
        Directory.CreateDirectory(root);
    }

    public string Name
    {
        get
        {
            string name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return name.Length == 0 ? root : name;
        }
    }

    public void Write(string path, Stream content)
    {
        string name = PackagePath.Normalize(path);
        if (!written.Add(name)) throw new IOException($"Файл {name} уже записан в пакет");
        string full = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        using var output = new FileStream(full, FileMode.Create, FileAccess.Write);
        content.CopyTo(output);
    }

    public void Dispose() { }

    /// <summary>Удаляет только записанные этим объектом файлы и пустые папки (чужие файлы в папке не трогает).</summary>
    public void Discard()
    {
        foreach (string name in written)
        {
            try { File.Delete(Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar))); }
            catch (IOException) { }
        }
        foreach (string dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (IOException) { }
        }
        try { if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); }
        catch (IOException) { }
    }
}
