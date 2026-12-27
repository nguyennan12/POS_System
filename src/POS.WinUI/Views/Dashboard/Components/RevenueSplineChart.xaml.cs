using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using POS.WinUI.ViewModels.Dashboard;

namespace POS.WinUI.Views.Dashboard.Components;

public partial class RevenueSplineChart : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(
            nameof(ItemsSource),
            typeof(IEnumerable<DashboardChartBarItem>),
            typeof(RevenueSplineChart),
            new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty PeriodLabelProperty =
        DependencyProperty.Register(
            nameof(PeriodLabel),
            typeof(string),
            typeof(RevenueSplineChart),
            new PropertyMetadata("7 ngày", OnPeriodLabelChanged));

    private List<DashboardChartBarItem> _items = new();
    private List<Point> _points = new();
    private int _activeIndex = -1;
    private bool _isHovering;

    public IEnumerable<DashboardChartBarItem>? ItemsSource
    {
        get => (IEnumerable<DashboardChartBarItem>?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public string PeriodLabel
    {
        get => (string)GetValue(PeriodLabelProperty);
        set => SetValue(PeriodLabelProperty, value);
    }

    public RevenueSplineChart()
    {
        InitializeComponent();
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RevenueSplineChart chart) return;

        if (e.OldValue is INotifyCollectionChanged oldObs)
            oldObs.CollectionChanged -= chart.OnCollectionChanged;
        if (e.NewValue is INotifyCollectionChanged newObs)
            newObs.CollectionChanged += chart.OnCollectionChanged;

        chart.ReloadData();
    }

    private static void OnPeriodLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RevenueSplineChart chart)
            chart.UpdateHeroDisplay();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ReloadData();

    private void OnPlotSizeChanged(object sender, SizeChangedEventArgs e) => RenderChart();

    private void ReloadData()
    {
        _items = ItemsSource?.ToList() ?? new List<DashboardChartBarItem>();
        _isHovering = false;
        _activeIndex = PickDefaultHighlightIndex(_items);
        RenderChart();
    }

    private static int PickDefaultHighlightIndex(List<DashboardChartBarItem> items)
    {
        if (items.Count == 0) return -1;
        // Highlight the highest revenue point by default (or middle/latest if all zero)
        var maxRev = items.Max(x => x.Revenue);
        if (maxRev > 0)
        {
            for (var i = items.Count - 1; i >= 0; i--)
                if (items[i].Revenue == maxRev) return i;
        }
        return items.Count / 2;
    }

    private void RenderChart()
    {
        var width = PlotHost.ActualWidth;
        var height = PlotHost.ActualHeight;
        if (width < 20 || height < 20) return;

        AxisCanvas.Children.Clear();
        _points.Clear();

        if (_items.Count == 0)
        {
            CurvePath.Data = null;
            AreaPath.Data = null;
            CrosshairLine.Visibility = Visibility.Collapsed;
            MarkerDot.Visibility = Visibility.Collapsed;
            EmptyStateText.Visibility = Visibility.Visible;
            HeroAmountText.Text = "0 đ";
            HeroCaptionText.Text = "Chưa có dữ liệu doanh thu";
            return;
        }

        EmptyStateText.Visibility = Visibility.Collapsed;

        const double padLeft = 10;
        const double padRight = 10;
        const double padTop = 18;
        const double padBottom = 10;
        var plotW = Math.Max(1, width - padLeft - padRight);
        var plotH = Math.Max(1, height - padTop - padBottom);
        var baseY = padTop + plotH;

        var maxVal = _items.Max(x => x.Revenue);
        var effectiveMax = maxVal > 0 ? (double)maxVal * 1.08 : 1.0;

        for (var i = 0; i < _items.Count; i++)
        {
            var x = _items.Count == 1
                ? padLeft + plotW / 2.0
                : padLeft + plotW * i / (_items.Count - 1);
            var ratio = maxVal > 0 ? (double)_items[i].Revenue / effectiveMax : 0.0;
            var y = baseY - ratio * plotH;
            _points.Add(new Point(x, y));
        }

        var (strokeGeom, areaGeom) = BuildMonotoneSplineGeometries(_points, baseY);
        CurvePath.Data = strokeGeom;
        AreaPath.Data = areaGeom;

        RenderXAxisLabels(width);

        if (_activeIndex < 0 || _activeIndex >= _points.Count)
            _activeIndex = PickDefaultHighlightIndex(_items);

        UpdateMarker(_activeIndex, height);
        UpdateHeroDisplay();
    }

    private void RenderXAxisLabels(double totalWidth)
    {
        var n = _items.Count;
        if (n == 0) return;

        var labelIndices = new SortedSet<int> { 0, n - 1 };
        var maxTicks = n <= 8 ? n : 6;
        if (maxTicks >= n)
        {
            for (var i = 0; i < n; i++) labelIndices.Add(i);
        }
        else
        {
            for (var k = 1; k < maxTicks - 1; k++)
            {
                var idx = (int)Math.Round(k * (n - 1.0) / (maxTicks - 1.0));
                labelIndices.Add(idx);
            }
        }

        foreach (var idx in labelIndices)
        {
            var tb = new TextBlock
            {
                Text = _items[idx].DateLabel,
                FontSize = 11,
                FontWeight = idx == _activeIndex ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = idx == _activeIndex
                    ? new SolidColorBrush(Color.FromRgb(15, 23, 42))
                    : new SolidColorBrush(Color.FromRgb(100, 116, 139))
            };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var left = _points[idx].X - tb.DesiredSize.Width / 2.0;
            left = Math.Clamp(left, 0, Math.Max(0, totalWidth - tb.DesiredSize.Width));
            Canvas.SetLeft(tb, left);
            Canvas.SetTop(tb, 2);
            AxisCanvas.Children.Add(tb);
        }
    }

    private void UpdateMarker(int index, double plotHeight)
    {
        if (index < 0 || index >= _points.Count)
        {
            CrosshairLine.Visibility = Visibility.Collapsed;
            MarkerDot.Visibility = Visibility.Collapsed;
            return;
        }

        var pt = _points[index];
        CrosshairLine.X1 = pt.X;
        CrosshairLine.X2 = pt.X;
        CrosshairLine.Y1 = 0;
        CrosshairLine.Y2 = plotHeight;
        CrosshairLine.Visibility = Visibility.Visible;

        Canvas.SetLeft(MarkerDot, pt.X - MarkerDot.Width / 2.0);
        Canvas.SetTop(MarkerDot, pt.Y - MarkerDot.Height / 2.0);
        MarkerDot.Visibility = Visibility.Visible;
    }

    private void UpdateHeroDisplay()
    {
        if (_items.Count == 0)
        {
            HeroAmountText.Text = "0 đ";
            HeroCaptionText.Text = "Chưa có dữ liệu doanh thu";
            return;
        }

        if (_isHovering && _activeIndex >= 0 && _activeIndex < _items.Count)
        {
            var item = _items[_activeIndex];
            HeroAmountText.Text = $"{item.Revenue:N0} đ";
            HeroCaptionText.Text = $"{item.DateLabel} · {item.OrderCount:N0} đơn hàng";
        }
        else
        {
            var totalRev = _items.Sum(x => x.Revenue);
            var totalOrders = _items.Sum(x => x.OrderCount);
            HeroAmountText.Text = $"{totalRev:N0} đ";
            var suffix = _activeIndex >= 0 && _activeIndex < _items.Count && _items[_activeIndex].Revenue > 0
                ? $" · Đỉnh {_items[_activeIndex].DateLabel}: {_items[_activeIndex].Revenue:N0} đ"
                : string.Empty;
            HeroCaptionText.Text = $"Tổng {PeriodLabel} · {totalOrders:N0} đơn hàng{suffix}";
        }
    }

    private void OnPlotMouseMove(object sender, MouseEventArgs e)
    {
        if (_points.Count == 0) return;

        var pos = e.GetPosition(PlotHost);
        var nearest = 0;
        var bestDist = double.MaxValue;
        for (var i = 0; i < _points.Count; i++)
        {
            var dist = Math.Abs(_points[i].X - pos.X);
            if (dist < bestDist)
            {
                bestDist = dist;
                nearest = i;
            }
        }

        _isHovering = true;
        if (nearest != _activeIndex)
        {
            _activeIndex = nearest;
            UpdateMarker(_activeIndex, PlotHost.ActualHeight);
            AxisCanvas.Children.Clear();
            RenderXAxisLabels(PlotHost.ActualWidth);
        }
        UpdateHeroDisplay();
    }

    private void OnPlotMouseLeave(object sender, MouseEventArgs e)
    {
        if (_points.Count == 0) return;
        _isHovering = false;
        _activeIndex = PickDefaultHighlightIndex(_items);
        UpdateMarker(_activeIndex, PlotHost.ActualHeight);
        AxisCanvas.Children.Clear();
        RenderXAxisLabels(PlotHost.ActualWidth);
        UpdateHeroDisplay();
    }

    /// <summary>
    /// Fritsch–Carlson monotone cubic spline converted to WPF cubic Bézier segments:
    /// produces smooth curves without ever dipping below the zero baseline.
    /// </summary>
    private static (StreamGeometry Stroke, StreamGeometry Area) BuildMonotoneSplineGeometries(
        IReadOnlyList<Point> pts,
        double baselineY)
    {
        var stroke = new StreamGeometry();
        var area = new StreamGeometry();

        if (pts.Count == 0) return (stroke, area);

        if (pts.Count == 1)
        {
            using (var ctx = stroke.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                ctx.LineTo(new Point(pts[0].X + 0.1, pts[0].Y), true, true);
            }
            stroke.Freeze();
            area.Freeze();
            return (stroke, area);
        }

        var n = pts.Count;
        var dx = new double[n - 1];
        var m = new double[n - 1];
        for (var i = 0; i < n - 1; i++)
        {
            dx[i] = Math.Max(0.001, pts[i + 1].X - pts[i].X);
            m[i] = (pts[i + 1].Y - pts[i].Y) / dx[i];
        }

        var tangents = new double[n];
        tangents[0] = m[0];
        tangents[n - 1] = m[n - 2];
        for (var i = 1; i < n - 1; i++)
        {
            if (m[i - 1] * m[i] <= 0)
            {
                tangents[i] = 0;
            }
            else
            {
                var w1 = 2 * dx[i] + dx[i - 1];
                var w2 = dx[i] + 2 * dx[i - 1];
                tangents[i] = (w1 + w2) / (w1 / m[i - 1] + w2 / m[i]);
            }
        }

        void DrawCurve(StreamGeometryContext ctx, bool closeToBaseline)
        {
            if (closeToBaseline)
            {
                ctx.BeginFigure(new Point(pts[0].X, baselineY), true, true);
                ctx.LineTo(pts[0], false, false);
            }
            else
            {
                ctx.BeginFigure(pts[0], false, false);
            }

            for (var i = 0; i < n - 1; i++)
            {
                var segDx = dx[i] / 3.0;
                var c1 = new Point(pts[i].X + segDx, Math.Min(baselineY, pts[i].Y + tangents[i] * segDx));
                var c2 = new Point(pts[i + 1].X - segDx, Math.Min(baselineY, pts[i + 1].Y - tangents[i + 1] * segDx));
                ctx.BezierTo(c1, c2, pts[i + 1], true, true);
            }

            if (closeToBaseline)
            {
                ctx.LineTo(new Point(pts[n - 1].X, baselineY), false, false);
            }
        }

        using (var sctx = stroke.Open()) DrawCurve(sctx, false);
        using (var actx = area.Open()) DrawCurve(actx, true);

        stroke.Freeze();
        area.Freeze();
        return (stroke, area);
    }
}
