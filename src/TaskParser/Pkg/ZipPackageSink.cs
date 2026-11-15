using System.IO.Compression;

namespace TaskParser.Pkg;

/// <summary>Пишет пакет в ZIP-архив. Архив создаётся заново; готов после <see cref="Dispose"/>.</summary>
public sealed class ZipPackageSink : IPackageSink
{
    private readonly string path;
    private readonly FileStream file;
    private readonly ZipArchive archive;
    private readonly HashSet<string> written = new(StringComparer.Ordinal);

    public ZipPackageSink(string path)
    {
        this.path = path;
        file = new FileStream(path, FileMode.Create, FileAccess.Write);
        archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: false);
    }

    public string Name => Path.GetFileName(path);

    public void Write(string entryPath, Stream content)
    {
        string name = PackagePath.Normalize(entryPath);
        if (!written.Add(name)) throw new IOException($"Файл {name} уже записан в пакет");
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using Stream output = entry.Open();
        content.CopyTo(output);
    }

    public void Dispose() => archive.Dispose();

    public void Discard()
    {
        try
        {
            archive.Dispose();
        }
        catch (IOException)
        {
            // архив всё равно будет удалён
        }
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // не получилось убрать недописанный файл - оставляем как есть
        }
    }
}
