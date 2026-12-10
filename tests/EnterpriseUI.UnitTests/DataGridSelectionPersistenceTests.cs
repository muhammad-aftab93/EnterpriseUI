using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EnterpriseUI.Data;
using EnterpriseUI.Grids;
using Xunit;
using Order = EnterpriseUI.Tests.Unit.GridTestSupport.Order;

namespace EnterpriseUI.Tests.Unit;

public class DataGridSelectionPersistenceTests
{
    private static async Task<DataGrid<Order>> PagedGrid(int count = 30, int pageSize = 10, IEnumerable<Order>? source = null)
    {
        var grid = GridTestSupport.OrderGrid(source ?? GridTestSupport.Orders(count));
        grid.SelectionMode = GridSelectionMode.MultipleRows;
        grid.PagingMode = GridPagingMode.Client;
        grid.PageSize = pageSize;
        await grid.Loaded();
        return grid;
    }

    private static int[] SelectedIds(DataGrid<Order> grid) => grid.SelectedItems.Select(o => o.Id).OrderBy(i => i).ToArray();

    [Fact]
    public async Task SelectionSurvivesPaging()
    {
        var grid = await PagedGrid();
        grid.Selection.Click(1, 0);
        grid.Selection.Click(3, 0, ctrl: true);

        Assert.True(grid.NextPage());
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 11);

        Assert.Empty(grid.Selection.SelectedRows);
        Assert.Equal(new[] { 2, 4 }, SelectedIds(grid));
        Assert.Equal(2, grid.SelectedCount);

        grid.Selection.Click(0, 0, ctrl: true);
        Assert.Equal(new[] { 2, 4, 11 }, SelectedIds(grid));

        grid.PreviousPage();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 1);
        Assert.Equal(new[] { 1, 3 }, grid.Selection.SelectedRows.OrderBy(r => r).ToArray());
        Assert.Equal(3, grid.SelectedCount);
    }

    [Fact]
    public async Task SelectionSurvivesSortingAndFollowsTheRows()
    {
        var grid = await PagedGrid(count: 6, pageSize: 10);
        grid.Selection.Click(1, 0);
        grid.Selection.Click(3, 0, ctrl: true);

        grid.SortBy("Quantity", ListSortDirection.Descending);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 6);

        Assert.Equal(new[] { 2, 4 }, SelectedIds(grid));
        Assert.Equal(new[] { 2, 4 }, grid.Selection.SelectedRows.OrderBy(r => r).ToArray());

        grid.ClearSort();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 1);
        Assert.Equal(new[] { 1, 3 }, grid.Selection.SelectedRows.OrderBy(r => r).ToArray());
    }

    [Fact]
    public async Task SelectionSurvivesFilteringAndReturnsWhenTheFilterIsCleared()
    {
        var grid = await PagedGrid(count: 12, pageSize: 50);
        grid.Selection.Click(0, 0);
        grid.Selection.Click(5, 0, ctrl: true);

        grid.FilterBy("Quantity", FilterOperator.IsGreaterThan, 3);
        await GridTestSupport.WaitUntil(() => grid.TotalRecordCount == 9);
        Assert.Equal(new[] { 1, 6 }, SelectedIds(grid));
        Assert.Equal(new[] { 2 }, grid.Selection.SelectedRows.ToArray());

        grid.ClearFilters();
        await GridTestSupport.WaitUntil(() => grid.TotalRecordCount == 12);
        Assert.Equal(new[] { 0, 5 }, grid.Selection.SelectedRows.OrderBy(r => r).ToArray());
    }

    [Fact]
    public async Task PlainClickReplacesTheSelectionOnEveryPage()
    {
        var grid = await PagedGrid();
        grid.Selection.Click(2, 0);
        grid.NextPage();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 11);

        grid.Selection.Click(4, 0);

        Assert.Equal(new[] { 15 }, SelectedIds(grid));
        Assert.Equal(1, grid.SelectedCount);
    }

    [Fact]
    public async Task UncheckingTheHeaderOnlyClearsThePage()
    {
        var grid = await PagedGrid();
        grid.SelectPage();
        Assert.Equal(true, grid.PageSelectionState);
        grid.NextPage();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 11);
        Assert.Equal(false, grid.PageSelectionState);
        grid.SelectPage();
        Assert.Equal(20, grid.SelectedCount);

        grid.DeselectPage();

        Assert.Equal(10, grid.SelectedCount);
        Assert.All(SelectedIds(grid), id => Assert.InRange(id, 1, 10));
    }

    [Fact]
    public async Task SelectAllRecordsCoversEveryPageAndClearSelectedItemsEmptiesIt()
    {
        var grid = await PagedGrid();
        await grid.SelectAllRecordsAsync();
        Assert.Equal(30, grid.SelectedCount);
        Assert.Equal(30, grid.SelectedItems.Count);

        grid.ClearSelectedItems();
        Assert.Equal(0, grid.SelectedCount);
        Assert.Empty(grid.SelectedItems);
    }

    [Fact]
    public async Task RemovedRowsLeaveTheSelectionButOthersStay()
    {
        var orders = GridTestSupport.Orders(30);
        var grid = await PagedGrid(source: orders);
        grid.SelectItems(new[] { orders[0], orders[15], orders[25] });

        Assert.Equal(1, grid.RemoveRows(new[] { orders[15] }));

        Assert.Equal(new[] { 1, 26 }, SelectedIds(grid));
    }

    [Fact]
    public async Task SelectionIsKeptWhenTheSourceReturnsNewObjectsAndAKeyFieldIsSet()
    {
        var orders = GridTestSupport.Orders(30);
        var grid = GridTestSupport.OrderGrid();
        grid.SelectionMode = GridSelectionMode.MultipleRows;
        grid.SelectionKeyField = "Id";
        grid.CustomDataSource = new CloningSource(orders);
        grid.PagingMode = GridPagingMode.Server;
        grid.PageSize = 10;
        await grid.Loaded();

        grid.Selection.Click(2, 0);
        grid.NextPage();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 11);
        grid.PreviousPage();
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 1);

        Assert.Equal(new[] { 2 }, grid.Selection.SelectedRows.ToArray());
        Assert.Equal(new[] { 3 }, SelectedIds(grid));
    }

    [Fact]
    public async Task TurningPersistenceOffRestoresTheOldClearOnQueryChangeBehaviour()
    {
        var grid = await PagedGrid(count: 6, pageSize: 10);
        grid.PersistSelection = false;
        grid.Selection.Click(1, 0);

        grid.SortBy("Quantity", ListSortDirection.Descending);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 6);

        Assert.Empty(grid.SelectedItems);
    }

    [Fact]
    public async Task FocusFollowsTheSameRowAfterSorting()
    {
        var grid = await PagedGrid(count: 6, pageSize: 10);
        grid.Selection.Click(1, 2);

        grid.SortBy("Quantity", ListSortDirection.Descending);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 6);

        Assert.Equal(4, grid.Selection.FocusedRow);
        Assert.Equal(2, grid.Selection.FocusedColumn);
    }

    [Fact]
    public async Task ArrowKeysDoNotChangeCheckedRowsInCheckboxMode()
    {
        var grid = GridTestSupport.OrderGrid(GridTestSupport.Orders(6));
        grid.SelectionMode = GridSelectionMode.CheckboxRow;
        await grid.Loaded();
        grid.Selection.ToggleRow(1);

        grid.Selection.Move(1, 0);

        Assert.Equal(new[] { 1 }, grid.Selection.SelectedRows.ToArray());
        Assert.Equal(2, grid.Selection.FocusedRow);
    }

    [Fact]
    public async Task FocusRowOnAnotherPageSelectsTheRowOnceThePageIsLoaded()
    {
        var grid = await PagedGrid();

        grid.FocusRow(14, 1);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 11);

        Assert.Equal(new[] { 15 }, SelectedIds(grid));
        Assert.Equal(4, grid.Selection.FocusedRow);
    }

    [Fact]
    public async Task RowsRejectedByTheTargetStayInTheSourceGrid()
    {
        var orders = GridTestSupport.Orders(5);
        var source = GridTestSupport.OrderGrid(orders);
        await source.Loaded();
        var target = GridTestSupport.OrderGrid(new Order[0]);
        await target.Loaded();

        var moved = source.TransferRows(orders.Take(2).ToList(), target);

        Assert.Equal(0, moved);
        Assert.Equal(5, orders.Count);
    }

    [Fact]
    public async Task ExportingTheCurrentPageIsNotCutOffByTheRowLimit()
    {
        var grid = await PagedGrid();
        grid.GoToPage(2);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 21);

        var document = await GridExporter.CreateDocumentAsync(grid, new GridExportOptions { CurrentPageOnly = true, MaxRows = 15 });

        Assert.Equal(10, document.Sheets[0].RowCountHint);
    }

    private sealed class CloningSource : IDataSource<Order>
    {
        private readonly DataSource<Order> _inner;

        public CloningSource(IEnumerable<Order> orders) => _inner = new DataSource<Order>(orders);

        public async Task<DataSourceResult<Order>> ReadAsync(DataSourceRequest request, CancellationToken cancellationToken = default)
        {
            var result = await _inner.ReadAsync(request, cancellationToken).ConfigureAwait(false);
            result.Data = result.Data?.Select(o => new Order { Id = o.Id, Quantity = o.Quantity, Customer = o.Customer, Region = o.Region }).ToList();
            return result;
        }
    }
}
