using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using DBSync.Core.Models;

namespace DBSync.Core.Snapshot;

/// <summary>
/// 打开一次 .dbsync 文件后按表读取数据的实现。
/// </summary>
public sealed class SnapshotTableDataReader : ISnapshotTableDataReader
{
    private const string CorruptMessage = "密码错误或 .dbsync 文件已损坏。";

    /// <inheritdoc />
    public async Task<ISnapshotTableDataSession> OpenAsync(
        string filePath,
        string password,
        CancellationToken cancellationToken = default)
    {
        Stream? cryptoStream = null;
        var fileStream = File.OpenRead(filePath);

        try
        {
            var header = await SnapshotFileFormat.ReadHeaderAsync(fileStream);
            cryptoStream = SnapshotFileFormat.CreateDecryptStream(fileStream, password, header);
            var archive = new ZipArchive(cryptoStream, ZipArchiveMode.Read);
            return new SnapshotTableDataSession(fileStream, cryptoStream, archive);
        }
        catch (Exception ex)
        {
            // 打开失败时必须释放文件句柄，否则文件会一直被占用
            cryptoStream?.Dispose();
            fileStream.Dispose();

            if (ex is InvalidOperationException)
                throw;

            if (ex is InvalidDataException or JsonException or CryptographicException)
                throw new InvalidOperationException(CorruptMessage, ex);

            throw;
        }
    }

    /// <summary>
    /// 会话实现：持有解密流与 ZIP 包，按表名读取条目。
    /// </summary>
    private sealed class SnapshotTableDataSession(
        Stream fileStream,
        Stream cryptoStream,
        ZipArchive archive) : ISnapshotTableDataSession
    {
        private bool _disposed;

        public async Task<IReadOnlyList<RowHash>> ReadFingerprintsAsync(
            string tableName,
            CancellationToken cancellationToken = default)
        {
            var entry = FindEntry($"data_fingerprint/{tableName}.fp");
            if (entry is null)
                return [];

            return await ExecuteAsync(() => SnapshotLoader.ReadFingerprintsAsync(entry, cancellationToken));
        }

        public async Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> ReadFullDataAsync(
            string tableName,
            CancellationToken cancellationToken = default)
        {
            var entry = FindEntry($"data_full/{tableName}.csv.gz");
            if (entry is null)
                return [];

            return await ExecuteAsync(() => SnapshotLoader.ReadFullDataAsync(entry, cancellationToken));
        }

        private ZipArchiveEntry? FindEntry(string entryName)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return archive.GetEntry(entryName);
        }

        private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return await action();
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException or CryptographicException)
            {
                throw new InvalidOperationException(CorruptMessage, ex);
            }
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed)
                return ValueTask.CompletedTask;

            _disposed = true;
            archive.Dispose();
            cryptoStream.Dispose();
            fileStream.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
