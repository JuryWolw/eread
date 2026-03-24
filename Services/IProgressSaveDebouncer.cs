using EREAD.Models;

namespace EREAD.Services;

public interface IProgressSaveDebouncer
{
    /// <summary>
    /// Поставить сохранение прогресса в дебаунс-очередь.
    /// Должно быть максимально "легким" и не блокировать UI.
    /// </summary>
    void Submit(LibraryBook book);

    /// <summary>
    /// Форсировать сохранение накопленного прогресса по книге (сброс дебаунса).
    /// </summary>
    Task FlushAsync(string bookId);
}
