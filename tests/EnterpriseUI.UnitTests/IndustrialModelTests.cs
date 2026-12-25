using EnterpriseUI.Editors.Industrial;
using Xunit;

namespace EnterpriseUI.UnitTests;

public class IndustrialProfileModelTests
{
    private static ProfileCurve Curve() => new("Top") { MinX = 0, MaxX = 100, MinY = 0, MaxY = 100, MinPoints = 2, MaxPoints = 6, MinSpacing = 2 };

    [Fact]
    public void SetPointsClampsAndSortsPoints()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(80, 150), new ProfilePoint(-5, 10), new ProfilePoint(40, 60) });
        Assert.Equal(new[] { 0.0, 40.0, 80.0 }, curve.Points.Select(p => p.X));
        Assert.Equal(100, curve.Points[2].Y);
    }

    [Fact]
    public void AddingInterpolatesAndRespectsLimitsAndSpacing()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(100, 100) });
        Assert.True(curve.TryAdd(50, out var index));
        Assert.Equal(1, index);
        Assert.Equal(50, curve.Points[1].Y, 6);
        Assert.False(curve.TryAdd(51, out _));

        while (curve.CanAdd) Assert.True(curve.TryAdd(out _));
        Assert.Equal(6, curve.Count);
        Assert.False(curve.TryAdd(10, out _));
    }

    [Fact]
    public void EndPointsArePinnedAndMiddlePointsStayBetweenNeighbours()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 10), new ProfilePoint(50, 50), new ProfilePoint(100, 90) });
        Assert.False(curve.TryRemove(0));
        Assert.False(curve.TryRemove(2));
        Assert.True(curve.TryMove(0, 30, 20));
        Assert.Equal(0, curve.Points[0].X);
        Assert.Equal(20, curve.Points[0].Y);
        Assert.True(curve.TryMove(1, 500, 50));
        Assert.Equal(98, curve.Points[1].X);
        Assert.True(curve.TryMove(1, -50, 50));
        Assert.Equal(2, curve.Points[1].X);
    }

    [Fact]
    public void RemoveStopsAtTheMinimumPointCount()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(50, 50), new ProfilePoint(100, 100) });
        Assert.True(curve.TryRemove(1));
        Assert.False(curve.CanRemove);
        Assert.False(curve.TryRemove(1));
    }

    [Fact]
    public void ShiftMovesTheWholeCurveAndClamps()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 95), new ProfilePoint(100, 10) });
        curve.Shift(10);
        Assert.Equal(100, curve.Points[0].Y);
        Assert.Equal(20, curve.Points[1].Y);
        curve.Shift(-30);
        Assert.Equal(70, curve.Points[0].Y);
        Assert.Equal(0, curve.Points[1].Y);
    }

    [Fact]
    public void ValueAtInterpolatesLinearly()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(50, 100), new ProfilePoint(100, 0) });
        Assert.Equal(50, curve.ValueAt(25), 6);
        Assert.Equal(100, curve.ValueAt(50), 6);
        Assert.Equal(25, curve.ValueAt(87.5), 6);
    }

    [Fact]
    public void SnapRoundsToTheStep()
    {
        var curve = Curve();
        curve.SnapX = 5;
        curve.SnapY = 5;
        curve.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(50, 50), new ProfilePoint(100, 100) });
        Assert.True(curve.TryMove(1, 53, 57));
        Assert.Equal(55, curve.Points[1].X);
        Assert.Equal(55, curve.Points[1].Y);
    }

    [Fact]
    public void DiscreteCurveKeepsSlotsAndAppendsAndRemoves()
    {
        var curve = new ProfileCurve("Position") { MinY = -20, MaxY = 20, MinPoints = 2, MaxPoints = 6, MinSpacing = 1 };
        curve.SetValues(new double[] { 0, 5, -5, 25 });
        Assert.True(curve.Discrete);
        Assert.Equal(20, curve.Points[3].Y);
        Assert.True(curve.TryMove(1, 99, 7));
        Assert.Equal(1, curve.Points[1].X);
        Assert.Equal(7, curve.Points[1].Y);
        Assert.True(curve.TryAdd(out var index));
        Assert.Equal(4, index);
        Assert.True(curve.TryRemove(0));
        Assert.Equal(new double[] { 0, 1, 2, 3 }, curve.Points.Select(p => p.X));
    }

    [Fact]
    public void ValidateReportsTooFewPointsAndOutOfRangeValues()
    {
        var curve = Curve();
        curve.SetPoints(new[] { new ProfilePoint(0, 0) });
        Assert.False(curve.IsValid);
        Assert.Contains("At least 2", curve.Validate()[0]);
        curve.MaxY = 50;
        curve.SetPoints(new[] { new ProfilePoint(0, 10), new ProfilePoint(10, 40) });
        curve.MaxY = 20;
        Assert.Contains(curve.Validate(), m => m.Contains("outside"));
    }

    [Fact]
    public void ProfileSetTracksActiveCurveAndValidity()
    {
        var set = new ProfileSet();
        var changes = 0;
        set.Changed += (_, _) => changes++;
        var a = set.Add(Curve());
        a.SetPoints(new[] { new ProfilePoint(0, 0), new ProfilePoint(100, 10) });
        var b = set.Add(Curve());
        b.SetPoints(new[] { new ProfilePoint(0, 20), new ProfilePoint(100, 30) });
        set.ActiveIndex = 1;
        Assert.Same(b, set.Active);
        Assert.True(set.IsValid);
        Assert.True(changes >= 4);
        b.SetPoints(new[] { new ProfilePoint(0, 20) });
        Assert.False(set.IsValid);
    }

    [Fact]
    public void AxisProducesLabelAndMinorValues()
    {
        var axis = new ProfileAxis { Minimum = 0, Maximum = 100, LabelStep = 25, MinorStep = 5 };
        Assert.Equal(new[] { 0.0, 25, 50, 75, 100 }, axis.LabelValues());
        Assert.DoesNotContain(25.0, axis.MinorValues());
        Assert.Contains(30.0, axis.MinorValues());
        Assert.Equal(0.5, axis.ToFraction(50), 6);
    }
}

public class IndustrialMatrixModelTests
{
    [Fact]
    public void SelectionSkipsFixedCellsAndSetsValuesWithinRange()
    {
        var m = new CoefficientGridModel(4, 5) { MinValue = 0, MaxValue = 100 };
        m.SetFixed(1, 1, true);
        m.SelectRange(new MatrixCell(0, 0), new MatrixCell(2, 2));
        Assert.Equal(8, m.Selection.Count);
        Assert.Equal(8, m.SetSelected(250));
        Assert.Equal(100, m[0, 0]);
        Assert.Equal(0, m[1, 1]);
        Assert.False(m.TrySet(1, 1, 5));
    }

    [Fact]
    public void AdjustToggleAndClearWork()
    {
        var m = new CoefficientGridModel(2, 2) { MinValue = 0, MaxValue = 10 };
        m.Toggle(new MatrixCell(0, 1));
        Assert.True(m.IsSelected(0, 1));
        m.AdjustSelected(4);
        Assert.Equal(4, m[0, 1]);
        m.AdjustSelected(10);
        Assert.Equal(10, m[0, 1]);
        m.ClearSelection();
        Assert.Empty(m.Selection);
    }

    [Fact]
    public void SerializeAndDeserializeRoundTrip()
    {
        var m = new CoefficientGridModel(2, 3) { MinValue = 0, MaxValue = 9 };
        m.Deserialize("1 2 3;4 5 6");
        Assert.Equal("1 2 3;4 5 6", m.Serialize());
        m.Deserialize("7 x;");
        Assert.Equal("7 0 0;0 0 0", m.Serialize());
    }

    [Fact]
    public void ResizeKeepsExistingValuesAndDropsOutsideSelection()
    {
        var m = new CoefficientGridModel(3, 3) { MaxValue = 50 };
        m.Fill(7);
        m.SelectAll();
        m.Resize(2, 4);
        Assert.Equal(7, m[1, 2]);
        Assert.Equal(0, m[1, 3]);
        Assert.Equal(6, m.Selection.Count);
        Assert.Equal(4, m.ColumnLabels.Length);
    }

    [Fact]
    public void LoadFromJaggedArrayFillsMissingCellsWithZero()
    {
        var m = new CoefficientGridModel(2, 3) { MaxValue = 10 };
        m.Load(new IReadOnlyList<int>[] { new[] { 1, 2, 3 }, new[] { 4 } });
        Assert.Equal(new[] { new[] { 1, 2, 3 }, new[] { 4, 0, 0 } }, m.ToJagged());
    }
}

public class IndustrialLoadingTableTests
{
    [Fact]
    public void AddPlacesItemsWithoutOverlapAndSelectsTheNewOne()
    {
        var t = new LoadingTableModel();
        var a = t.Add(1000, 2000);
        var b = t.Add(1000, 2000);
        Assert.True(b.Selected);
        Assert.False(a.Selected);
        Assert.False(a.X < b.Right && a.Right > b.X && a.Y < b.FrontEdge && a.FrontEdge > b.Y);
    }

    [Fact]
    public void MoveAndResizeStayOnTheTable()
    {
        var t = new LoadingTableModel();
        var item = t.Add(500, 800);
        Assert.True(t.Move(item, -100, 1000));
        Assert.Equal(0, item.X);
        Assert.Equal(1000, item.Y);
        Assert.True(t.Move(item, 0, 99999));
        Assert.Equal(t.Length - 800, item.Y);
        Assert.True(t.Move(item, 0, 1000));
        Assert.True(t.Resize(item, LoadingHandle.Front, 99999));
        Assert.Equal(t.Length, item.FrontEdge);
        Assert.True(t.Resize(item, LoadingHandle.Left, 4));
        Assert.Equal(4, item.X);
        Assert.True(t.Resize(item, LoadingHandle.Right, item.X + 1));
        Assert.Equal(t.MinimumItemSize, item.Width);
    }

    [Fact]
    public void DistancesMeasureNeighboursAndEdges()
    {
        var t = new LoadingTableModel();
        t.SetSize(2400, 4800);
        var a = t.Add(1000, 1000);
        var b = t.Add(500, 1000);
        t.Move(a, 100, 200);
        t.Move(b, 1400, 200);
        var d = t.Distances(a);
        Assert.Equal(100, d.Left);
        Assert.Equal(300, d.Right);
        Assert.Equal(200, d.Rear);
        Assert.Equal(3600, d.Front);
    }

    [Fact]
    public void SensorsHittingFollowTheItemWidthAndRange()
    {
        var t = new LoadingTableModel { SensorCount = 10 };
        t.SetSize(1000, 2000);
        var item = t.Add(300, 300);
        t.Move(item, 0, 0);
        Assert.Equal(new[] { 0, 1, 2 }, t.SensorsHitting(item));
        t.SensorRange = 100;
        Assert.Equal(new[] { 0, 1, 2, 3 }, t.SensorsHitting(item));
    }

    [Fact]
    public void ScanRecordsTheLoadAsItPassesTheSensorLine()
    {
        var t = new LoadingTableModel { SensorCount = 4, ScanPoints = 100 };
        t.SetSize(400, 1000);
        var item = t.Add(200, 300);
        t.Move(item, 0, 100);
        var result = t.Scan();
        Assert.Equal(100, result.Rows.Length);
        Assert.All(result.Rows, row => Assert.True(row[0] && row[1] && !row[2] && !row[3]));
        var matrix = t.GeneratePatternMatrix(10);
        Assert.Equal(1, matrix[0, 5]);
        Assert.Equal(0, matrix[3, 5]);
        Assert.Equal(4, matrix.GetLength(0));
        Assert.Equal(10, matrix.GetLength(1));
    }

    [Fact]
    public void ScanOfTwoLoadsShowsTheGapBetweenThem()
    {
        var t = new LoadingTableModel { SensorCount = 2, ScanPoints = 200 };
        t.SetSize(200, 1000);
        var a = t.Add(100, 200);
        var b = t.Add(100, 200);
        t.Move(a, 0, 0);
        t.Move(b, 0, 600);
        var rows = t.Scan().Rows;
        Assert.True(rows[0][0]);
        Assert.Contains(rows, r => !r[0]);
        Assert.True(rows[^1][0]);
    }

    [Fact]
    public void AutoScanStartsWhenTheFrontEdgeReachesTheEnd()
    {
        var t = new LoadingTableModel();
        var item = t.Add(500, 500);
        Assert.False(t.ShouldScan);
        t.Move(item, 0, t.Length);
        Assert.True(t.ShouldScan);
    }
}

public class IndustrialThermalTests
{
    [Fact]
    public void PaletteInterpolatesBetweenStops()
    {
        var p = new ThermalPalette(new[] { (0.0, unchecked((int)0xFF000000)), (100.0, unchecked((int)0xFFFFFFFF)) });
        Assert.Equal(unchecked((int)0xFF000000), p.ColorAt(-5));
        Assert.Equal(unchecked((int)0xFFFFFFFF), p.ColorAt(200));
        Assert.Equal(unchecked((int)0xFF808080), p.ColorAt(50));
        Assert.Throws<ArgumentException>(() => new ThermalPalette(new[] { (0.0, 0) }));
    }

    [Fact]
    public void StatisticsIgnoreBackgroundAndReportCoverage()
    {
        var p = new ThermalImageProcessor();
        p.SetDimensions(1000, 1000);
        var data = new short[4, 4];
        for (var r = 0; r < 2; r++)
            for (var c = 0; c < 4; c++) data[r, c] = (short)(600 + c * 10);
        p.SetMeasurement(data);
        Assert.Equal(600, p.Minimum);
        Assert.Equal(630, p.Maximum);
        Assert.Equal(615, p.Average, 6);
        Assert.Equal(50, p.CoveragePercent, 6);
        Assert.Equal(0.5, p.CoverageAreaSquareMetres, 6);
        Assert.Equal(615, p.FilteredAverage(0, 0, 1000, 500), 6);
        Assert.Equal(0, p.TemperatureAt(500, 900));
        Assert.Equal(610, p.TemperatureAt(300, 100));
    }

    [Fact]
    public void ValidRangeLimitsStatistics()
    {
        var p = new ThermalImageProcessor { ValidMinimum = 570, ValidMaximum = 700 };
        p.SetMeasurement(new short[,] { { 300, 600, 650, 900 } });
        Assert.Equal(600, p.Minimum);
        Assert.Equal(650, p.Maximum);
    }

    [Fact]
    public void CorrectionTableIsMonotonicAndSpansTheRange()
    {
        var table = ThermalImageProcessor.BuildCorrectionTable(256, 90);
        Assert.Equal(0, table[0]);
        Assert.Equal(255, table[^1]);
        for (var i = 1; i < table.Length; i++) Assert.True(table[i] >= table[i - 1]);
        var narrow = ThermalImageProcessor.BuildCorrectionTable(256, 10);
        Assert.InRange(narrow[64], 60, 68);
    }

    [Fact]
    public void RenderLeavesBackgroundTransparentAndColoursTheLoad()
    {
        var p = new ThermalImageProcessor { GeometricCorrection = false };
        var data = new short[10, 10];
        for (var r = 2; r < 8; r++)
            for (var c = 2; c < 8; c++) data[r, c] = 650;
        p.SetMeasurement(data);
        var pixels = p.RenderPixels(40, 40);
        Assert.Equal(0, pixels[0]);
        Assert.NotEqual(0, pixels[20 * 40 + 20]);
        Assert.Equal(unchecked((int)0xFF000000), pixels[20 * 40 + 20] & unchecked((int)0xFF000000));
    }
}

public class IndustrialValueModelTests
{
    [Fact]
    public void ValueFieldClampsRejectsAndMarksModification()
    {
        var f = new ValueFieldModel { Minimum = 0, Maximum = 10, Precision = 1 };
        f.SetValue(5, asReference: true);
        Assert.Equal(ValueFieldResult.Accepted, f.TryCommit("7.5", out var v));
        Assert.Equal(7.5, v);
        Assert.True(f.IsModified);
        Assert.Equal(ValueFieldResult.Clamped, f.TryCommit("99", out v));
        Assert.Equal(10, v);
        Assert.Equal(ValueFieldResult.Rejected, f.TryCommit("abc", out _));
        f.ClampToRange = false;
        Assert.Equal(ValueFieldResult.Rejected, f.TryCommit("-3", out _));
        Assert.Equal(10, f.Value);
        f.Undo();
        Assert.Equal(7.5, f.Value);
        Assert.Equal("7.5", f.Text.Replace(',', '.'));
    }

    [Fact]
    public void ValueFieldNudgeUsesThePrecisionStep()
    {
        var f = new ValueFieldModel { Minimum = 0, Maximum = 2, Precision = 2 };
        f.SetValue(1);
        Assert.Equal(1.01, f.Nudge(1), 6);
        Assert.Equal(1.11, f.Nudge(1, fast: true), 6);
        f.Step = 0.5;
        Assert.Equal(1.61, f.Nudge(1), 6);
        Assert.Equal(2, f.Nudge(10), 6);
    }

    [Theory]
    [InlineData(5, 0, false)]
    [InlineData(9, 0, false)]
    [InlineData(10, 1, false)]
    [InlineData(24, 2, false)]
    [InlineData(25, 2, true)]
    [InlineData(-31, -3, true)]
    public void GrabStepsConvertPixelsToSteps(double pixels, int steps, bool fast)
    {
        Assert.Equal(steps, ValueFieldModel.GrabSteps(pixels, out var isFast));
        Assert.Equal(fast, isFast);
    }

    [Fact]
    public void CountdownBarLightsBlocksAndRaisesTheAlarm()
    {
        var bar = new CountdownBarModel { Seconds = 66 };
        Assert.Equal(30, bar.LitBlocks);
        Assert.False(bar.IsAlarm);
        bar.Seconds = 21;
        Assert.Equal(11, bar.LitBlocks);
        bar.Seconds = 20;
        Assert.True(bar.IsAlarm);
        bar.Seconds = -5;
        Assert.Equal(0, bar.Seconds);
        Assert.Equal(0, bar.LitBlocks);
    }

    [Fact]
    public void PaletteScaleMathMapsAndLabels()
    {
        Assert.Equal(0.5, PaletteScaleMath.Fraction(600, 550, 650), 6);
        Assert.Equal(0, PaletteScaleMath.Fraction(0, 550, 650));
        Assert.Equal(1, PaletteScaleMath.Fraction(999, 550, 650));
        Assert.Equal(new[] { 550.0, 575, 600, 625, 650 }, PaletteScaleMath.Labels(550, 650, 5));
    }

    [Fact]
    public void RollersFillTheAxisEvenly()
    {
        var rollers = RollerLayout.Rollers(0.03, 0);
        Assert.True(rollers.Count > 15);
        Assert.All(rollers, r => Assert.InRange(r.Start + r.Size, 0, 1.0001));
        var gap = rollers[1].Start - rollers[0].Start - rollers[0].Size;
        Assert.Equal(0.03 * 0.66, gap, 6);
    }

    [Fact]
    public void ValueStripIndexesFromTheHighestValue()
    {
        var s = new ValueStripModel { Minimum = -5, Maximum = 5, Step = 1 };
        Assert.Equal(11, s.Count);
        Assert.Equal(5, s.ValueAt(0));
        Assert.Equal(5, s.IndexOf(0));
        Assert.Equal(-5, s.ValueAt(10));
        Assert.Equal("+3", s.Format(3));
        s.ShowSign = false;
        Assert.Equal("3", s.Format(3));
        Assert.Equal(2, s.Snap(2.3));
    }
}

public class IndustrialSelectionAndTimeTests
{
    [Fact]
    public void ItemSelectorMovesSearchesAndCanBeCancelled()
    {
        var m = new ItemSelectorModel();
        m.SetItems(new[] { "All", "Clear", "Low-E", "Tinted", "Coated" }, 0);
        Assert.True(m.Move(1));
        Assert.Equal("Clear", m.SelectedItem);
        Assert.False(m.Move(-5, wrap: false) && m.SelectedIndex != 0);
        Assert.True(m.SelectByPrefix('c'));
        Assert.Equal("Clear", m.SelectedItem);
        Assert.True(m.SelectByPrefix('c'));
        Assert.Equal("Coated", m.SelectedItem);
        m.Selecting += (_, e) => e.Cancel = e.NewIndex == 3;
        Assert.False(m.Select(3));
        Assert.Equal("Coated", m.SelectedItem);
        Assert.True(m.Select(2));
    }

    [Fact]
    public void WeekStartsOnMondayAndRangeEndsTwoMillisecondsBeforeTheNextInterval()
    {
        var model = new TimeFilterModel(new DateTime(2026, 12, 25, 10, 30, 0), TimeFilterSpan.Week);
        Assert.Equal(new DateTime(2026, 12, 21), model.RangeStart);
        Assert.Equal(new DateTime(2026, 12, 28).AddMilliseconds(-2), model.RangeEnd);
        Assert.False(model.CanGoForward);
        Assert.True(model.Back());
        Assert.Equal(new DateTime(2026, 12, 14), model.RangeStart);
        Assert.True(model.Forward());
        Assert.False(model.Forward());
    }

    [Fact]
    public void MonthAndYearNavigationAndStartLimit()
    {
        var model = new TimeFilterModel(new DateTime(2026, 3, 15), TimeFilterSpan.Month) { StartLimit = new DateTime(2026, 1, 1) };
        Assert.Equal(new DateTime(2026, 3, 1), model.RangeStart);
        Assert.True(model.Back());
        Assert.True(model.Back());
        Assert.False(model.Back());
        Assert.Equal(new DateTime(2026, 1, 1), model.RangeStart);
        model.SetSpan(TimeFilterSpan.Year);
        Assert.Equal(new DateTime(2026, 1, 1), model.RangeStart);
        Assert.Equal(new DateTime(2027, 1, 1).AddMilliseconds(-2), model.RangeEnd);
    }

    [Theory]
    [InlineData(10, TimeGranularity.Hours)]
    [InlineData(24 * 3, TimeGranularity.Days)]
    [InlineData(24 * 70, TimeGranularity.Months)]
    public void GranularityDependsOnTheCustomLength(int hours, TimeGranularity expected)
    {
        var model = new TimeFilterModel(new DateTime(2026, 6, 1));
        model.SetCustom(new DateTime(2026, 1, 1), TimeSpan.FromHours(hours));
        Assert.Equal(expected, model.Granularity);
    }

    [Fact]
    public void FractionalMonthsAddTwentyEightDayFractions()
    {
        var start = new DateTime(2026, 1, 31);
        Assert.Equal(TimeSpan.FromHours(6), TimeFilterModel.LengthFor(start, 6, TimeFilterUnit.Hours));
        Assert.Equal(TimeSpan.FromDays(3), TimeFilterModel.LengthFor(start, 3, TimeFilterUnit.Days));
        var oneMonth = TimeFilterModel.LengthFor(new DateTime(2026, 2, 1), 1, TimeFilterUnit.Months);
        Assert.Equal(TimeSpan.FromDays(28), oneMonth);
        Assert.Equal(TimeSpan.FromDays(28 + 14), TimeFilterModel.LengthFor(new DateTime(2026, 2, 1), 1.5, TimeFilterUnit.Months));
    }

    [Fact]
    public void AlarmQueueStepsAcknowledgesAndReportsTheHighestSeverity()
    {
        var q = new AlarmQueue();
        q.Add(new AlarmMessage("A", "first", AlarmSeverity.Notification, DateTime.Now));
        q.Add(new AlarmMessage("B", "second", AlarmSeverity.Alarm, DateTime.Now, "E42"));
        q.Add(new AlarmMessage("C", "third", AlarmSeverity.Warning, DateTime.Now));
        Assert.Equal(1, q.Position);
        Assert.Equal(AlarmSeverity.Alarm, q.HighestSeverity);
        Assert.True(q.MoveNext());
        Assert.Equal("B", q.Current!.Title);
        var acknowledged = new List<string>();
        q.Acknowledged += (_, m) => acknowledged.Add(m.Title);
        Assert.Equal("B", q.Acknowledge()!.Title);
        Assert.Equal("C", q.Current!.Title);
        Assert.Equal(2, q.Count);
        Assert.Equal(AlarmSeverity.Warning, q.HighestSeverity);
        Assert.Equal(new[] { "B" }, acknowledged);
        q.Acknowledge();
        q.Acknowledge();
        Assert.Null(q.Current);
        Assert.Equal(0, q.Position);
        Assert.Null(q.Acknowledge());
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(3, 1, 3)]
    [InlineData(4, 2, 2)]
    [InlineData(5, 2, 3)]
    [InlineData(9, 3, 3)]
    public void VisualizationLayoutUsesOneRowForUpToThreeViews(int count, int rows, int columns)
    {
        Assert.Equal((rows, columns), VisualizationLayout.For(count));
    }
}
