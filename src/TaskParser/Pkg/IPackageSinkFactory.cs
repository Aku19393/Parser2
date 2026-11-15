namespace TaskParser.Pkg;

/// <summary>Создаёт новый пакет по пути. Отдельный интерфейс нужен, чтобы конвертер не зависел от ZIP и файловой системы.</summary>
public interface IPackageSinkFactory
{
    /// <exception cref="IOException">пакет создать нельзя (путь занят, нет прав и т.п.)</exception>
    IPackageSink Create(string path);
}
