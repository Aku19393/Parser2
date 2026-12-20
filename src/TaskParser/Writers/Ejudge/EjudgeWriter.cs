using System.Text;
using TaskParser.Model;

namespace TaskParser.Writers.Ejudge;

/// <summary>
/// Пишет пакет EJUDGE: problem.cfg с параметрами, valuer.cfg с группами и баллами (если они есть) и файлы тестов
/// tests/NN и tests/NN.a. Группы в valuer.cfg - это диапазоны подряд идущих тестов, поэтому тесты предварительно
/// переставляются по группам (<see cref="ConversionPlan"/>).
/// </summary>
public sealed class EjudgeWriter : IProblemWriter
{
    public string FormatName => "EJUDGE";

    public void Write(ConversionContext ctx)
    {
        ProblemInfo info = ctx.Info;
        if (Statements.Find(info, ctx.Source) != null) ctx.Warn("Файл или текст условия не переносится в данном выходном формате.");
        ConversionPlan plan = ConversionPlan.Create(info, GroupIdStyle.Numeric);
        foreach (string w in plan.Warnings) ctx.Warn(w);
        foreach (var g in plan.Groups.Where(g => g.Tests.Count == 0)) ctx.Warn($"EJUDGE: пустая группа {g.OldId} и зависимости на неё не записываются.");
        if (plan.HasOverlaps)
        {
            ctx.Warn("EJUDGE: в valuer.cfg группа - это диапазон тестов, поэтому тесты, входившие в несколько групп, оставлены в первой из них.");
        }

        int width = plan.NumberWidth;
        bool hasAnswers = plan.Tests.Any(t => t.Source.OutputPath != null || t.Source.OutputText != null || t.Source.Output != null);
        foreach (PlannedTest t in plan.Tests)
        {
            string number = OutputFormat.Number(t.Index, width);
            ctx.CopyTestSide(t.Source.Index, "вход", t.Source.InputPath, t.Source.InputText, $"tests/{number}");
            if (hasAnswers) ctx.CopyTestSide(t.Source.Index, "ответ", t.Source.OutputPath, t.Source.OutputText, $"tests/{number}.a");
        }
        ctx.ReportMissingTestFiles();

        string? checker = ctx.CopyProgram(info.CheckerFile, "checker", "проверяющей программы");
        string? interactor = ctx.CopyProgram(info.InteractorFile, "interactor", "интерактора");
        if (checker == null)
        {
            ctx.Warn("В исходной задаче не указана проверяющая программа файлом (возможно, стандартная проверка): в problem.cfg нет check_cmd.");
        }

        ctx.WriteText("problem.cfg", ProblemCfg(ctx, width, hasAnswers, checker, interactor));
        string? valuer = ValuerCfg(ctx, plan);
        if (valuer != null) ctx.WriteText("valuer.cfg", valuer);
    }

    private static string ProblemCfg(ConversionContext ctx, int width, bool hasAnswers, string? checker, string? interactor)
    {
        ProblemInfo info = ctx.Info;
        var sb = new StringBuilder("[problem]\n");
        if (info.InputFile is { } input && input != ProblemInfo.Stdin && input != "нет") sb.Append("input_file = ").Append(Quote(input)).Append('\n');
        else sb.Append("use_stdin = 1\n");
        if (info.OutputFile is { } output && output != ProblemInfo.Stdout && output != "нет") sb.Append("output_file = ").Append(Quote(output)).Append('\n');
        else sb.Append("use_stdout = 1\n");
        sb.Append("use_corr = ").Append(hasAnswers ? 1 : 0).Append('\n');

        if (info.TimeLimitMillis != null)
        {
            long ms = info.TimeLimitMillis.Value;
            sb.Append(ms % 1000 == 0 ? $"time_limit = {ms / 1000}\n" : $"time_limit_millis = {ms}\n");
        }
        else ctx.Warn("В исходной задаче нет лимита времени: time_limit не записан.");
        if (info.MemoryLimitBytes != null) sb.Append("max_vm_size = ").Append(OutputFormat.EjudgeMemory(info.MemoryLimitBytes.Value)).Append('\n');
        else ctx.Warn("В исходной задаче нет лимита памяти: max_vm_size не записан.");

        if (!string.IsNullOrWhiteSpace(info.Name))
        {
            sb.Append("long_name = ").Append(Quote(info.Name)).Append('\n');
            sb.Append("internal_name = ").Append(Quote(OutputFormat.Slug(info.Name))).Append('\n');
        }
        sb.Append("test_pat = ").Append(Quote($"%0{width}d")).Append('\n');
        if (hasAnswers) sb.Append("corr_pat = ").Append(Quote($"%0{width}d.a")).Append('\n');
        if (checker != null) sb.Append("check_cmd = ").Append(Quote(Command(checker))).Append('\n');
        if (interactor != null) sb.Append("interactor_cmd = ").Append(Quote(Command(interactor))).Append('\n');
        return sb.ToString();
    }

    /// <summary>valuer.cfg нужен только если есть группы или баллы. Без них все тесты равноправны и достаточно problem.cfg.</summary>
    private static string? ValuerCfg(ConversionContext ctx, ConversionPlan plan)
    {
        var sb = new StringBuilder();
        if (plan.Groups.Count > 0)
        {
            foreach (PlannedGroup g in plan.Groups.Where(g => g.Tests.Count > 0))
            {
                int first = g.Tests[0].Index;
                int last = g.Tests[^1].Index;
                int? points = g.Points ?? PointsOfTests(g.Tests);
                var scores = g.Tests.Select(t => t.Source.Points).Distinct().ToList();
                if (scores.Count > 1) ctx.Warn($"EJUDGE: группа {g.Id} имеет разные баллы тестов; сохранён общий балл группы.");
                AppendGroup(sb, g.Id, first, last, points ?? 0, g.Requires.Where(r => r.Tests.Count > 0).Select(r => r.Id), scores.Count == 1 ? scores[0] : null);
            }
            if (plan.Ungrouped.Count > 0)
            {
                var used = plan.Groups.Select(g => g.Id).ToHashSet();
                int nextId = 1;
                foreach (var t in plan.Ungrouped)
                {
                    while (!used.Add(nextId.ToString())) nextId++;
                    AppendGroup(sb, nextId.ToString(), t.Index, t.Index, t.Source.Points ?? 0, Array.Empty<string>(), t.Source.Points);
                }
            }
            return sb.Length == 0 ? null : sb.ToString();
        }
        if (!plan.Tests.Any(t => t.Source.Points is > 0)) return null;
        // Баллы за отдельные тесты без групп: каждому тесту своя группа.
        foreach (PlannedTest t in plan.Tests) AppendGroup(sb, t.Index.ToString(), t.Index, t.Index, t.Source.Points ?? 0, Array.Empty<string>(), t.Source.Points);
        return sb.ToString();
    }

    private static void AppendGroup(StringBuilder sb, string id, int first, int last, int score, IEnumerable<string> requires, int? testScore = null)
    {
        sb.Append("group ").Append(id).Append(" {\n");
        sb.Append("  tests ").Append(first).Append('-').Append(last).Append(";\n");
        sb.Append("  score ").Append(score).Append(";\n");
        if (testScore.HasValue) sb.Append("  test_score ").Append(testScore.Value).Append(";\n");
        List<string> req = requires.ToList();
        if (req.Count > 0) sb.Append("  requires ").Append(string.Join(", ", req)).Append(";\n");
        sb.Append("}\n");
    }

    private static int? PointsOfTests(IReadOnlyList<PlannedTest> tests)
    {
        var points = tests.Select(t => t.Source.Points).Where(p => p != null).ToList();
        return points.Count == 0 ? null : points.Sum();
    }

    /// <summary>Исходный код EJUDGE компилирует сам и ссылается на него без расширения; исполняемый файл указывается как есть.</summary>
    private static string Command(string file) =>
        ConversionContext.IsSourceCode(file) ? Path.GetFileNameWithoutExtension(file) : file;

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", "") + "\"";
}
