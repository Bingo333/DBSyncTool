using System.Text.Json;
using DBSync.Core.Models;
using DBSync.Core.Snapshot;
using DBSync.Tests.Helpers;

namespace DBSync.Tests.Snapshot;

/// <summary>
/// 快照按表读取与惰性加载单元测试
/// </summary>
public class SnapshotTableDataReaderTests
{
    private const string UsersFingerprints =
        "{\"primaryKeyValues\":{\"Id\":\"1\"},\"hash\":\"h1\"}\n" +
        "{\"primaryKeyValues\":{\"Id\":\"2\"},\"hash\":\"h2\"}\n";

    [Fact]
    public async Task Session_ReadsFingerprintsAndFullDataOfRequestedTable()
    {
        var table = TableModelFactory.WithColumns("Users", [TableModelFactory.IdColumn()], schema: "dbo");
        var path = SnapshotTestFile.Create("pwd",
            ($"data_fingerprint/{table.FullName}.fp", UsersFingerprints),
            ($"data_full/{table.FullName}.csv.gz", "Id,Name\n1,张三\n"));

        try
        {
            var reader = new SnapshotTableDataReader();
            await using var session = await reader.OpenAsync(path, "pwd");

            var rows = await session.ReadFingerprintsAsync(table.FullName);
            Assert.Equal(2, rows.Count);
            Assert.Equal("h1", rows[0].Hash);
            Assert.Equal("1", rows[0].PrimaryKeyValues["Id"]);

            var fullData = await session.ReadFullDataAsync(table.FullName);
            Assert.Equal("张三", Assert.Single(fullData)["Name"]);

            Assert.Empty(await session.ReadFingerprintsAsync("dbo.NotExported"));
            Assert.Empty(await session.ReadFullDataAsync("dbo.NotExported"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Session_WrongPassword_ThrowsInvalidOperationException()
    {
        var path = SnapshotTestFile.Create("right",
            ("data_fingerprint/dbo.Users.fp", UsersFingerprints));

        try
        {
            var reader = new SnapshotTableDataReader();

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using var session = await reader.OpenAsync(path, "wrong");
                await session.ReadFingerprintsAsync("dbo.Users");
            });

            Assert.Contains("密码错误", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LoadAsync_WithoutFingerprints_RegistersDataTablesButKeepsRowsUnloaded()
    {
        var table = TableModelFactory.WithColumns("Users", [TableModelFactory.IdColumn()], schema: "dbo");
        var manifest = new SnapshotManifest
        {
            Version = "1",
            DbType = DatabaseType.MySql,
            ExportedAt = DateTimeOffset.Now,
            TableNames = [table.FullName]
        };

        var path = SnapshotTestFile.Create("pwd",
            ("manifest.json", JsonSerializer.Serialize(manifest, SnapshotJsonContext.Default.SnapshotManifest)),
            ($"schema/{table.FullName}.json", JsonSerializer.Serialize(table, SnapshotJsonContext.Default.TableModel)),
            ($"data_fingerprint/{table.FullName}.fp", UsersFingerprints),
            ($"data_full/{table.FullName}.csv.gz", "Id,Name\n1,张三\n"));

        try
        {
            var loader = new SnapshotLoader();
            await using var stream = File.OpenRead(path);

            var snapshot = await loader.LoadAsync(stream, "pwd", includeFullData: false, includeFingerprints: false);

            Assert.True(snapshot.Tables.ContainsKey(table.FullName));
            Assert.True(snapshot.DataFingerprints.ContainsKey(table.FullName));
            Assert.Empty(snapshot.DataFingerprints[table.FullName]);
            Assert.Empty(snapshot.FullData);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
