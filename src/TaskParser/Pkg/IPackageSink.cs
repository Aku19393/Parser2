using System.Text;

namespace TaskParser.Pkg;

/// <summary>
/// Запись файлов нового пакета. Писатели форматов зависят только от этого интерфейса и не знают,
/// куда физически пишется пакет (ZIP, папка, память в тестах). Пути относительные, с разделителем '/'.
/// Завершение записи (закрытие архива) происходит в <see cref="IDisposable.Dispose"/>.
/// </summary>
public interface IPackageSink : IDisposable
{
    /// <summary>Имя пакета для сообщений.</summary>
    string Name { get; }

    /// <summary>Создаёт файл (или перезаписывает) и копирует в него содержимое потока.</summary>
    void Write(string path, Stream content);

    /// <summary>Закрывает пакет и убирает недописанный результат (вызывается, если конвертация не удалась).</summary>
    void Discard();

    /// <summary>Записывает текст в UTF-8 без BOM.</summary>
    void WriteText(string path, string text)
    {
        using var stream = new MemoryStream(new UTF8Encoding(false).GetBytes(text));
        Write(path, stream);
    }
}

/// <summary>Проверка и нормализация путей внутри пакета: защита от выхода за пределы папки пакета.</summary>
public static class PackagePath
{
    public static string Normalize(string path)
    {
        string p = path.Replace('\\', '/').TrimStart('/');
        string[] parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(x => x == ".." || x == "." || x.Contains(':') || x.Contains('\0')))
        {
            throw new IOException($"Недопустимый путь внутри пакета: '{path}'");
        }
        return string.Join('/', parts);
    }
}
