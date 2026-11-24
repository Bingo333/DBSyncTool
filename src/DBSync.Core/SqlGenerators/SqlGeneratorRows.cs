using System.Globalization;
using DBSync.Core.Models;

namespace DBSync.Core.SqlGenerators;

public static class SqlGeneratorRows
{
    /// <summary>
    /// 解析新增行对应的完整行数据（用于生成 INSERT 语句的列值）。
    /// </summary>
    /// <param name="table">表结构定义</param>
    /// <param name="diff">数据差异</param>
    /// <param name="fullData">完整行数据（表名 → 行数据列表），可为空</param>
    /// <param name="tableKey">完整行数据中的表键，默认取 <see cref="TableModel.FullName"/></param>
    /// <returns>可生成 INSERT 的行数据</returns>
    public static IReadOnlyList<IReadOnlyDictionary<string, string?>> ResolveRowsToInsert(
        TableModel table,
        DataDiff diff,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>? fullData,
        string? tableKey = null)
    {
        if (fullData is null || !fullData.TryGetValue(tableKey ?? table.FullName, out var fullRows))
            return diff.RowsToInsert.Select(r => r.PrimaryKeyValues).ToList();

        var keys = diff.RowsToInsert
            .Select(r => r.PrimaryKeyString)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var matched = fullRows
            .Where(row => keys.Contains(BuildPrimaryKeyString(table, row)))
            .Select(row => NormalizeRowValues(table, row))
            .ToList();

        // 当完整数据匹配失败时，回退到主键数据
        return matched.Count > 0 ? matched : diff.RowsToInsert.Select(r => r.PrimaryKeyValues).ToList();
    }

    /// <summary>
    /// 解析变更行对应的完整行数据（用于生成 UPDATE 语句的 SET 赋值）。
    /// 差异结果里只保存了主键值和哈希，必须靠完整行数据还原各列取值，
    /// 否则 UPDATE 语句会缺少 SET 子句。
    /// </summary>
    /// <param name="table">表结构定义</param>
    /// <param name="diff">数据差异</param>
    /// <param name="fullData">完整行数据（表名 → 行数据列表），可为空</param>
    /// <param name="tableKey">完整行数据中的表键，默认取 <see cref="TableModel.FullName"/></param>
    /// <returns>可生成 UPDATE 的行数据，以及无法还原完整数据的行数</returns>
    public static (IReadOnlyList<IReadOnlyDictionary<string, string?>> Rows, int MissingCount) ResolveRowsForUpdate(
        TableModel table,
        DataDiff diff,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>? fullData,
        string? tableKey = null)
    {
        if (diff.ChangedRows.Count == 0)
            return ([], 0);

        if (fullData is null || !fullData.TryGetValue(tableKey ?? table.FullName, out var fullRows))
            return ([], diff.ChangedRows.Count);

        var rowMap = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in fullRows)
            rowMap[BuildPrimaryKeyString(table, row)] = row;

        var rows = new List<IReadOnlyDictionary<string, string?>>(diff.ChangedRows.Count);
        var missingCount = 0;
        foreach (var changedRow in diff.ChangedRows)
        {
            if (rowMap.TryGetValue(changedRow.PrimaryKeyString, out var row))
                rows.Add(row);
            else
                missingCount++;
        }

        return (rows, missingCount);
    }

    /// <summary>
    /// 解析所有需要生成数据 DML 的表：结构变更的表 + 纯数据差异的表
    /// </summary>
    public static IEnumerable<TableModel> ResolveDataTables(
        SchemaDiff schemaDiff,
        IReadOnlyDictionary<string, DataDiff> dataDiffs,
        IReadOnlyDictionary<string, TableModel>? allTables)
    {
        var schemaTables = schemaDiff.AddedTables
            .Concat(schemaDiff.ModifiedTables.Select(t => t.SourceTable))
            .ToList();

        var schemaTableNames = new HashSet<string>(
            schemaTables.Select(t => t.FullName), StringComparer.OrdinalIgnoreCase);

        // 纯数据差异的表（不在结构变更中）
        if (allTables is not null)
        {
            foreach (var tableName in dataDiffs.Keys)
            {
                if (!schemaTableNames.Contains(tableName) &&
                    allTables.TryGetValue(tableName, out var table))
                {
                    schemaTables.Add(table);
                }
            }
        }

        return schemaTables;
    }

    /// <summary>
    /// 把变更行的完整数据裁剪为“主键 + 实际有差异的列”，使 UPDATE 只更新发生变化的字段。
    /// 无法获取目标端行数据、或未检出差异列时，回退为更新整行，避免漏更新。
    /// </summary>
    /// <param name="table">表结构定义</param>
    /// <param name="sourceRows">源端（目标态）完整行数据</param>
    /// <param name="targetRows">目标端当前行数据（主键字符串 → 行数据），可为空</param>
    /// <returns>可直接用于 GenerateUpdateStatements 的行数据</returns>
    public static IReadOnlyList<IReadOnlyDictionary<string, string?>> BuildChangedColumnRows(
        TableModel table,
        IReadOnlyList<IReadOnlyDictionary<string, string?>> sourceRows,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>? targetRows)
    {
        if (sourceRows.Count == 0)
            return sourceRows;

        // 没有目标端数据时无法逐列比较，保持整行更新
        if (targetRows is null || targetRows.Count == 0)
            return sourceRows;

        var columnTypes = table.Columns.ToDictionary(c => c.Name, c => c.ColumnType, StringComparer.OrdinalIgnoreCase);
        var pkColumns = table.PrimaryKeyColumns;
        var result = new List<IReadOnlyDictionary<string, string?>>(sourceRows.Count);

        foreach (var sourceRow in sourceRows)
        {
            if (!targetRows.TryGetValue(BuildPrimaryKeyString(table, sourceRow), out var targetRow))
            {
                result.Add(NormalizeRowValues(table, sourceRow));
                continue;
            }

            var changedColumns = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pk in pkColumns)
                changedColumns[pk] = sourceRow.TryGetValue(pk, out var pkValue) ? pkValue : null;

            foreach (var (columnName, sourceValue) in sourceRow)
            {
                if (pkColumns.Contains(columnName, StringComparer.OrdinalIgnoreCase))
                    continue;

                var columnType = columnTypes.GetValueOrDefault(columnName);
                var targetValue = targetRow.TryGetValue(columnName, out var value) ? value : null;
                var targetHasColumn = targetRow.ContainsKey(columnName);
                if (!targetHasColumn || !ColumnValuesEqual(columnType, sourceValue, targetValue))
                    changedColumns[columnName] = NormalizeValue(columnType, sourceValue);
            }

            // 检不出差异列时回退为整行更新，避免工具与数据库的比较口径不一致导致漏更新
            result.Add(changedColumns.Count > pkColumns.Count ? changedColumns : NormalizeRowValues(table, sourceRow));
        }

        return result;
    }

    /// <summary>
    /// 规范化整行取值，使生成的 SQL 字面量与数据库类型匹配。
    /// </summary>
    /// <param name="table">表结构定义</param>
    /// <param name="row">行数据</param>
    /// <returns>规范化后的行数据（新实例）</returns>
    public static IReadOnlyDictionary<string, string?> NormalizeRowValues(
        TableModel table,
        IReadOnlyDictionary<string, string?> row)
    {
        var columnTypes = table.Columns.ToDictionary(c => c.Name, c => c.ColumnType, StringComparer.OrdinalIgnoreCase);
        var normalized = new Dictionary<string, string?>(row.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in row)
            normalized[name] = NormalizeValue(columnTypes.GetValueOrDefault(name), value);

        return normalized;
    }

    /// <summary>
    /// 按列类型规范化单个列值：布尔写 0/1，日期写 yyyy-MM-dd HH:mm:ss.fff。
    /// </summary>
    /// <param name="columnType">列类型</param>
    /// <param name="value">列值</param>
    /// <returns>规范化后的值</returns>
    private static string? NormalizeValue(DbColumnType columnType, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        switch (columnType)
        {
            case DbColumnType.Boolean:
                return TryNormalizeBoolean(value, out var flag) ? (flag ? "1" : "0") : value;

            case DbColumnType.Integer or DbColumnType.Decimal or DbColumnType.Float:
                // 数值列里出现 True/False 时说明上游读到了布尔值，统一写 1/0
                return TryParseDecimal(value, out _)
                    ? value
                    : TryNormalizeBoolean(value, out var numericFlag) ? (numericFlag ? "1" : "0") : value;

            case DbColumnType.DateTime:
                return TryParseDateTime(value, out var time)
                    ? time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                    : value;

            default:
                return value;
        }
    }

    /// <summary>
    /// 构造行数据的主键字符串表示，作为行唯一键。
    /// </summary>
    /// <param name="table">表结构定义</param>
    /// <param name="row">行数据</param>
    /// <returns>主键字符串（列名按字母排序）</returns>
    public static string BuildPrimaryKeyString(TableModel table, IReadOnlyDictionary<string, string?> row)
    {
        return string.Join("|", table.PrimaryKeyColumns
            .OrderBy(name => name)
            .Select(name => $"{name}={(row.TryGetValue(name, out var value) ? value : null) ?? "NULL"}"));
    }

    /// <summary>
    /// 判断两个列值是否等价；数值、日期、布尔类型按语义比较，避免格式差异误判为变更。
    /// </summary>
    /// <param name="columnType">列类型</param>
    /// <param name="sourceValue">源端值</param>
    /// <param name="targetValue">目标端值</param>
    /// <returns>等价时返回 true</returns>
    private static bool ColumnValuesEqual(DbColumnType? columnType, string? sourceValue, string? targetValue)
    {
        if (string.Equals(sourceValue, targetValue, StringComparison.Ordinal))
            return true;

        if (sourceValue is null || targetValue is null)
            return false;

        switch (columnType)
        {
            case DbColumnType.Integer or DbColumnType.Decimal or DbColumnType.Float:
                if (TryParseDecimal(sourceValue, out var sourceNumber) &&
                    TryParseDecimal(targetValue, out var targetNumber))
                    return sourceNumber == targetNumber;

                // tinyint(1) 之类的布尔列可能一端读成 True/False、另一端读成 1/0
                return TryNormalizeBoolean(sourceValue, out var sourceFlag)
                       && TryNormalizeBoolean(targetValue, out var targetFlag)
                       && sourceFlag == targetFlag;

            case DbColumnType.DateTime:
                return TryParseDateTime(sourceValue, out var sourceTime)
                       && TryParseDateTime(targetValue, out var targetTime)
                       && sourceTime == targetTime;

            case DbColumnType.Boolean:
                return TryNormalizeBoolean(sourceValue, out var sourceBit)
                       && TryNormalizeBoolean(targetValue, out var targetBit)
                       && sourceBit == targetBit;

            default:
                return false;
        }
    }

    private static bool TryParseDecimal(string value, out decimal result) =>
        decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out result);

    private static bool TryParseDateTime(string value, out DateTime result) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);

    private static bool TryNormalizeBoolean(string value, out bool result)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "1" or "true" or "t" or "yes" or "y":
                result = true;
                return true;
            case "0" or "false" or "f" or "no" or "n":
                result = false;
                return true;
            default:
                result = false;
                return false;
        }
    }
}
