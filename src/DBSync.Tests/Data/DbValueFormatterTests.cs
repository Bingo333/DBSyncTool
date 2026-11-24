using DBSync.Core.Data;

namespace DBSync.Tests.Data;

/// <summary>
/// 数据库值统一格式化器单元测试
/// </summary>
public class DbValueFormatterTests
{
    [Fact]
    public void Format_Boolean_WritesZeroOrOne()
    {
        Assert.Equal("1", DbValueFormatter.Format(true));
        Assert.Equal("0", DbValueFormatter.Format(false));
    }

    [Fact]
    public void Format_DateTime_WritesInvariantFormat()
    {
        var value = new DateTime(2026, 11, 23, 15, 57, 12, 500);

        Assert.Equal("2026-11-23 15:57:12.500", DbValueFormatter.Format(value));
    }

    [Fact]
    public void Format_NullOrDbNull_ReturnsNull()
    {
        Assert.Null(DbValueFormatter.Format(null));
        Assert.Null(DbValueFormatter.Format(DBNull.Value));
    }

    [Fact]
    public void Format_Decimal_KeepsPrecision()
    {
        Assert.Equal("388.000000", DbValueFormatter.Format(388.000000m));
    }
}
