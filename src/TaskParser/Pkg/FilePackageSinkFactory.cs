namespace TaskParser.Pkg;

/// <summary>
/// Реализация по умолчанию: путь, оканчивающийся на .zip, - это ZIP-архив, любой другой - папка.
/// Существующий ZIP перезаписывается, а существующая папка должна быть пустой, чтобы не смешать пакеты.
/// </summary>
public sealed class FilePackageSinkFactory : IPackageSinkFactory
{
    public IPackageSink Create(string path)
    {
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(path)) throw new IOException($"{path} - это папка, а не ZIP-файл");
            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (dir != null) Directory.CreateDirectory(dir);
            return new ZipPackageSink(path);
        }
        if (File.Exists(path)) throw new IOException($"{path} уже существует и не является папкой (для ZIP укажите имя с расширением .zip)");
        if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
        {
            throw new IOException($"Папка {path} не пустая: укажите другую или удалите содержимое");
        }
        return new DirectoryPackageSink(path);
    }
}
