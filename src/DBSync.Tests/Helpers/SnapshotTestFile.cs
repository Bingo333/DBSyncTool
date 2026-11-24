using System.IO.Compression;
using DBSync.Core.Snapshot;

namespace DBSync.Tests.Helpers;

/// <summary>
/// 构造加密 .dbsync 文件的测试辅助工具。
/// </summary>
internal static class SnapshotTestFile
{
    /// <summary>
    /// 写出一个加密快照文件。
    /// </summary>
    /// <param name="password">加密密码</param>
    /// <param name="entries">条目名到文本内容；以 .gz 结尾的条目会自动 gzip 压缩</param>
    /// <returns>临时文件路径</returns>
    internal static string Create(string password, params (string Name, string Content)[] entries)
    {
        var path = Path.Combine(Path.GetTempPath(), $"dbsync-test-{Guid.NewGuid():N}.dbsync");
        using var fileStream = File.Create(path);
        var header = SnapshotFileFormat.WriteHeaderAsync(fileStream, null).GetAwaiter().GetResult();

        using (var cryptoStream = SnapshotFileFormat.CreateEncryptStream(fileStream, password, header))
        {
            using var archive = new ZipArchive(cryptoStream, ZipArchiveMode.Create);
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                using var entryStream = entry.Open();

                // 行指纹（.fp）与完整数据（.csv.gz）在快照内部都是 gzip 压缩的
                if (name.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".fp", StringComparison.OrdinalIgnoreCase))
                {
                    using var gzipStream = new GZipStream(entryStream, CompressionMode.Compress);
                    using var writer = new StreamWriter(gzipStream);
                    writer.Write(content);
                }
                else
                {
                    using var writer = new StreamWriter(entryStream);
                    writer.Write(content);
                }
            }
        }

        return path;
    }
}
