using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using _103KNN.Neuromorphic.Core;
using NeuroLab.TemporalGames;

namespace NeuroLab.Views.Controls;

/// <summary>
/// Dedicated visualizer for 103KNN.Temporal (K=3 multi-tau compartments).
/// Displays: (1) live GradedEvent raster, (2) 3 log-spaced memory banks (50 ms / 250 ms / 1.25 s),
/// and (3) K=3 vs K=1 vs Shuffle accuracy comparison bars.
/// </summary>
public sealed class TemporalVisualizerControl : FrameworkElement
{
    private TemporalRoundResult? _result;
    private string[] _channelLabels = Array.Empty<string>();
    private string[] _actionLabels = Array.Empty<string>();
    private float _duration = 0.5f;
    private double _accK3;
    private double _accK1;
    private double _accShuf;
    private int _paramsK3;
    private int _paramsK1;
    private int _stateK3;
    private int _stateK1;
    private long _silSynOps;
    private double _silUs;

    private static readonly Brush BgBrush = new SolidColorBrush(Color.FromRgb(10, 15, 28));
    private static readonly Pen BorderPen = new(new SolidColorBrush(Color.FromRgb(30, 58, 95)), 1.0);
    private static readonly Brush TextPrimary = new SolidColorBrush(Color.FromRgb(226, 232, 240));
    private static readonly Brush TextMuted = new SolidColorBrush(Color.FromRgb(148, 163, 184));
    private static readonly Brush Cyan = new SolidColorBrush(Color.FromRgb(34, 211, 238));
    private static readonly Brush Emerald = new SolidColorBrush(Color.FromRgb(52, 211, 153));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(251, 191, 36));
    private static readonly Brush Pink = new SolidColorBrush(Color.FromRgb(244, 114, 182));
    private static readonly Brush Violet = new SolidColorBrush(Color.FromRgb(167, 139, 250));
    private static readonly Brush TrackBg = new SolidColorBrush(Color.FromRgb(30, 41, 59));
    private static readonly Typeface Font = new("Segoe UI Semibold");
    private static readonly Color[] ChCols =
    {
        Color.FromRgb(56, 189, 248), Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36),
        Color.FromRgb(244, 114, 182), Color.FromRgb(167, 139, 250), Color.FromRgb(248, 113, 113)
    };

    public void UpdateState(
        TemporalRoundResult? result,
        string[] channelLabels,
        string[] actionLabels,
        float duration,
        double accK3,
        double accK1,
        double accShuf,
        int paramsK3,
        int paramsK1,
        int stateK3,
        int stateK1,
        long silSynOps,
        double silUs)
    {
        _result = result;
        _channelLabels = channelLabels;
        _actionLabels = actionLabels;
        _duration = Math.Max(0.1f, duration);
        _accK3 = accK3;
        _accK1 = accK1;
        _accShuf = accShuf;
        _paramsK3 = paramsK3;
        _paramsK1 = paramsK1;
        _stateK3 = stateK3;
        _stateK1 = stateK1;
        _silSynOps = silSynOps;
        _silUs = silUs;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 80 || h < 100) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRoundedRectangle(BgBrush, BorderPen, new Rect(0, 0, w, h), 8, 8);

        double pad = 10;
        double y = pad;

        // 1. K=3 Time-Memory Compartments diagram
        dc.DrawText(new FormattedText("3 MULTI-τ MEMORY COMPARTMENTS (per synapse)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, TextMuted, dpi), new Point(pad, y));
        y += 16;

        string[] taus = { "τ₁ FAST\n50 ms", "τ₂ MED\n250 ms", "τ₃ SLOW\n1.25 s" };
        Color[] tauCols = { Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(167, 139, 250) };
        double boxW = (w - pad * 2 - 12) / 3.0;
        double boxH = 44;
        bool activeBurst = _result != null && !_result.IsSilence;

        for (int k = 0; k < 3; k++)
        {
            double bx = pad + k * (boxW + 6);
            byte alpha = activeBurst ? (byte)(55 + k * 25) : (byte)22;
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromArgb(alpha, tauCols[k].R, tauCols[k].G, tauCols[k].B)),
                new Pen(new SolidColorBrush(tauCols[k]), activeBurst ? 1.8 : 1.0),
                new Rect(bx, y, boxW, boxH), 6, 6);
            dc.DrawText(new FormattedText(taus[k], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.8, TextPrimary, dpi), new Point(bx + 8, y + 8));
        }
        y += boxH + 10;

        // 2. Live GradedEvent Raster
        dc.DrawText(new FormattedText("LIVE GRADED EVENT RASTER", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, TextMuted, dpi), new Point(pad, y));
        y += 15;
        double rasterH = Math.Max(54, h * 0.28);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 23, 42)), BorderPen, new Rect(pad, y, w - pad * 2, rasterH), 6, 6);

        if (_result == null || _result.IsSilence)
        {
            var sil = new FormattedText($"🔇 SILENCE — {_silSynOps} SynOps ({_silUs:F2} µs)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 11, Violet, dpi);
            dc.DrawText(sil, new Point((w - sil.Width) / 2, y + rasterH / 2 - 8));
        }
        else if (_channelLabels.Length > 0)
        {
            int n = _channelLabels.Length;
            double rowH = (rasterH - 8) / n;
            double left = pad + 38;
            double plotW = w - left - pad - 8;
            for (int c = 0; c < n; c++)
            {
                double ry = y + 4 + c * rowH + rowH / 2;
                var cb = new SolidColorBrush(ChCols[c % ChCols.Length]);
                dc.DrawText(new FormattedText(_channelLabels[c], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 8.2, cb, dpi), new Point(pad + 5, ry - 6));
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(45, 148, 163, 184)), 0.8), new Point(left, ry), new Point(left + plotW, ry));
            }
            foreach (var ev in _result.Events)
            {
                int c = Math.Clamp(ev.Source, 0, n - 1);
                double ex = left + Math.Clamp(ev.Timestamp / _duration, 0f, 1f) * plotW;
                double ry = y + 4 + c * rowH + rowH / 2;
                dc.DrawRoundedRectangle(new SolidColorBrush(ChCols[c % ChCols.Length]), null, new Rect(ex - 2.5, ry - Math.Max(3, rowH * 0.34), 5, Math.Max(6, rowH * 0.68)), 2, 2);
            }
        }
        y += rasterH + 10;

        // 3. Honest K=3 vs K=1 vs Shuffle bars
        dc.DrawText(new FormattedText("ACCURACY COMPARISON (Chance = 25%)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, TextMuted, dpi), new Point(pad, y));
        y += 16;
        DrawBar(dc, pad, y, w - pad * 2, $"K=3 ({_paramsK3:N0} params, {_stateK3} st)", _accK3, Emerald, dpi);
        y += 28;
        DrawBar(dc, pad, y, w - pad * 2, $"K=1 ({_paramsK1:N0} params, {_stateK1} st)", _accK1, Amber, dpi);
        y += 28;
        DrawBar(dc, pad, y, w - pad * 2, "Shuffle Times (honest control)", _accShuf, Pink, dpi);
        y += 30;

        // 4. Silence indicator footer
        if (y + 18 <= h)
        {
            string foot = $"Silence pass: {_silSynOps} SynOps | {_silUs:F2} µs  •  ";
            if (_result != null && !_result.IsSilence && _actionLabels.Length > _result.PredictedK3 && _result.PredictedK3 >= 0)
                foot += $"Pred: {_actionLabels[_result.PredictedK3]}";
            dc.DrawText(new FormattedText(foot, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, Cyan, dpi), new Point(pad, y));
        }
    }

    private static void DrawBar(DrawingContext dc, double x, double y, double w, string label, double val, Brush fill, double dpi)
    {
        double clamped = Math.Clamp(val, 0.0, 1.0);
        dc.DrawText(new FormattedText($"{label}: {val * 100:F1}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, 9.5, TextPrimary, dpi), new Point(x, y));
        double barY = y + 14;
        dc.DrawRoundedRectangle(TrackBg, null, new Rect(x, barY, w, 9), 4, 4);
        if (clamped > 0.005)
            dc.DrawRoundedRectangle(fill, null, new Rect(x, barY, w * clamped, 9), 4, 4);
        // 25% chance marker
        double cx = x + w * 0.25;
        dc.DrawLine(new Pen(TextMuted, 1.0) { DashStyle = DashStyles.Dash }, new Point(cx, barY - 1), new Point(cx, barY + 10));
    }
}
