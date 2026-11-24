using DBSync.Core.Models;
using DBSync.Core.SqlGenerators;
using DBSync.Tests.Helpers;

namespace DBSync.Tests.SqlGenerators;

/// <summary>
/// 数据行解析辅助类单元测试，覆盖变更行完整数据还原（UPDATE 的 SET 赋值来源）
/// </summary>
public class SqlGeneratorRowsTests
{
    private static TableModel TestTable => TableModelFactory.WithColumns(
        "Users",
        [
            TableModelFactory.IdColumn(),
            TableModelFactory.Col("Name", DbColumnType.Text)
        ]);

    private static DataDiff ChangedDiff(params string[] ids) => new()
    {
        RowsToInsert = [],
        DeletedRows = [],
        ChangedRows = ids.Select(id => new RowHash
        {
            PrimaryKeyValues = new Dictionary<string, string?> { ["Id"] = id },
            Hash = "changed"
        }).ToList()
    };

    [Fact]
    public void ResolveRowsForUpdate_WithFullData_ReturnsCompleteRow()
    {
        var fullData = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>
        {
            [TestTable.FullName] = [
                new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三" },
                new Dictionary<string, string?> { ["Id"] = "2", ["Name"] = "李四" }
            ]
        };

        var (rows, missingCount) = SqlGeneratorRows.ResolveRowsForUpdate(TestTable, ChangedDiff("2"), fullData);

        Assert.Single(rows);
        Assert.Equal(0, missingCount);
        Assert.Equal("李四", rows[0]["Name"]);
    }

    [Fact]
    public void ResolveRowsForUpdate_WithoutFullData_ReturnsAllMissing()
    {
        var (rows, missingCount) = SqlGeneratorRows.ResolveRowsForUpdate(TestTable, ChangedDiff("1", "2"), null);

        Assert.Empty(rows);
        Assert.Equal(2, missingCount);
    }

    [Fact]
    public void ResolveRowsForUpdate_FullDataMissesRow_CountsAsMissing()
    {
        var fullData = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>
        {
            [TestTable.FullName] = [
                new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三" }
            ]
        };

        var (rows, missingCount) = SqlGeneratorRows.ResolveRowsForUpdate(TestTable, ChangedDiff("1", "9"), fullData);

        Assert.Single(rows);
        Assert.Equal(1, missingCount);
    }

    [Fact]
    public void ResolveRowsForUpdate_NoChangedRows_ReturnsEmpty()
    {
        var (rows, missingCount) = SqlGeneratorRows.ResolveRowsForUpdate(TestTable, DataDiff.Empty, null);

        Assert.Empty(rows);
        Assert.Equal(0, missingCount);
    }

    // ── 只更新有差异的字段 ──

    private static TableModel WideTable => TableModelFactory.WithColumns(
        "Users",
        [
            TableModelFactory.IdColumn(),
            TableModelFactory.Col("Name", DbColumnType.Text),
            TableModelFactory.Col("Age", DbColumnType.Integer)
        ]);

    [Fact]
    public void BuildChangedColumnRows_OnlyKeepsChangedColumns()
    {
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "30" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "28" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(WideTable, sourceRows, targetRows);

        var row = Assert.Single(rows);
        Assert.Equal(2, row.Count);                 // 主键 Id + 有差异的 Age
        Assert.Equal("30", row["Age"]);
        Assert.Equal("1", row["Id"]);
        Assert.False(row.ContainsKey("Name"));      // 无差异字段不参与更新
    }

    [Fact]
    public void BuildChangedColumnRows_WithoutTargetData_KeepsWholeRow()
    {
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "30" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(WideTable, sourceRows, null);

        var row = Assert.Single(rows);
        Assert.Equal(3, row.Count);
    }

    [Fact]
    public void BuildChangedColumnRows_AllColumnsEqual_FallsBackToWholeRow()
    {
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "30" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "30.00" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(WideTable, sourceRows, targetRows);

        Assert.Equal(3, Assert.Single(rows).Count);
    }

    [Fact]
    public void BuildChangedColumnRows_NumericFormatDifference_IsNotAChange()
    {
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "张三", ["Age"] = "30" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["Name"] = "李四", ["Age"] = "30.0" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(WideTable, sourceRows, targetRows);

        var row = Assert.Single(rows);
        Assert.True(row.ContainsKey("Name"));
        Assert.Equal("张三", row["Name"]);
        Assert.False(row.ContainsKey("Age"));
    }

    [Fact]
    public void BuildChangedColumnRows_TextNumericDifference_IsAChange()
    {
        var table = TableModelFactory.WithColumns(
            "Users",
            [TableModelFactory.IdColumn(), TableModelFactory.Col("Code", DbColumnType.Text)]);
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["Code"] = "123" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["Code"] = "00123" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(table, sourceRows, targetRows);

        Assert.True(Assert.Single(rows).ContainsKey("Code"));
    }

    // ── 布尔值表示差异（快照 'False' vs 数据库 '0'）──

    [Fact]
    public void BuildChangedColumnRows_BooleanTextVsNumeric_IsNotAChange()
    {
        var table = TableModelFactory.WithColumns(
            "Users",
            [TableModelFactory.IdColumn(), TableModelFactory.Col("del_flag", DbColumnType.Integer)]);
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["del_flag"] = "False" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["del_flag"] = "0" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(table, sourceRows, targetRows);

        // 两者等价，检不出差异列 → 回退整行，但值已规范化为 0
        var row = Assert.Single(rows);
        Assert.Equal("0", row["del_flag"]);
    }

    [Fact]
    public void BuildChangedColumnRows_BooleanColumn_WritesZeroOrOne()
    {
        var table = TableModelFactory.WithColumns(
            "Users",
            [TableModelFactory.IdColumn(), TableModelFactory.Col("enabled", DbColumnType.Boolean)]);
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["enabled"] = "True" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["enabled"] = "0" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(table, sourceRows, targetRows);

        Assert.Equal("1", Assert.Single(rows)["enabled"]);
    }

    [Fact]
    public void BuildChangedColumnRows_DateTimeWithSlash_WritesStandardFormat()
    {
        var table = TableModelFactory.WithColumns(
            "Users",
            [TableModelFactory.IdColumn(), TableModelFactory.Col("last_update_date", DbColumnType.DateTime)]);
        var sourceRows = new List<IReadOnlyDictionary<string, string?>>
        {
            new Dictionary<string, string?> { ["Id"] = "1", ["last_update_date"] = "2026/11/23 15:57:12" }
        };
        var targetRows = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["Id=1"] = new Dictionary<string, string?> { ["Id"] = "1", ["last_update_date"] = "2026-11-23 10:00:00.000" }
        };

        var rows = SqlGeneratorRows.BuildChangedColumnRows(table, sourceRows, targetRows);

        Assert.Equal("2026-11-23 15:57:12.000", Assert.Single(rows)["last_update_date"]);
    }
}
