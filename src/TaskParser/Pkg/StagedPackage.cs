namespace TaskParser.Pkg;

/// <summary>Публикует проверенный результат, не изменяя старый пакет до успешной записи.</summary>
internal sealed class StagedPackage : IDisposable
{
    private readonly string target;
    private readonly bool zip;
    public string PathName { get; }

    public StagedPackage(string sourcePath, string targetPath)
    {
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetPath));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(source, target, comparison) ||
            (Directory.Exists(source) && target.StartsWith(source + Path.DirectorySeparatorChar, comparison)))
            throw new IOException("Нельзя записывать новый пакет поверх исходного или внутрь исходной папки.");
        zip = target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        if (zip && Directory.Exists(target) || !zip && File.Exists(target))
            throw new IOException("Тип существующего пути не соответствует типу нового пакета.");
        if (!zip && Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            throw new IOException("Целевая папка должна быть пустой.");
        string parent = Path.GetDirectoryName(target) ?? throw new IOException("Недопустимый целевой путь.");
        Directory.CreateDirectory(parent);
        PathName = Path.Combine(parent, ".taskparser-" + Guid.NewGuid().ToString("N") + (zip ? ".zip" : ""));
    }

    public void Publish()
    {
        if (zip) File.Move(PathName, target, overwrite: true);
        else
        {
            if (Directory.Exists(target)) Directory.Delete(target, recursive: false);
            Directory.Move(PathName, target);
        }
    }

    public void Dispose()
    {
        if (File.Exists(PathName)) File.Delete(PathName);
        if (Directory.Exists(PathName)) Directory.Delete(PathName, recursive: true);
    }
}
