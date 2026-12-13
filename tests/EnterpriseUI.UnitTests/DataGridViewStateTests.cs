using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using EnterpriseUI.Grids;
using Xunit;
using Order = EnterpriseUI.Tests.Unit.GridTestSupport.Order;

namespace EnterpriseUI.Tests.Unit;

public class DataGridViewStateTests
{
    private static async Task<DataGrid<Order>> Grid(List<Order>? orders = null)
    {
        var grid = GridTestSupport.OrderGrid(orders ?? GridTestSupport.Orders());
        await grid.Loaded();
        return grid;
    }

    [Fact]
    public async Task SearchMatchesFollowTheRowsAfterSortingAndKeepTheCurrentMatch()
    {
        var grid = await Grid();
        var result = await grid.SearchAsync("Customer 1");
        Assert.Equal(new[] { 0, 3 }, result.Matches.Select(m => m.RowIndex).OrderBy(i => i).ToArray());
        grid.GoToMatch(1);
        Assert.Equal(3, grid.SearchResult!.Matches[grid.CurrentMatchIndex].RowIndex);

        grid.SortBy("Quantity", ListSortDirection.Descending);
        await GridTestSupport.WaitUntil(() => grid.Ids().First() == 6 && grid.SearchResult!.Matches.Any(m => m.RowIndex == 5));

        // Orders 4 and 1 are now at rows 2 and 5; the current match stays on order 4.
        Assert.Equal(new[] { 2, 5 }, grid.SearchResult!.Matches.Select(m => m.RowIndex).OrderBy(i => i).ToArray());
        Assert.Equal(2, grid.SearchResult.Matches[grid.CurrentMatchIndex].RowIndex);
    }

    [Fact]
    public async Task SearchMatchesAreRecomputedWhenAFilterChangesTheRows()
    {
        var grid = await Grid();
        await grid.SearchAsync("Customer 1");

        grid.FilterBy("Quantity", EnterpriseUI.Data.FilterOperator.IsGreaterThan, 1);
        await GridTestSupport.WaitUntil(() => grid.TotalRecordCount == 5 && grid.SearchResult!.MatchCount == 1);

        Assert.Equal(2, grid.SearchResult!.Matches[0].RowIndex);
    }

    [Fact]
    public async Task FocusedColumnStaysOnTheSameFieldWhenColumnsMoveOrHide()
    {
        var grid = await Grid();
        grid.SelectionMode = GridSelectionMode.SingleCell;
        grid.Selection.Click(1, 3);
        Assert.Equal(3, grid.Selection.FocusedColumn);

        grid.ReorderColumn("Status", 0);
        Assert.Equal(0, grid.Selection.FocusedColumn);

        grid.SetColumnVisibility("Id", false);
        Assert.Equal(0, grid.Selection.FocusedColumn);

        grid.MoveColumnBefore("Status", null);
        var order = GridColumnLayout.OrderVisible(grid.Columns);
        Assert.Equal("Status", order[grid.Selection.FocusedColumn].Field);
    }

    [Fact]
    public async Task SelectedColumnsAndRangesFollowTheirColumns()
    {
        var grid = await Grid();
        grid.SelectionMode = GridSelectionMode.CellRange;
        grid.Selection.Click(0, 1);
        grid.Selection.Click(2, 2, shift: true);
        Assert.Equal(new GridCellRange(0, 2, 1, 2), Assert.Single(grid.Selection.CellRanges));

        // Customer stays at 1 and Region moves to the end, so the block splits in two.
        grid.MoveColumnBefore("Region", null);

        Assert.Equal(new[] { new GridCellRange(0, 2, 1, 1), new GridCellRange(0, 2, 6, 6) }, grid.Selection.CellRanges.ToArray());
    }

    [Fact]
    public async Task GroupAndDetailExpansionSurviveSorting()
    {
        var orders = GridTestSupport.Orders(12);
        var grid = await Grid(orders);
        grid.GroupBy("Region");
        await GridTestSupport.WaitUntil(() => grid.TotalItemsCount > 12);
        grid.ToggleGroupExpansion("EMEA");
        Assert.False(grid.IsGroupExpanded("/Region=EMEA"));

        grid.SortBy("Quantity", ListSortDirection.Descending);
        await GridTestSupport.WaitUntil(() => grid.Rows().First().Kind == GridRowKind.GroupHeader);
        Assert.False(grid.IsGroupExpanded("/Region=EMEA"));

        grid.ClearGroups();
        grid.EnableMasterDetail = true;
        grid.ToggleDetailExpansion(orders[0]);
        Assert.True(grid.IsDetailExpanded(orders[0]));
        grid.SortBy("Quantity", ListSortDirection.Ascending);
        grid.FilterBy("Quantity", EnterpriseUI.Data.FilterOperator.IsGreaterThan, 0);
        Assert.True(grid.IsDetailExpanded(orders[0]));
    }

    [Fact]
    public async Task GroupExpansionResetsWhenTheGroupingChanges()
    {
        var grid = await Grid(GridTestSupport.Orders(12));
        grid.GroupBy("Region");
        grid.ToggleGroupExpansion("EMEA");
        Assert.False(grid.IsGroupExpanded("/Region=EMEA"));

        grid.ClearGroups();
        grid.GroupBy("Region");

        Assert.True(grid.IsGroupExpanded("/Region=EMEA"));
    }

    [Fact]
    public async Task DroppingBelowTheLastRowOfAPagePlacesRowsAfterIt()
    {
        var orders = GridTestSupport.Orders();
        var grid = await Grid(orders);

        Assert.True(grid.MoveRows(new[] { orders[0] }, before: null, after: orders[3]));

        Assert.Equal(new[] { 2, 3, 4, 1, 5, 6 }, orders.Select(o => o.Id).ToArray());
    }

    [Fact]
    public async Task MovingRowsOntoThemselvesUsesTheNearestRowThatStays()
    {
        var orders = GridTestSupport.Orders();
        var grid = await Grid(orders);

        Assert.True(grid.MoveRows(new[] { orders[2], orders[3] }, before: orders[0]));
        Assert.Equal(new[] { 3, 4, 1, 2, 5, 6 }, orders.Select(o => o.Id).ToArray());

        Assert.False(grid.MoveRows(new[] { orders[2], orders[3] }, before: orders[2]));
    }
}
