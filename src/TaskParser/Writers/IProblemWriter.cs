namespace TaskParser.Writers;

/// <summary>
/// Писатель одного формата пакета: превращает единую модель задачи (<see cref="Model.ProblemInfo"/>) в файлы нового пакета.
/// Чтобы поддержать новый целевой формат, достаточно написать реализацию и зарегистрировать её в <c>WriterRegistry</c>;
/// парсеры, конвертер и остальные писатели менять не нужно.
/// </summary>
public interface IProblemWriter
{
    /// <summary>Имя формата, которое пользователь указывает в командной строке (KRSU, CATS, ...).</summary>
    string FormatName { get; }

    /// <exception cref="IOException">файлы пакета записать не удалось</exception>
    void Write(ConversionContext context);
}
