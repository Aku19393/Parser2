using TaskParser.Writers;

namespace TaskParser.App;

/// <summary>
/// Реестр целевых форматов (аналог <see cref="ParserRegistry"/> для записи). Конвертер ищет писателя по имени формата
/// и не знает ни одной конкретной реализации, поэтому новый формат подключается регистрацией нового класса (принцип OCP).
/// </summary>
public sealed class WriterRegistry
{
    private readonly Dictionary<string, IProblemWriter> writers = new();
    private readonly List<string> order = new();

    public WriterRegistry Register(IProblemWriter writer)
    {
        string key = Key(writer.FormatName);
        if (!writers.TryAdd(key, writer))
        {
            throw new ArgumentException($"Формат {writer.FormatName} уже зарегистрирован");
        }
        order.Add(key);
        return this;
    }

    public IProblemWriter? Find(string format) => writers.TryGetValue(Key(format), out var w) ? w : null;

    public IReadOnlyList<string> Formats => order.Select(k => writers[k].FormatName).ToList();

    private static string Key(string format) => format.Trim().ToUpperInvariant();
}
