using DBSync.Core.Models;
using DBSync.Desktop.ViewModels;
using DBSync.Tests.Helpers;

namespace DBSync.Tests.ViewModels;

/// <summary>
/// 导出表项视图模型单元测试，覆盖大表确认弹窗的抑制逻辑
/// </summary>
public class ExportTableItemViewModelTests
{
    private static DBSync.Core.Models.TableModel LargeTable() =>
        TableModelFactory.WithColumns(
            "pp_poultry_log",
            [
                TableModelFactory.IdColumn(),
                TableModelFactory.Col("temp_max", DbColumnType.Integer)
            ]) with
        { EstimatedRowCount = 200_000 };

    [Fact]
    public void ApplyDefaultSyncData_TableWithPrimaryKey_DefaultsToSchemaAndData()
    {
        var confirmCalled = false;
        var item = new ExportTableItemViewModel(LargeTable())
        {
            RowCountWarningThreshold = 1_000,
            ConfirmLargeExportAsync = _ =>
            {
                confirmCalled = true;
                return Task.FromResult(true);
            }
        };

        item.ApplyDefaultSyncData();

        Assert.True(item.SyncData);
        Assert.Equal("结构+数据", item.SyncModeText);
        Assert.False(confirmCalled);
    }

    [Fact]
    public void ApplyDefaultSyncData_TableWithoutPrimaryKey_StaysSchemaOnly()
    {
        var item = new ExportTableItemViewModel(TableModelFactory.NoPrimaryKey("Logs"));

        item.ApplyDefaultSyncData();

        Assert.False(item.SyncData);
        Assert.Equal("无主键", item.SyncModeText);
    }

    [Fact]
    public void SyncData_WhenConfirmSuppressed_DoesNotAskForConfirmation()
    {
        var confirmCalled = false;
        var item = new ExportTableItemViewModel(LargeTable())
        {
            RowCountWarningThreshold = 1_000,
            ConfirmLargeExportAsync = _ =>
            {
                confirmCalled = true;
                return Task.FromResult(true);
            }
        };

        item.SuppressLargeExportConfirm = true;
        item.SyncData = true;

        Assert.True(item.SyncData);
        Assert.False(confirmCalled);
    }

    [Fact]
    public async Task SyncData_LargeTableWithoutSuppress_AsksForConfirmation()
    {
        var confirmCalled = new TaskCompletionSource<bool>();
        var item = new ExportTableItemViewModel(LargeTable())
        {
            RowCountWarningThreshold = 1_000,
            ConfirmLargeExportAsync = _ =>
            {
                confirmCalled.TrySetResult(true);
                return Task.FromResult(true);
            }
        };

        item.SyncData = true;

        var finished = await Task.WhenAny(confirmCalled.Task, Task.Delay(2_000));
        Assert.Same(confirmCalled.Task, finished);
        Assert.True(item.SyncData);
    }

    [Fact]
    public void SyncData_WhenConfirmationDeclined_RevertsToSchemaOnly()
    {
        var item = new ExportTableItemViewModel(LargeTable())
        {
            RowCountWarningThreshold = 1_000,
            ConfirmLargeExportAsync = _ => Task.FromResult(false)
        };

        item.SyncData = true;

        Assert.False(item.SyncData);
    }
}
