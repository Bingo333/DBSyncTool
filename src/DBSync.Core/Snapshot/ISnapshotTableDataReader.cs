using DBSync.Core.Models;

namespace DBSync.Core.Snapshot;

/// <summary>
/// 快照按表读取器：打开一次 .dbsync 文件，按表名读取行指纹或完整行数据，
/// 避免加载时把所有表的数据一次性解压进内存。
///</summary>
public interface ISnapshotTableDataReader
{
    /// <summary>
    /// 打开一个快照会话，用完后释放。
    /// </summary>
    /// <param name="filePath">.dbsync 文件路径</param>
    /// <param name="password">解密密码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可按表读取数据的会话</returns>
    /// <exception cref="InvalidOperationException">密码错误或文件损坏时抛出</exception>
    Task<ISnapshotTableDataSession> OpenAsync(
        string filePath,
        string password,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 快照按表读取会话。
///</summary>
public interface ISnapshotTableDataSession : IAsyncDisposable
{
    /// <summary>
    /// 读取指定表的行指纹；该表未采集数据时返回空列表。
    /// </summary>
    /// <param name="tableName">表全名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>行指纹列表</returns>
    Task<IReadOnlyList<RowHash>> ReadFingerprintsAsync(
        string tableName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取指定表的完整行数据；该表未导出数据时返回空列表。
    /// </summary>
    /// <param name="tableName">表全名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>行数据列表</returns>
    Task<IReadOnlyList<IReadOnlyDictionary<string, string?>>> ReadFullDataAsync(
        string tableName,
        CancellationToken cancellationToken = default);
}
