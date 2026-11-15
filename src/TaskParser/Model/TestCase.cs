namespace TaskParser.Model;

/// <summary>Один тест задачи.</summary>
/// <param name="Index">порядковый номер теста (с 1)</param>
/// <param name="Input">имя входного файла или описание источника (например, генератор) - для показа пользователю; может быть null</param>
/// <param name="Output">имя файла с ответом или описание источника; может быть null</param>
/// <param name="Points">баллы за тест; null, если формат их не задаёт</param>
/// <param name="Comment">прочие сведения о тесте из формата (способ создания, команда генератора, признак примера и т.д.); может быть null</param>
/// <param name="InputPath">путь к входному файлу внутри пакета (с '/'), если тест лежит в пакете файлом; нужен конвертеру</param>
/// <param name="OutputPath">путь к файлу ответа внутри пакета, если он есть</param>
/// <param name="InputText">текст входного файла, если он записан прямо в описании (CATS) и отдельного файла нет</param>
/// <param name="OutputText">текст файла ответа, если он записан прямо в описании</param>
public sealed record TestCase(
    int Index, string? Input, string? Output, int? Points, string? Comment = null,
    string? InputPath = null, string? OutputPath = null, string? InputText = null, string? OutputText = null);
