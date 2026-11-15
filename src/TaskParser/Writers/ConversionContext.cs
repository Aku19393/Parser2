using TaskParser.Model;
using TaskParser.Pkg;

namespace TaskParser.Writers;

/// <summary>
/// Всё, что нужно писателю формата: описание задачи, исходный пакет (откуда копировать файлы тестов и программ),
/// новый пакет (куда писать), а также общий учёт предупреждений. Копирование и поиск файлов находятся здесь,
/// чтобы четыре писателя не повторяли одно и то же.
/// </summary>
public sealed class ConversionContext
{
    private static readonly string[] SourceCodeExtensions =
        { ".cpp", ".cc", ".cxx", ".c", ".pas", ".pp", ".dpr", ".java", ".cs", ".py", ".kt", ".rs", ".go" };

    private readonly List<string> warnings = new();
    private readonly List<string> missing = new();

    public ProblemInfo Info { get; }
    public IPackageSource Source { get; }
    public IPackageSink Sink { get; }

    public IReadOnlyList<string> Warnings => warnings;

    /// <summary>Сколько файлов записано в новый пакет.</summary>
    public int FilesWritten { get; private set; }

    public ConversionContext(ProblemInfo info, IPackageSource source, IPackageSink sink)
    {
        Info = info;
        Source = source;
        Sink = sink;
    }

    public void Warn(string text) => warnings.Add(text);

    public void WriteText(string path, string text)
    {
        Sink.WriteText(path, text);
        FilesWritten++;
    }

    /// <summary>Копирует файл из исходного пакета. Возвращает false, если такого файла в пакете нет.</summary>
    public bool Copy(string? sourcePath, string targetPath, bool byStem = false)
    {
        string? found = FindFile(sourcePath, byStem);
        if (found == null) return false;
        using Stream input = Source.Open(found);
        Sink.Write(targetPath, input);
        FilesWritten++;
        return true;
    }

    /// <summary>
    /// Переносит одну сторону теста (вход или ответ): копирует файл, а если файла нет, но текст записан прямо в описании
    /// (CATS), создаёт файл из текста. Если нет ни того ни другого, запоминает пропажу для общего предупреждения.
    /// </summary>
    public bool CopyTestSide(int index, string side, string? sourcePath, string? text, string targetPath)
    {
        if (Copy(sourcePath, targetPath)) return true;
        if (text != null)
        {
            WriteText(targetPath, text);
            return true;
        }
        missing.Add($"{side} теста {index}" + (sourcePath == null ? "" : $" ({sourcePath})"));
        return false;
    }

    /// <summary>Добавляет одно общее предупреждение о тестах, файлов которых в исходном пакете не нашлось.</summary>
    public void ReportMissingTestFiles()
    {
        if (missing.Count == 0) return;
        string examples = string.Join("; ", missing.Take(3));
        Warn($"В исходном пакете не найдено файлов тестов: {missing.Count} (например: {examples}). " +
             "В новом пакете они указаны в описании, но самих файлов нет (так бывает, если тесты создаются генератором).");
        missing.Clear();
    }

    /// <summary>
    /// Копирует проверяющую программу или интерактор под именем targetStem + исходное расширение.
    /// Возвращает имя файла в новом пакете, чтобы писатель мог сослаться на него; null, если программы у задачи нет.
    /// Если файла в пакете нет (в архиве лежит только описание), имя всё равно возвращается, а в предупреждение попадает пропажа.
    /// </summary>
    public string? CopyProgram(string? sourcePath, string targetStem, string what)
    {
        if (string.IsNullOrWhiteSpace(sourcePath)) return null;
        string? found = FindFile(sourcePath, byStem: true);
        string extension = Path.GetExtension(found ?? sourcePath);
        string target = targetStem + extension.ToLowerInvariant();
        if (found == null)
        {
            Warn($"Файл {what} «{sourcePath}» не найден в исходном пакете: в новом пакете он указан как {target}, но сам не скопирован.");
        }
        else
        {
            Copy(found, target);
        }
        return target;
    }

    /// <summary>True, если у файла расширение исходного кода (а не исполняемого файла).</summary>
    public static bool IsSourceCode(string fileName) =>
        SourceCodeExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Ищет файл в исходном пакете по точному пути. При byStem=true (только для программ) дополнительно ищется файл
    /// с тем же именем без расширения: в EJUDGE check_cmd пишут без расширения. Предпочтение отдаётся .exe.
    /// Для файлов тестов byStem включать нельзя: у "01" и "01.a" совпадает имя без расширения.
    /// </summary>
    public string? FindFile(string? path, bool byStem = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string clean = ProblemInfo.Builder.Clean(path)!;
        if (Source.Exists(clean)) return clean;
        if (!byStem) return null;

        string dir = clean.Contains('/') ? clean.Substring(0, clean.LastIndexOf('/')) : "";
        string name = clean.Substring(dir.Length == 0 ? 0 : dir.Length + 1);
        string stem = Path.GetFileNameWithoutExtension(name);
        var candidates = Source.Files.Where(f =>
        {
            string fDir = f.Contains('/') ? f.Substring(0, f.LastIndexOf('/')) : "";
            if (!string.Equals(fDir, dir, StringComparison.OrdinalIgnoreCase)) return false;
            string fName = f.Substring(fDir.Length == 0 ? 0 : fDir.Length + 1);
            return string.Equals(Path.GetFileNameWithoutExtension(fName), stem, StringComparison.OrdinalIgnoreCase);
        }).OrderBy(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f, StringComparer.Ordinal);
        return candidates.FirstOrDefault();
    }
}
