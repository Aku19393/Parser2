using System.Xml.Linq;
using TaskParser.Model;

namespace TaskParser.Writers.Cats;

/// <summary>
/// Пишет пакет CATS: в корне ровно один XML-файл с описанием задачи, рядом файлы тестов tests/NN.in и tests/NN.out,
/// проверяющая программа и вложение с условием. Группы тестов записываются как &lt;Testset&gt;;
/// в отличие от других форматов, в CATS наборы могут пересекаться, поэтому тесты в них не переставляются по группам.
/// </summary>
public sealed class CatsWriter : IProblemWriter
{
    public string FormatName => "CATS";

    public void Write(ConversionContext ctx)
    {
        ProblemInfo info = ctx.Info;
        ConversionPlan plan = ConversionPlan.Create(info, GroupIdStyle.Named);
        foreach (string w in plan.Warnings) ctx.Warn(w);
        foreach (var g in plan.Groups.Where(g => g.AllTestIndices.Count == 0)) ctx.Warn($"CATS: пустая группа {g.OldId} и зависимости на неё не записываются.");

        string title = info.Name ?? "Задача";
        var problem = new XElement("Problem",
            new XAttribute("title", title),
            new XAttribute("lang", OutputFormat.HasCyrillic(title) ? "ru" : "en"));
        if (info.TimeLimitMillis != null) problem.Add(new XAttribute("tlimit", OutputFormat.Seconds(info.TimeLimitMillis.Value)));
        else ctx.Warn("В исходной задаче нет лимита времени: атрибут tlimit не записан.");
        if (info.MemoryLimitBytes != null) problem.Add(new XAttribute("mlimit", OutputFormat.CatsMemory(info.MemoryLimitBytes.Value)));
        else ctx.Warn("В исходной задаче нет лимита памяти: атрибут mlimit не записан.");
        problem.Add(new XAttribute("inputFile", FileName(info.InputFile, "*STDIN")));
        problem.Add(new XAttribute("outputFile", FileName(info.OutputFile, "*STDOUT")));

        WriteStatement(ctx, problem);

        string? checker = ctx.CopyProgram(info.CheckerFile, "checker", "проверяющей программы");
        if (checker != null)
        {
            problem.Add(new XElement("Checker", new XAttribute("name", "checker"), new XAttribute("src", checker), new XAttribute("style", "testlib")));
            if (!ConversionContext.IsSourceCode(checker))
            {
                ctx.Warn($"Файл проверяющей программы {checker} - не исходный код; CATS ожидает исходник (атрибут src), его нужно заменить.");
            }
        }
        else
        {
            ctx.Warn("В исходной задаче не указана проверяющая программа файлом (возможно, стандартная проверка): в описании CATS нет <Checker>.");
        }
        string? interactor = ctx.CopyProgram(info.InteractorFile, "interactor", "интерактора");
        if (interactor != null)
        {
            problem.Add(new XElement("Interactor", new XAttribute("name", "interactor"), new XAttribute("src", interactor)));
            problem.Add(new XElement("Run", new XAttribute("method", "interactive")));
        }

        int width = plan.NumberWidth;
        foreach (PlannedTest t in plan.Tests.OrderBy(x => x.Index))
        {
            string number = OutputFormat.Number(t.Index, width);
            string inputName = $"tests/{number}.in";
            string outputName = $"tests/{number}.out";
            ctx.CopyTestSide(t.Source.Index, "вход", t.Source.InputPath, t.Source.InputText, inputName);
            ctx.CopyTestSide(t.Source.Index, "ответ", t.Source.OutputPath, t.Source.OutputText, outputName);
            var test = new XElement("Test", new XAttribute("rank", t.Index));
            if (t.Source.Points != null) test.Add(new XAttribute("points", t.Source.Points.Value));
            test.Add(new XElement("In", new XAttribute("src", inputName)));
            test.Add(new XElement("Out", new XAttribute("src", outputName)));
            problem.Add(test);
        }
        ctx.ReportMissingTestFiles();

        foreach (PlannedGroup g in plan.Groups.Where(g => g.AllTestIndices.Count > 0))
        {
            var set = new XElement("Testset",
                new XAttribute("name", g.Id),
                new XAttribute("tests", OutputFormat.Ranges(g.AllTestIndices)));
            if (g.Points != null) set.Add(new XAttribute("points", g.Points.Value));
            var requires = g.Requires.Where(r => r.AllTestIndices.Count > 0).Select(r => r.Id).ToList();
            if (requires.Count > 0) set.Add(new XAttribute("depends_on", string.Join(",", requires)));
            if (!string.IsNullOrWhiteSpace(g.Name)) set.Add(new XAttribute("comment", g.Name));
            problem.Add(set);
        }

        string fileName = OutputFormat.Slug(info.Name, "task") + ".xml";
        var document = new XDocument(new XElement("CATS", new XAttribute("version", "1.5"), problem));
        ctx.WriteText(fileName, OutputFormat.Xml(document));
    }

    private static string FileName(string? value, string standard) => value switch
    {
        null or ProblemInfo.Stdin or ProblemInfo.Stdout => standard,
        _ => value,
    };

    /// <summary>
    /// Файл условия (pdf, tex, ...) прикладывается как вложение и подключается атрибутом attachment, как предусмотрено форматом.
    /// Текст, собранный из описания, и запасной вариант без условия записываются прямо в &lt;ProblemStatement&gt;.
    /// </summary>
    private static void WriteStatement(ConversionContext ctx, XElement problem)
    {
        StatementContent? statement = Statements.Find(ctx.Info, ctx.Source);
        if (statement?.FilePath != null)
        {
            // в подпапке: в корне пакета CATS должен быть ровно один XML-файл, а условие может оказаться .xml/.html
            string target = "attachments/statement" + Path.GetExtension(statement.FilePath).ToLowerInvariant();
            if (ctx.Copy(statement.FilePath, target))
            {
                problem.Add(new XElement("Attachment", new XAttribute("name", "statement"), new XAttribute("src", target)));
                problem.Add(new XElement("ProblemStatement", new XAttribute("attachment", "statement")));
                return;
            }
        }
        IEnumerable<string> lines = statement is { Lines.Count: > 0 }
            ? statement.Lines
            : new[] { "Условие задачи не найдено в исходном пакете." };
        var text = new XElement("ProblemStatement");
        foreach (string line in lines.Where(l => l.Length > 0)) text.Add(new XElement("p", line));
        problem.Add(text);
    }
}
