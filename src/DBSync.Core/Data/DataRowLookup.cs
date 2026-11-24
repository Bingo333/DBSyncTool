using System.Globalization;
using DBSync.Core.Models;
using DBSync.Core.SqlGenerators;

namespace DBSync.Core.Data;

/// <summary>
/// 按主键从数据库读取指定行的完整数据，
/// 用于把 UPDATE 裁剪成只更新有差异的字段。
///</summary>
public static class DataRowLookup
{
    /// <summary>
    /// 主键过滤条件最多包含的行数，超出后改为全表读取再按主键筛选，避免 SQL 过长
    /// </summary>
    private const int MaxFilteredRows = 200;

    /// <summary>
    /// 读取指定主键对应行的完整数据。
    /// </summary>
    /// <param name="reader">完整行数据读取器</param>
    /// <param name="connection">数据库连接配置</param>
    /// <param name="table">表元数据</param>
    /// <param name="rows">需要读取的行（使用其主键值）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主键字符串 → 行数据</returns>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>> ReadByPrimaryKeysAsync(
        IFullRowReader reader,
        DatabaseConnection connection,
        TableModel table,
        IReadOnlyList<RowHash> rows,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);
        if (rows.Count == 0 || table.PrimaryKeyColumns.Count == 0)
            return result;

        var keys = rows.Select(r => r.PrimaryKeyString).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var whereClause = rows.Count <= MaxFilteredRows
            ? BuildPrimaryKeyFilter(connection.DbType, table, rows)
            : null;

        // 主键值本身可能带分号，此时放弃过滤条件改为全表读取
        if (whereClause is not null && whereClause.Contains(';'))
            whereClause = null;

        await foreach (var row in reader.ReadRowsAsync(connection, table, whereClause, cancellationToken))
        {
            var key = SqlGeneratorRows.BuildPrimaryKeyString(table, row);
            if (keys.Contains(key))
                result[key] = row;
        }

        return result;
    }

    /// <summary>
    /// 构造按主键过滤的 WHERE 子句（不含 WHERE 关键字）。
    /// </summary>
    /// <param name="dbType">数据库类型</param>
    /// <param name="table">表元数据</param>
    /// <param name="rows">需要匹配的行</param>
    /// <returns>WHERE 子句</returns>
    public static string? BuildPrimaryKeyFilter(DatabaseType dbType, TableModel table, IReadOnlyList<RowHash> rows)
    {
        if (rows.Count == 0 || table.PrimaryKeyColumns.Count == 0)
            return null;

        var columnTypes = table.Columns.ToDictionary(c => c.Name, c => c.ColumnType, StringComparer.OrdinalIgnoreCase);
        var conditions = new List<string>(rows.Count);

        foreach (var row in rows)
        {
            var parts = new List<string>(table.PrimaryKeyColumns.Count);
            foreach (var primaryKey in table.PrimaryKeyColumns)
            {
                row.PrimaryKeyValues.TryGetValue(primaryKey, out var value);
                var columnType = columnTypes.GetValueOrDefault(primaryKey);
                var columnName = DbDialectSupport.QuoteIdentifier(dbType, primaryKey);
                parts.Add($"{columnName} = {FormatLiteral(columnType, value)}");
            }

            if (parts.Count > 0)
                conditions.Add($"({string.Join(" AND ", parts)})");
        }

        return conditions.Count == 0 ? null : string.Join(" OR ", conditions);
    }

    /// <summary>
    /// 按列类型格式化字面量：数值列不加引号，其余按字符串转义。
    /// </summary>
    /// <param name="columnType">列类型</param>
    /// <param name="value">列值</param>
    /// <returns>SQL 字面量</returns>
    private static string FormatLiteral(DbColumnType? columnType, string? value)
    {
        if (value is null)
            return "NULL";

        var isNumericColumn = columnType is DbColumnType.Integer or DbColumnType.Decimal or DbColumnType.Float;
        if (isNumericColumn && decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
            return value;

        return $"'{value.Replace("'", "''")}'";
    }
}
