using System.Globalization;

namespace DBSync.Core.Data;

/// <summary>
/// 数据库值的统一文本格式化器：
/// 快照导出与全量行读取共用同一套格式，避免出现 'False'/‘2026/11/23 15:57:12’ 这类差异写法。
///</summary>
public static class DbValueFormatter
{
    /// <summary>
    /// 把数据库原始值格式化为写入快照/SQL 用的字符串。
    /// </summary>
    /// <param name="value">数据库原始值</param>
    /// <returns>字符串值，NULL 返回 null</returns>
    public static string? Format(object? value) => value switch
    {
        null or DBNull => null,
        DateTime dateTime => dateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("yyyy-MM-dd HH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
        TimeSpan timeSpan => timeSpan.ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture),
        bool boolean => boolean ? "1" : "0",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };
}
