using System.Text.RegularExpressions;
using TaskParser.Model;

namespace TaskParser.Writers;

/// <summary>Как выбирать идентификаторы групп в новом пакете.</summary>
public enum GroupIdStyle
{
    /// <summary>Оставить как в исходном формате (KRSU).</summary>
    Preserve,

    /// <summary>Только числа: оставить, если все идентификаторы - неотрицательные уникальные числа, иначе 1, 2, 3, ... (EJUDGE, PCMS2).</summary>
    Numeric,

    /// <summary>Имена без пробелов и запятых, не похожие на номер теста: "1" становится "group1" (наборы тестов CATS).</summary>
    Named,
}

/// <summary>Тест в порядке нового пакета.</summary>
public sealed class PlannedTest
{
    /// <summary>Новый номер теста (с 1).</summary>
    public int Index { get; }
    public TestCase Source { get; }
    public PlannedGroup? Group { get; internal set; }

    internal PlannedTest(int index, TestCase source)
    {
        Index = index;
        Source = source;
    }
}

public sealed class PlannedGroup
{
    /// <summary>Порядковый номер группы (с 1).</summary>
    public int Position { get; }

    /// <summary>Идентификатор группы в исходном описании.</summary>
    public string OldId { get; }

    /// <summary>Идентификатор в новом пакете (по выбранному <see cref="GroupIdStyle"/>).</summary>
    public string Id { get; internal set; }

    public string? Name { get; }
    public int? Points { get; }

    /// <summary>Тесты группы, идущие подряд в новом порядке. У теста, входящего в несколько групп, "основной" считается первая.</summary>
    public IReadOnlyList<PlannedTest> Tests => tests;

    /// <summary>Новые номера всех тестов группы, включая те, которые "основными" считаются за другими группами.</summary>
    public IReadOnlyList<int> AllTestIndices => allIndices;

    /// <summary>Группы, от которых зависит эта.</summary>
    public IReadOnlyList<PlannedGroup> Requires => requires;

    internal readonly List<PlannedTest> tests = new();
    internal readonly List<int> allIndices = new();
    internal readonly List<PlannedGroup> requires = new();
    internal readonly List<int> oldIndices = new();

    internal PlannedGroup(int position, TestGroup source)
    {
        Position = position;
        OldId = source.Id;
        Id = source.Id;
        Name = source.Name;
        Points = source.Points;
    }
}

/// <summary>
/// Общая подготовка к записи пакета. Форматам вроде EJUDGE и PCMS2 нужно, чтобы тесты каждой группы шли подряд,
/// поэтому тесты переставляются: сначала тесты первой группы, затем второй и т.д., в конце - тесты без группы.
/// Все писатели получают одинаковый порядок, а в исходном пакете файлы ищутся по старым номерам.
/// </summary>
public sealed class ConversionPlan
{
    private static readonly Regex NumberSpec = new(@"^(\d+)(?:-(\d+)(?:-(\d+))?)?$");

    public IReadOnlyList<PlannedTest> Tests { get; }
    public IReadOnlyList<PlannedGroup> Groups { get; }

    /// <summary>Тесты, не вошедшие ни в одну группу (они идут в конце).</summary>
    public IReadOnlyList<PlannedTest> Ungrouped { get; }

    /// <summary>True, если какой-то тест входит в несколько групп (бывает в CATS).</summary>
    public bool HasOverlaps { get; }

    public IReadOnlyList<string> Warnings { get; }

    private ConversionPlan(List<PlannedTest> tests, List<PlannedGroup> groups, List<PlannedTest> ungrouped, bool overlaps, List<string> warnings)
    {
        Tests = tests;
        Groups = groups;
        Ungrouped = ungrouped;
        HasOverlaps = overlaps;
        Warnings = warnings;
    }

    /// <summary>Ширина номера в именах файлов: не меньше двух знаков ("01"), больше - если тестов больше 99.</summary>
    public int NumberWidth => Math.Max(2, Tests.Count.ToString().Length);

    public static ConversionPlan Create(ProblemInfo info, GroupIdStyle style)
    {
        var warnings = new List<string>();
        Dictionary<int, TestCase> byIndex = info.Tests.GroupBy(t => t.Index).ToDictionary(g => g.Key, g => g.First());

        var groups = new List<PlannedGroup>();
        var order = new List<TestCase>();
        var primary = new Dictionary<int, PlannedGroup>();
        bool overlaps = false;
        foreach (TestGroup g in info.Groups)
        {
            var group = new PlannedGroup(groups.Count + 1, g);
            groups.Add(group);
            foreach (int index in g.Tests.Distinct().OrderBy(i => i))
            {
                if (!byIndex.TryGetValue(index, out TestCase? test))
                {
                    warnings.Add($"Группа {g.Id} ссылается на тест {index}, которого нет в описании: он пропущен.");
                    continue;
                }
                group.oldIndices.Add(index);
                if (primary.ContainsKey(index))
                {
                    overlaps = true;
                    continue;
                }
                primary[index] = group;
                order.Add(test);
            }
        }
        var ungroupedSources = info.Tests.OrderBy(t => t.Index).Where(t => !primary.ContainsKey(t.Index)).ToList();
        order.AddRange(ungroupedSources);

        var newIndexOf = new Dictionary<int, int>();
        var tests = new List<PlannedTest>();
        foreach (TestCase t in order)
        {
            var planned = new PlannedTest(tests.Count + 1, t);
            tests.Add(planned);
            newIndexOf[t.Index] = planned.Index;
            if (primary.TryGetValue(t.Index, out PlannedGroup? owner))
            {
                planned.Group = owner;
                owner.tests.Add(planned);
            }
        }
        foreach (PlannedGroup g in groups)
        {
            g.allIndices.AddRange(g.oldIndices.Select(i => newIndexOf[i]).OrderBy(i => i));
        }
        AssignIds(groups, style);
        ResolveRequirements(info, groups, warnings);

        return new ConversionPlan(tests, groups, tests.Where(t => t.Group == null).ToList(), overlaps, warnings);
    }

    private static void AssignIds(List<PlannedGroup> groups, GroupIdStyle style)
    {
        switch (style)
        {
            case GroupIdStyle.Preserve:
                break;
            case GroupIdStyle.Numeric:
                bool keep = groups.All(g => int.TryParse(g.OldId, out int n) && n >= 0)
                            && groups.Select(g => int.Parse(g.OldId)).Distinct().Count() == groups.Count;
                foreach (PlannedGroup g in groups) g.Id = keep ? int.Parse(g.OldId).ToString() : g.Position.ToString();
                break;
            case GroupIdStyle.Named:
                var used = new HashSet<string>();
                foreach (PlannedGroup g in groups)
                {
                    string name = Regex.Replace(g.OldId, @"[\s,]+", "_");
                    if (name.Length == 0 || Regex.IsMatch(name, @"^[\d\-]+$")) name = "group" + name;
                    string unique = name;
                    for (int i = 2; !used.Add(unique); i++) unique = name + "_" + i;
                    g.Id = unique;
                }
                break;
        }
    }

    /// <summary>
    /// Переносит зависимости групп. В большинстве форматов зависимость - это идентификатор группы. В CATS атрибут depends_on
    /// - это спецификация номеров тестов; тогда зависимостью становятся группы, содержащие эти тесты.
    /// </summary>
    private static void ResolveRequirements(ProblemInfo info, List<PlannedGroup> groups, List<string> warnings)
    {
        foreach (var (planned, source) in groups.Zip(info.Groups))
        {
            foreach (string prerequisite in source.Prerequisites)
            {
                PlannedGroup? named = groups.FirstOrDefault(g => g.OldId == prerequisite);
                if (named != null)
                {
                    AddRequirement(planned, named);
                    continue;
                }
                HashSet<int>? numbers = ExpandNumbers(prerequisite);
                if (numbers == null)
                {
                    warnings.Add($"Группа {source.Id} зависит от «{prerequisite}», такой группы нет: зависимость пропущена.");
                    continue;
                }
                foreach (PlannedGroup other in groups.Where(g => g != planned && g.oldIndices.Any(numbers.Contains)))
                {
                    AddRequirement(planned, other);
                }
            }
        }
    }

    private static void AddRequirement(PlannedGroup group, PlannedGroup required)
    {
        if (required != group && !group.requires.Contains(required)) group.requires.Add(required);
    }

    /// <summary>"5", "1-10", "1-10-2" -> множество номеров; null, если это не число и не диапазон.</summary>
    private static HashSet<int>? ExpandNumbers(string spec)
    {
        Match m = NumberSpec.Match(spec.Trim());
        if (!m.Success) return null;
        if (!int.TryParse(m.Groups[1].Value, out int from)) return null;
        int to = from, step = 1;
        if (m.Groups[2].Success && !int.TryParse(m.Groups[2].Value, out to)) return null;
        if (m.Groups[3].Success && (!int.TryParse(m.Groups[3].Value, out step) || step < 1)) return null;
        var result = new HashSet<int>();
        for (long i = from; i <= to && result.Count < 100_000; i += step) result.Add((int)i);
        return result;
    }
}
