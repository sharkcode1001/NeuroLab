using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NeuroLab.Learning;

namespace NeuroLab.Views.Controls;

/// <summary>
/// Real-time dual-line chart displaying Success/Interception Rate (%) and Training Loss across episodes.
/// </summary>
public sealed class LearningChartControl : FrameworkElement
{
    private IReadOnlyList<EpisodeMetric> _metrics = Array.Empty<EpisodeMetric>();

    private static readonly Brush BgBrush = new SolidColorBrush(Color.FromRgb(13, 18, 30));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(45, 148, 163, 184)), 1.0);
    private static readonly Pen SuccessPen = new(new SolidColorBrush(Color.FromRgb(34, 211, 238)), 2.0);
    private static readonly Pen LossPen = new(new SolidColorBrush(Color.FromRgb(251, 191, 36)), 1.8);
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
    private static readonly Typeface ChartFont = new("Segoe UI");

    static LearningChartControl()
    {
        BgBrush.Freeze();
        GridPen.Freeze();
        SuccessPen.Freeze();
        LossPen.Freeze();
        TextBrush.Freeze();
    }

    public void UpdateMetrics(IReadOnlyList<EpisodeMetric> metrics)
    {
        _metrics = metrics;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 20 || h <= 20) return;

        dc.DrawRoundedRectangle(BgBrush, null, new Rect(0, 0, w, h), 8, 8);

        double padL = 36, padR = 14, padT = 22, padB = 18;
        double plotW = Math.Max(10, w - padL - padR);
        double plotH = Math.Max(10, h - padT - padB);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Horizontal grid lines (0%, 50%, 100%)
        for (int i = 0; i <= 2; i++)
        {
            double y = padT + plotH * i / 2.0;
            dc.DrawLine(GridPen, new Point(padL, y), new Point(padL + plotW, y));
            string label = $"{100 - i * 50}%";
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ChartFont, 9.5, TextBrush, dpi);
            dc.DrawText(ft, new Point(4, y - ft.Height / 2));
        }

        // Legend
        var legendSuccess = new FormattedText("■ Éxito % (móvil)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ChartFont, 10, SuccessPen.Brush, dpi);
        var legendLoss = new FormattedText("■ Error / Loss (bajar = mejor)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ChartFont, 10, LossPen.Brush, dpi);
        dc.DrawText(legendSuccess, new Point(padL, 4));
        dc.DrawText(legendLoss, new Point(padL + legendSuccess.Width + 14, 4));

        if (_metrics.Count < 2)
        {
            var emptyFt = new FormattedText("Completa 2+ episodios (Run Live o Train +50) para ver la curva",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ChartFont, 10.5, TextBrush, dpi);
            dc.DrawText(emptyFt, new Point(padL + Math.Max(0, (plotW - emptyFt.Width) / 2), padT + plotH / 2 - emptyFt.Height / 2));
            return;
        }

        int maxPoints = 120;
        int start = Math.Max(0, _metrics.Count - maxPoints);
        int count = _metrics.Count - start;

        double maxLoss = 0.05;
        for (int i = start; i < _metrics.Count; i++)
        {
            if (_metrics[i].AverageLoss > maxLoss) maxLoss = _metrics[i].AverageLoss;
        }

        var successGeo = new StreamGeometry();
        var lossGeo = new StreamGeometry();

        using (var sg = successGeo.Open())
        using (var lg = lossGeo.Open())
        {
            double rollingSum = 0;
            int window = 10;

            for (int i = 0; i < count; i++)
            {
                int idx = start + i;
                rollingSum += _metrics[idx].IsSuccess ? 100.0 : 0.0;
                if (i >= window) rollingSum -= _metrics[idx - window].IsSuccess ? 100.0 : 0.0;
                double rollingRate = rollingSum / Math.Min(i + 1, window);

                double x = padL + (plotW * i / Math.Max(1, count - 1));
                double ySuccess = padT + plotH * (1.0 - Math.Clamp(rollingRate / 100.0, 0.0, 1.0));
                double yLoss = padT + plotH * (1.0 - Math.Clamp(_metrics[idx].AverageLoss / maxLoss, 0.0, 1.0));

                var ptS = new Point(x, ySuccess);
                var ptL = new Point(x, yLoss);
                if (i == 0)
                {
                    sg.BeginFigure(ptS, false, false);
                    lg.BeginFigure(ptL, false, false);
                }
                else
                {
                    sg.LineTo(ptS, true, false);
                    lg.LineTo(ptL, true, false);
                }
            }
        }

        successGeo.Freeze();
        lossGeo.Freeze();
        dc.DrawGeometry(null, LossPen, lossGeo);
        dc.DrawGeometry(null, SuccessPen, successGeo);
    }
}
