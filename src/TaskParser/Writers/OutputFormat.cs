using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TaskParser.Writers;

/// <summary>Общие мелочи записи: сериализация XML, лимиты в единицах нужного формата, имена и списки номеров.</summary>
public static class OutputFormat
{
    private const long Kilo = 1024;
    private const long Mega = 1024 * 1024;

    /// <summary>XML в UTF-8 с объявлением и отступами (в <see cref="XDocument.ToString()"/> объявления нет).</summary>
    public static string Xml(XDocument document)
    {
        using var buffer = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\n",
        };
        using (XmlWriter writer = XmlWriter.Create(buffer, settings)) document.Save(writer);
        return new UTF8Encoding(false).GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Секунды без лишних нулей: 1000 -> "1", 1500 -> "1.5", 250 -> "0.25".</summary>
    public static string Seconds(long millis) =>
        millis % 1000 == 0 ? (millis / 1000).ToString(CultureInfo.InvariantCulture)
                           : (millis / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Время в виде PCMS2 (IOI): "2.0s".</summary>
    public static string IoiSeconds(long millis) =>
        (millis / 1000.0).ToString("0.0##", CultureInfo.InvariantCulture) + "s";

    /// <summary>Память в формате CATS: мегабайты по умолчанию, иначе с суффиксом K или B.</summary>
    public static string CatsMemory(long bytes) =>
        bytes % Mega == 0 ? (bytes / Mega).ToString(CultureInfo.InvariantCulture)
        : bytes % Kilo == 0 ? (bytes / Kilo).ToString(CultureInfo.InvariantCulture) + "K"
        : bytes.ToString(CultureInfo.InvariantCulture) + "B";

    /// <summary>Память в формате EJUDGE (max_vm_size): "512M", "1024K" или просто байты.</summary>
    public static string EjudgeMemory(long bytes) =>
        bytes % Mega == 0 ? (bytes / Mega).ToString(CultureInfo.InvariantCulture) + "M"
        : bytes % Kilo == 0 ? (bytes / Kilo).ToString(CultureInfo.InvariantCulture) + "K"
        : bytes.ToString(CultureInfo.InvariantCulture);

    /// <summary>Номер теста с ведущими нулями: Number(3, 2) = "03".</summary>
    public static string Number(int index, int width) => index.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    /// <summary>Сжатая запись номеров через запятую без пробелов: 1,2,3,5 -> "1-3,5".</summary>
    public static string Ranges(IEnumerable<int> numbers)
    {
        List<int> sorted = numbers.Distinct().OrderBy(n => n).ToList();
        var parts = new List<string>();
        for (int i = 0; i < sorted.Count;)
        {
            int j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1) j++;
            parts.Add(i == j ? sorted[i].ToString() : $"{sorted[i]}-{sorted[j]}");
            i = j + 1;
        }
        return string.Join(",", parts);
    }

    private static readonly Dictionary<char, string> Translit = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e", ['ж'] = "zh", ['з'] = "z",
        ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r",
        ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "h", ['ц'] = "c", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "sch",
        ['ъ'] = "", ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya",
    };

    /// <summary>Идентификатор из названия: латиница, цифры и дефис ("Подземелье для принцесс" -> "podzemele-dlya-princess").</summary>
    public static string Slug(string? name, string fallback = "problem")
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        var sb = new StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (Translit.TryGetValue(c, out string? latin)) sb.Append(latin);
            else if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else sb.Append('-');
        }
        string slug = Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
        return slug.Length == 0 ? fallback : slug;
    }

    public static bool HasCyrillic(string? text) => text != null && text.Any(c => c is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё');
}
