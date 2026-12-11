using System.IO;

namespace MoveMentorChess.App.ViewModels;

internal static class PgnImportFileReader
{
    internal const int MaxMiB = 8;
    internal const int MaxBytes = MaxMiB * 1024 * 1024;

    internal static async Task<string?> ReadAsync(Func<Task<Stream>> openRead, CancellationToken cancellationToken = default)
    {
        await using Stream source = await openRead().ConfigureAwait(false);
        using MemoryStream data = new();
        byte[] buffer = new byte[16 * 1024];

        // Request at most one byte beyond the limit, including on non-seekable streams.
        while (true)
        {
            int readSize = Math.Min(buffer.Length, MaxBytes + 1 - (int)data.Length);
            int bytesRead = await source.ReadAsync(buffer.AsMemory(0, readSize), cancellationToken).ConfigureAwait(false);
            if (bytesRead == 0)
            {
                data.Position = 0;
                using StreamReader reader = new(data, leaveOpen: true);
                return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            }

            if (data.Length + bytesRead > MaxBytes)
            {
                return null;
            }

            data.Write(buffer, 0, bytesRead);
        }
    }
}
