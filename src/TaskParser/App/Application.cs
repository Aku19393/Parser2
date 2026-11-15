using System.IO.Compression;
using TaskParser.Conversion;
using TaskParser.Model;
using TaskParser.Output;
using TaskParser.Pkg;

namespace TaskParser.App;

/// <summary>
/// Сценарий работы программы: разобрать аргументы, открыть пакет, выбрать парсер, вывести результат.
/// Все зависимости приходят снаружи (DIP), поэтому класс легко проверить в тестах.
/// </summary>
public sealed class Application
{
    public const int ExitOk = 0;
    public const int ExitError = 1;
    public const int ExitUsage = 2;

    private readonly ParserRegistry registry;
    private readonly IPackageOpener opener;
    private readonly IProblemPrinter printer;
    private readonly ConversionService? converter;

    /// <param name="converter">нужен для режима конвертации (4 аргумента); без него доступен только просмотр пакета (2 аргумента)</param>
    public Application(ParserRegistry registry, IPackageOpener opener, IProblemPrinter printer, ConversionService? converter = null)
    {
        this.registry = registry;
        this.opener = opener;
        this.printer = printer;
        this.converter = converter;
    }

    public int Run(string[] args, TextWriter output, TextWriter error)
    {
        var positional = new List<string>();
        bool brief = false;
        foreach (string arg in args)
        {
            // По умолчанию выводится всё: и таблицы тестов, и тексты. --tests оставлен для совместимости.
            if (arg == "--tests" || arg == "-t") continue;
            if (arg == "--brief" || arg == "-b") brief = true;
            else if (arg.StartsWith('-')) return Usage(error, "Неизвестный параметр: " + arg);
            else positional.Add(arg);
        }
        if (positional.Count == 4 && converter != null) return Convert(positional, output, error);
        if (positional.Count != 2) return Usage(error, null);

        string format = positional[0];
        IProblemParser? parser = registry.Find(format);
        if (parser == null) return Usage(error, $"Неизвестный формат '{format}'");

        try
        {
            using IPackageSource source = opener.Open(positional[1]);
            ProblemInfo info = parser.Parse(source);
            printer.Print(info, output, new PrintOptions(!brief, !brief));
            return ExitOk;
        }
        catch (ParseException e)
        {
            error.WriteLine("Ошибка разбора: " + e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error.WriteLine("Ошибка чтения: " + e.Message);
        }
        return ExitError;
    }

    /// <summary>Режим конвертации: Program [FORMAT_FROM] [FORMAT_TO] [PACKAGE_1] [PACKAGE_2].</summary>
    private int Convert(List<string> args, TextWriter output, TextWriter error)
    {
        string from = args[0], to = args[1], sourcePath = args[2], targetPath = args[3];
        if (!converter!.KnowsSource(from)) return Usage(error, $"Неизвестный исходный формат '{from}'");
        if (!converter.KnowsTarget(to)) return Usage(error, $"Неизвестный целевой формат '{to}'");
        if (Path.GetFullPath(sourcePath).TrimEnd('/', '\\') == Path.GetFullPath(targetPath).TrimEnd('/', '\\'))
        {
            return Usage(error, "PACKAGE_1 и PACKAGE_2 совпадают: новый пакет нельзя писать поверх исходного");
        }
        try
        {
            ConversionResult r = converter.Convert(from, to, sourcePath, targetPath);
            output.WriteLine($"Конвертация {r.From} -> {r.To} выполнена.");
            output.WriteLine($"  Исходный пакет: {sourcePath}");
            output.WriteLine($"  Новый пакет:    {targetPath}");
            output.WriteLine($"  Тестов: {r.Tests}, групп: {r.Groups}, файлов записано: {r.FilesWritten}");
            if (r.Warnings.Count > 0)
            {
                output.WriteLine("Предупреждения:");
                foreach (string w in r.Warnings) output.WriteLine("  ! " + w);
            }
            return ExitOk;
        }
        catch (ParseException e)
        {
            error.WriteLine("Ошибка разбора: " + e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error.WriteLine("Ошибка: " + e.Message);
        }
        return ExitError;
    }

    private int Usage(TextWriter error, string? problem)
    {
        if (problem != null) error.WriteLine("Ошибка: " + problem);
        if (converter != null)
        {
            error.WriteLine("Использование:");
            error.WriteLine("  Конвертация:  Program [FORMAT_FROM] [FORMAT_TO] [PACKAGE_1] [PACKAGE_2]");
            error.WriteLine("  Просмотр:     Program [FORMAT] [PACKAGE] [--brief]");
            error.WriteLine();
            error.WriteLine("  FORMAT_FROM  формат исходного пакета: " + string.Join(", ", converter.SourceFormats));
            error.WriteLine("  FORMAT_TO    формат нового пакета:    " + string.Join(", ", converter.TargetFormats));
            error.WriteLine("  PACKAGE_1    исходный пакет (ZIP-архив или папка)");
            error.WriteLine("  PACKAGE_2    новый пакет: путь с расширением .zip - архив, иначе папка (она должна быть пустой или не существовать)");
        }
        else
        {
            error.WriteLine("Использование: Program [FORMAT] [PACKAGE] [--brief]");
        }
        error.WriteLine("  FORMAT   формат пакета: " + string.Join(", ", registry.Formats));
        error.WriteLine("  PACKAGE  путь к ZIP-архиву пакета (можно и к распакованной папке)");
        error.WriteLine("  --brief  краткий вывод: без таблиц тестов и текстов условия (по умолчанию выводятся все данные)");
        return ExitUsage;
    }
}
