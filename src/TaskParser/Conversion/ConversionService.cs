using TaskParser.App;
using TaskParser.Model;
using TaskParser.Pkg;
using TaskParser.Writers;

namespace TaskParser.Conversion;

/// <summary>Итог конвертации для вывода пользователю.</summary>
public sealed record ConversionResult(
    string From, string To, string SourcePackage, string TargetPackage,
    int Tests, int Groups, int FilesWritten, IReadOnlyList<string> Warnings);

/// <summary>
/// Конвертация пакета из одного формата в другой: разобрать исходный пакет парсером формата-источника,
/// записать результат писателем целевого формата. Все зависимости приходят снаружи (DIP): реестры форматов,
/// открытие исходного пакета и создание нового пакета.
/// </summary>
public sealed class ConversionService
{
    private readonly ParserRegistry parsers;
    private readonly WriterRegistry writers;
    private readonly IPackageOpener opener;
    private readonly IPackageSinkFactory sinks;

    public ConversionService(ParserRegistry parsers, WriterRegistry writers, IPackageOpener opener, IPackageSinkFactory sinks)
    {
        this.parsers = parsers;
        this.writers = writers;
        this.opener = opener;
        this.sinks = sinks;
    }

    public bool KnowsSource(string format) => parsers.Find(format) != null;
    public bool KnowsTarget(string format) => writers.Find(format) != null;

    public IReadOnlyList<string> SourceFormats => parsers.Formats;
    public IReadOnlyList<string> TargetFormats => writers.Formats;

    /// <exception cref="ArgumentException">неизвестный формат</exception>
    /// <exception cref="ParseException">исходный пакет не соответствует формату</exception>
    /// <exception cref="IOException">пакет не прочитан или не записан</exception>
    public ConversionResult Convert(string from, string to, string sourcePath, string targetPath)
    {
        IProblemParser parser = parsers.Find(from) ?? throw new ArgumentException($"Неизвестный исходный формат '{from}'");
        IProblemWriter writer = writers.Find(to) ?? throw new ArgumentException($"Неизвестный целевой формат '{to}'");

        using IPackageSource source = opener.Open(sourcePath);
        ProblemInfo info = parser.Parse(source);

        PackageValidation.CheckModel(info);
        using var staged = new StagedPackage(sourcePath, targetPath);
        IPackageSink sink = sinks.Create(staged.PathName);
        var context = new ConversionContext(info, source, sink);
        bool done = false;
        try
        {
            foreach (string w in info.Warnings) context.Warn("Исходный пакет: " + w);
            if (info.AdditionalTestSets.Count > 0)
            {
                string others = string.Join(", ", info.AdditionalTestSets.Select(s => s.Name));
                context.Warn($"В исходном пакете несколько наборов тестов: перенесён только основной, остальные не переносятся ({others}).");
            }
            writer.Write(context);
            done = true;
        }
        finally
        {
            if (done) sink.Dispose();
            else sink.Discard();
        }
        IProblemParser targetParser = parsers.Find(to) ?? throw new ParseException("Нет парсера для проверки выходного формата.");
        using (IPackageSource result = opener.Open(staged.PathName))
        {
            PackageValidation.CheckResult(info, source, targetParser.Parse(result), result);
        }
        staged.Publish();
        return new ConversionResult(parser.FormatName, writer.FormatName, source.Name, Path.GetFileName(targetPath),
            info.Tests.Count, info.Groups.Count, context.FilesWritten, context.Warnings);
    }
}
