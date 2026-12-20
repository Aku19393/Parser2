using System.Security.Cryptography;
using System.Text;
using TaskParser.Model;
using TaskParser.Pkg;
using TaskParser.Writers;

namespace TaskParser.Conversion;

/// <summary>Проверяет модель и содержимое файлов до публикации результата.</summary>
internal static class PackageValidation
{
    public static void CheckModel(ProblemInfo info)
    {
        if (info.Warnings.Any(w => w.Contains("<test-count>", StringComparison.Ordinal)))
            throw new ParseException("Число тестов не соответствует заявленному в описании PCMS2.");
        if (info.Tests.Count == 0) throw new ParseException("В пакете нет тестов.");
        if (info.Tests.Any(t => t.Index <= 0) || info.Tests.Select(t => t.Index).Distinct().Count() != info.Tests.Count)
            throw new ParseException("Неверные или повторяющиеся номера тестов.");
        if (info.Groups.Select(g => g.Id).Distinct().Count() != info.Groups.Count)
            throw new ParseException("Повторяющиеся идентификаторы групп.");
        var tests = info.Tests.Select(t => t.Index).ToHashSet();
        if (info.Groups.Any(g => g.Tests.Any(t => !tests.Contains(t))))
            throw new ParseException("Группа ссылается на несуществующий тест.");
    }

    public static void CheckResult(ProblemInfo original, IPackageSource source, ProblemInfo result, IPackageSource target)
    {
        CheckModel(result);
        if (original.Tests.Count != result.Tests.Count ||
            original.TimeLimitMillis != result.TimeLimitMillis ||
            original.MemoryLimitBytes != result.MemoryLimitBytes)
            throw new ParseException("Повторная проверка: изменилось число тестов или лимиты.");
        // Все четыре писателя используют один порядок ConversionPlan.
        var plan = ConversionPlan.Create(original, GroupIdStyle.Preserve);
        var order = plan.Tests;
        var actual = result.Tests.OrderBy(t => t.Index).ToArray();
        for (int i = 0; i < actual.Length; i++)
        {
            var old = order[i].Source;
            var current = actual[i];
            Compare(source, old.InputPath, old.InputText, target, current.InputPath, current.InputText, i + 1, "вход");
            if (old.OutputPath != null || old.OutputText != null || current.OutputPath != null || current.OutputText != null)
                Compare(source, old.OutputPath, old.OutputText, target, current.OutputPath, current.OutputText, i + 1, "ответ");
        }
        CheckGroups(plan, result);
    }

    // Пересекающиеся группы не во всех форматах выразимы; писатели сообщают об этой потере отдельно.
    private static void CheckGroups(ConversionPlan plan, ProblemInfo result)
    {
        if (plan.HasOverlaps) return;
        var mapped = new Dictionary<PlannedGroup, TestGroup>();
        foreach (var group in plan.Groups.Where(g => g.Tests.Count != 0))
        {
            var expected = group.Tests.Select(t => t.Index).OrderBy(n => n);
            var actual = result.Groups.FirstOrDefault(g => expected.SequenceEqual(g.Tests.OrderBy(n => n)));
            if (actual == null || group.Points.HasValue && group.Points != actual.Points)
                throw new ParseException($"Повторная проверка: изменились тесты или общий балл группы {group.OldId}.");
            mapped.Add(group, actual);
        }
        foreach (var pair in mapped)
        {
            var expected = pair.Key.Requires.Where(mapped.ContainsKey).Select(g => mapped[g].Id).ToHashSet();
            var actual = pair.Value.Prerequisites.Where(id => mapped.Values.Any(g => g.Id == id)).ToHashSet();
            if (!expected.SetEquals(actual))
                throw new ParseException($"Повторная проверка: изменились зависимости группы {pair.Key.OldId}.");
        }
    }

    private static void Compare(IPackageSource a, string? ap, string? at, IPackageSource b, string? bp, string? bt, int n, string side)
    {
        if (!Hash(a, ap, at).SequenceEqual(Hash(b, bp, bt)))
            throw new ParseException($"Повторная проверка: изменился {side} теста {n}.");
    }

    private static byte[] Hash(IPackageSource source, string? path, string? text)
    {
        if (path != null && source.Exists(path))
        {
            using var stream = source.Open(path);
            return SHA256.HashData(stream);
        }
        if (text != null) return SHA256.HashData(Encoding.UTF8.GetBytes(text));
        throw new ParseException($"Не найден файл теста: {path ?? "(путь не задан)"}.");
    }
}
