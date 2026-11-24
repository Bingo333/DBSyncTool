using DBSync.Core.Data;
using DBSync.Core.Models;
using DBSync.Tests.Helpers;

namespace DBSync.Tests.Data;

/// <summary>
/// 按主键定位行数据的辅助类单元测试
/// </summary>
public class DataRowLookupTests
{
    private static TableModel TestTable => TableModelFactory.WithColumns(
        "Users",
        [TableModelFactory.IdColumn(), TableModelFactory.Col("Name", DbColumnType.Text)]);

    private static RowHash Row(string id) => new()
    {
        PrimaryKeyValues = new Dictionary<string, string?> { ["Id"] = id },
        Hash = "h"
    };

    [Fact]
    public void BuildPrimaryKeyFilter_NumericPrimaryKey_IsNotQuoted()
    {
        var filter = DataRowLookup.BuildPrimaryKeyFilter(DatabaseType.MySql, TestTable, [Row("1")]);

        Assert.Equal("(`Id` = 1)", filter);
    }

    [Fact]
    public void BuildPrimaryKeyFilter_MultipleRows_JoinWithOr()
    {
        var filter = DataRowLookup.BuildPrimaryKeyFilter(DatabaseType.SqlServer, TestTable, [Row("1"), Row("2")]);

        Assert.Equal("([Id] = 1) OR ([Id] = 2)", filter);
    }

    [Fact]
    public void BuildPrimaryKeyFilter_TextPrimaryKey_IsQuotedAndEscaped()
    {
        var table = TableModelFactory.WithColumns(
            "Users",
            [TableModelFactory.Col("Code", DbColumnType.Text)],
            pkColumns: ["Code"]);
        var row = new RowHash
        {
            PrimaryKeyValues = new Dictionary<string, string?> { ["Code"] = "A'1" },
            Hash = "h"
        };

        var filter = DataRowLookup.BuildPrimaryKeyFilter(DatabaseType.PostgreSql, table, [row]);

        Assert.Equal("(\"Code\" = 'A''1')", filter);
    }

    [Fact]
    public void BuildPrimaryKeyFilter_NoRows_ReturnsNull()
    {
        Assert.Null(DataRowLookup.BuildPrimaryKeyFilter(DatabaseType.MySql, TestTable, []));
    }
}
