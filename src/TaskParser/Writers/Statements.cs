using TaskParser.Model;
using TaskParser.Pkg;

namespace TaskParser.Writers;

/// <summary>Условие задачи для переноса: либо файл из исходного пакета, либо текст, собранный из описания (CATS).</summary>
public sealed record StatementContent(string? FilePath, IReadOnlyList<string> Lines);

/// <summary>Выбирает, что считать условием задачи в исходном пакете.</summary>
public static class Statements
{
    private static readonly string[] Preference = { ".tex", ".txt", ".md", ".html", ".htm", ".pdf" };

    private static readonly (string Tag, string Heading)[] Parts =
    {
        ("ProblemStatement", "Условие"),
        ("InputFormat", "Формат входных данных"),
        ("OutputFormat", "Формат выходных данных"),
        ("ProblemConstraints", "Ограничения"),
        ("Explanation", "Пояснение"),
    };

    /// <summary>Сначала ищется файл условия, лежащий в пакете (tex, txt, ..., pdf), затем текст из описания CATS; иначе null.</summary>
    public static StatementContent? Find(ProblemInfo info, IPackageSource source)
    {
        string? file = info.Statements
            .Select(s => ProblemInfo.Builder.Clean(s))
            .Where(s => s != null && source.Exists(s))
            .OrderBy(s => Rank(s!))
            .FirstOrDefault();
        if (file != null) return new StatementContent(file, Array.Empty<string>());

        var lines = new List<string>();
        foreach ((string tag, string heading) in Parts)
        {
            InfoSection? section = info.Sections.FirstOrDefault(s => s.IsText && s.Title == "Текст: " + tag);
            if (section == null) continue;
            List<string> body = section.Lines.Where(l => !l.StartsWith("attachment: ") && !l.StartsWith("url: ")).ToList();
            if (body.Count == 0) continue;
            if (lines.Count > 0) lines.Add("");
            lines.Add(heading);
            lines.AddRange(body);
        }
        return lines.Count == 0 ? null : new StatementContent(null, lines);
    }

    private static int Rank(string path)
    {
        int i = Array.FindIndex(Preference, e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? Preference.Length : i;
    }
}
