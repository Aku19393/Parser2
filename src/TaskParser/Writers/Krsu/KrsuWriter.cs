using System.Xml.Linq;
using TaskParser.Model;

namespace TaskParser.Writers.Krsu;

/// <summary>
/// Пишет пакет KRSU: в корне testinfo.xml, рядом файлы тестов input01.txt / output01.txt, чекер и условие.
/// Группы: у теста в KRSU ровно одна группа, поэтому тест, входящий в несколько групп, остаётся в первой.
/// </summary>
public sealed class KrsuWriter : IProblemWriter
{
    public string FormatName => "KRSU";

    public void Write(ConversionContext ctx)
    {
        ProblemInfo info = ctx.Info;
        ConversionPlan plan = ConversionPlan.Create(info, GroupIdStyle.Preserve);
        foreach (string w in plan.Warnings) ctx.Warn(w);
        if (plan.HasOverlaps)
        {
            ctx.Warn("KRSU: у теста может быть только одна группа, поэтому тесты, входившие в несколько групп, оставлены в первой из них.");
        }
        if (info.InputFile is { } input && input != ProblemInfo.Stdin || info.OutputFile is { } output && output != ProblemInfo.Stdout)
        {
            ctx.Warn($"KRSU не хранит имена файлов ввода и вывода (в исходной задаче: {info.InputFile ?? "-"} / {info.OutputFile ?? "-"}).");
        }

        var root = new XElement("testinfo");
        string? checker = ctx.CopyProgram(info.CheckerFile, "checker", "проверяющей программы");
        if (checker != null)
        {
            root.Add(new XElement("checker", checker));
            if (ConversionContext.IsSourceCode(checker))
            {
                ctx.Warn($"Файл проверяющей программы {checker} - исходный код; KRSU ожидает исполняемый файл, его нужно собрать.");
            }
        }
        else
        {
            ctx.Warn("В исходной задаче не указана проверяющая программа файлом (возможно, стандартная проверка): в testinfo.xml нет <checker>.");
        }
        string? interactor = ctx.CopyProgram(info.InteractorFile, "interactor", "интерактора");
        if (interactor != null) root.Add(new XElement("interactor", interactor));

        string? statement = WriteStatement(ctx);
        if (statement != null) root.Add(new XElement("problem", statement));

        if (info.MemoryLimitBytes != null) root.Add(new XElement("memorylimit", info.MemoryLimitBytes.Value));
        else ctx.Warn("В исходной задаче нет лимита памяти: <memorylimit> не записан.");
        if (info.TimeLimitMillis != null) root.Add(new XElement("timelimit", info.TimeLimitMillis.Value));
        else ctx.Warn("В исходной задаче нет лимита времени: <timelimit> не записан.");
        root.Add(new XElement("testversion", 1));
        root.Add(new XElement("runtype", RunType(plan)));

        foreach (PlannedGroup g in plan.Groups)
        {
            int? points = g.Points ?? SumPoints(g);
            root.Add(new XElement("group",
                new XAttribute("id", g.Id),
                new XAttribute("points", points ?? 0),
                new XAttribute("prereq", string.Join(",", g.Requires.Select(r => r.Id)))));
        }

        int width = plan.NumberWidth;
        foreach (PlannedTest t in plan.Tests)
        {
            string number = OutputFormat.Number(t.Index, width);
            string inputName = $"input{number}.txt";
            string outputName = $"output{number}.txt";
            ctx.CopyTestSide(t.Source.Index, "вход", t.Source.InputPath, t.Source.InputText, inputName);
            ctx.CopyTestSide(t.Source.Index, "ответ", t.Source.OutputPath, t.Source.OutputText, outputName);
            var test = new XElement("test", new XAttribute("input", inputName), new XAttribute("output", outputName));
            if (t.Group != null) test.Add(new XAttribute("groupid", t.Group.Id));
            test.Add(new XAttribute("points", t.Source.Points ?? 0));
            root.Add(test);
        }
        ctx.ReportMissingTestFiles();
        ctx.WriteText("testinfo.xml", OutputFormat.Xml(new XDocument(root)));
    }

    /// <summary>0 - до первого упавшего теста, 1 - все тесты, 2 - по группам (как в описании формата).</summary>
    private static int RunType(ConversionPlan plan)
    {
        if (plan.Groups.Count > 0) return 2;
        return plan.Tests.Any(t => t.Source.Points is > 0) ? 1 : 0;
    }

    private static int? SumPoints(PlannedGroup g)
    {
        var points = g.Tests.Select(t => t.Source.Points).Where(p => p != null).ToList();
        return points.Count == 0 ? null : points.Sum();
    }

    /// <summary>Файл условия копируется как problem.расширение; если условие есть только текстом в описании (CATS), записывается problem.txt.</summary>
    private static string? WriteStatement(ConversionContext ctx)
    {
        StatementContent? statement = Statements.Find(ctx.Info, ctx.Source);
        if (statement == null) return null;
        if (statement.FilePath != null)
        {
            string name = "problem" + Path.GetExtension(statement.FilePath).ToLowerInvariant();
            return ctx.Copy(statement.FilePath, name) ? name : null;
        }
        ctx.WriteText("problem.txt", string.Join("\n", statement.Lines) + "\n");
        return "problem.txt";
    }
}
