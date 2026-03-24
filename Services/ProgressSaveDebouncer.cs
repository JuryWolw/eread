using System.Collections.Concurrent;
using EREAD.Models;

namespace EREAD.Services;

public sealed class ProgressSaveDebouncer : IProgressSaveDebouncer
{
    private readonly LibraryStorageService _storage;

    // Настройки (можно подкрутить)
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan MinGapBetweenSaves = TimeSpan.FromMilliseconds(1200);

    private sealed class Entry
    {
        public readonly object Gate = new();
        public CancellationTokenSource? Cts;

        public LibraryBook? LatestBook;
        public DateTime LastSaveUtc = DateTime.MinValue;

        // Таск сохранения "хвостом" (чтобы Flush мог подождать корректно)
        public Task? PendingTask;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public ProgressSaveDebouncer(LibraryStorageService storage)
    {
        _storage = storage;
    }

    public void Submit(LibraryBook book)
    {
        if (book == null) return;
        if (string.IsNullOrWhiteSpace(book.Id)) return;

        var entry = _entries.GetOrAdd(book.Id, _ => new Entry());

        CancellationToken token;

        lock (entry.Gate)
        {
            entry.LatestBook = book;

            entry.Cts?.Cancel();
            entry.Cts?.Dispose();
            entry.Cts = new CancellationTokenSource();
            token = entry.Cts.Token;

            entry.PendingTask = DebouncedSaveAsync(entry, token);
        }
    }

    public async Task FlushAsync(string bookId)
    {
        if (string.IsNullOrWhiteSpace(bookId))
            return;

        if (!_entries.TryGetValue(bookId, out var entry))
            return;

        LibraryBook? toSave;
        Task? pending;

        lock (entry.Gate)
        {
            entry.Cts?.Cancel();
            toSave = entry.LatestBook;
            pending = entry.PendingTask;
        }

        // подождать текущую задачу (если вдруг она уже ушла в сохранение)
        if (pending != null)
        {
            try { await pending; }
            catch { /* ignore */ }
        }

        if (toSave == null) return;

        try
        {
            await _storage.UpsertAsync(toSave);
            lock (entry.Gate)
            {
                entry.LastSaveUtc = DateTime.UtcNow;
            }
        }
        catch
        {
            // не валим приложение
        }
    }

    private async Task DebouncedSaveAsync(Entry entry, CancellationToken token)
    {
        try
        {
            await Task.Delay(DebounceDelay, token);

            // min gap между фактическими записями
            var now = DateTime.UtcNow;
            TimeSpan extra = TimeSpan.Zero;

            lock (entry.Gate)
            {
                var since = now - entry.LastSaveUtc;
                if (since < MinGapBetweenSaves)
                    extra = MinGapBetweenSaves - since;
            }

            if (extra > TimeSpan.Zero)
                await Task.Delay(extra, token);

            token.ThrowIfCancellationRequested();

            LibraryBook? book;
            lock (entry.Gate)
            {
                book = entry.LatestBook;
            }

            if (book == null)
                return;

            await _storage.UpsertAsync(book);

            lock (entry.Gate)
            {
                entry.LastSaveUtc = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            // норма: пришёл новый Submit
        }
        catch
        {
            // не валим приложение
        }
    }
}
