using System.Xml.Linq;
using TaskParser.Model;

namespace TaskParser.Writers.Pcms2;

/// <summary>
/// Пишет пакет PCMS2 со сценарием проверки IOI (problem.xml: judging/script/testset/test-group). Выбран именно этот вариант,
/// потому что только он хранит группы тестов, баллы и зависимости групп (require-groups), которые есть во всех остальных форматах.
/// Файлы тестов лежат в tests/NN и tests/NN.a. Баллы группы = group-bonus + сумма баллов её тестов.
/// </summary>
public sealed class Pcms2Writer : IProblemWriter
{
    public string FormatName => "PCMS2";

    public void Write(ConversionContext ctx)
    {
        ProblemInfo info = ctx.Info;
        if (Statements.Find(info, ctx.Source) != null) ctx.Warn("Файл или текст условия не переносится в данном выходном формате.");
        ConversionPlan plan = ConversionPlan.Create(info, GroupIdStyle.Numeric);
        foreach (string w in plan.Warnings) ctx.Warn(w);
        if (plan.HasOverlaps)
        {
            ctx.Warn("PCMS2: тест входит только в одну группу, поэтому тесты, входившие в несколько групп, оставлены в первой из них.");
        }

        int width = plan.NumberWidth;
        string hashes = new('#', width);
        var testset = new XElement("testset", new XAttribute("name", "main"));
        if (IsFile(info.InputFile)) testset.Add(new XAttribute("input-name", info.InputFile!));
        if (IsFile(info.OutputFile)) testset.Add(new XAttribute("output-name", info.OutputFile!));
        testset.Add(new XAttribute("input-href", $"tests/{hashes}"));
        testset.Add(new XAttribute("answer-href", $"tests/{hashes}.a"));
        if (info.TimeLimitMillis != null) testset.Add(new XAttribute("time-limit", OutputFormat.IoiSeconds(info.TimeLimitMillis.Value)));
        else ctx.Warn("В исходной задаче нет лимита времени: атрибут time-limit не записан.");
        if (info.MemoryLimitBytes != null) testset.Add(new XAttribute("memory-limit", info.MemoryLimitBytes.Value));
        else ctx.Warn("В исходной задаче нет лимита памяти: атрибут memory-limit не записан.");

        foreach (PlannedGroup g in plan.Groups)
        {
            var group = new XElement("test-group");
            if (!string.IsNullOrWhiteSpace(g.Name)) group.Add(new XAttribute("comment", g.Name));
            group.Add(new XAttribute("score", "sum"));
            group.Add(new XAttribute("feedback", "outcome"));
            int sum = g.Tests.Sum(t => t.Source.Points ?? 0);
            bool preserveTotal = g.Points.HasValue && g.Points.Value < sum;
            if (preserveTotal) ctx.Warn($"PCMS2: сумма баллов тестов группы {g.Id} выше балла группы; сохранён балл группы, отдельные баллы обнулены.");
            int bonus = g.Points == null ? 0 : preserveTotal ? g.Points.Value : g.Points.Value - sum;
            group.Add(new XAttribute("group-bonus", bonus));
            group.Add(new XAttribute("require-previous", "false"));
            if (g.Requires.Count > 0)
            {
                group.Add(new XAttribute("require-groups", string.Join(" ", g.Requires.Select(r => r.Position))));
            }
            foreach (PlannedTest t in g.Tests)
            {
                var element = TestElement(ctx, t, width);
                if (preserveTotal) element.SetAttributeValue("points", 0);
                group.Add(element);
            }
            testset.Add(group);
        }
        foreach (PlannedTest t in plan.Ungrouped) testset.Add(TestElement(ctx, t, width));
        ctx.ReportMissingTestFiles();

        var script = new XElement("script", new XAttribute("type", "%ioi"), testset);
        AddProgram(ctx, script, "verifier", ctx.Info.CheckerFile, "checker", "проверяющей программы");
        AddProgram(ctx, script, "interactor", ctx.Info.InteractorFile, "interactor", "интерактора");

        var problem = new XElement("problem",
            new XAttribute("version", "1.0"),
            new XAttribute("id", OutputFormat.Slug(info.Name)),
            new XElement("judging", script));
        var document = new XDocument(problem);
        if (!string.IsNullOrWhiteSpace(info.Name)) problem.AddFirst(new XComment(" " + info.Name.Replace("--", "- -") + " "));
        ctx.WriteText("problem.xml", OutputFormat.Xml(document));
    }

    private static XElement TestElement(ConversionContext ctx, PlannedTest t, int width)
    {
        string number = OutputFormat.Number(t.Index, width);
        ctx.CopyTestSide(t.Source.Index, "вход", t.Source.InputPath, t.Source.InputText, $"tests/{number}");
        ctx.CopyTestSide(t.Source.Index, "ответ", t.Source.OutputPath, t.Source.OutputText, $"tests/{number}.a");
        return new XElement("test",
            new XAttribute("points", t.Source.Points ?? 0),
            new XAttribute("comment", t.Source.Comment ?? "manual"));
    }

    /// <summary>Проверяющая программа и интерактор: тип %testlib и исполняемый файл в корне пакета.</summary>
    private static void AddProgram(ConversionContext ctx, XElement script, string tag, string? sourcePath, string stem, string what)
    {
        string? file = ctx.CopyProgram(sourcePath, stem, what);
        if (file == null)
        {
            if (tag == "verifier")
            {
                ctx.Warn("В исходной задаче не указана проверяющая программа файлом (возможно, стандартная проверка): в problem.xml нет <verifier>.");
            }
            return;
        }
        if (ConversionContext.IsSourceCode(file))
        {
            ctx.Warn($"Файл {what} {file} - исходный код; PCMS2 ожидает исполняемый файл, его нужно собрать.");
        }
        script.Add(new XElement(tag, new XAttribute("type", "%testlib"),
            new XElement("binary", new XAttribute("executable-id", "exe.universal"), new XAttribute("file", file))));
    }

    private static bool IsFile(string? name) => !string.IsNullOrWhiteSpace(name) && name != ProblemInfo.Stdin && name != ProblemInfo.Stdout && name != "нет";
}
