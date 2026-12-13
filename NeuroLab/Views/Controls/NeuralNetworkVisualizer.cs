using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NeuroLab.Integration;

namespace NeuroLab.Views.Controls;

/// <summary>
/// Live WPF visualizer for the 103KNN Spiking Neural Network topology, weights, and activations.
/// </summary>
public sealed class NeuralNetworkVisualizer : FrameworkElement
{
    private NetworkVisualSnapshot? _snapshot;
    private string[] _inputLabels = Array.Empty<string>();
    private string[] _outputLabels = Array.Empty<string>();
    private int _selectedAction = -1;

    private static readonly Brush BgBrush = new SolidColorBrush(Color.FromRgb(13, 18, 30));
    private static readonly Pen PosWeightPen = new(new SolidColorBrush(Color.FromArgb(110, 56, 189, 248)), 1.1);
    private static readonly Pen NegWeightPen = new(new SolidColorBrush(Color.FromArgb(90, 248, 113, 113)), 1.0);
    private static readonly Pen NodeBorderPen = new(new SolidColorBrush(Color.FromRgb(100, 116, 139)), 1.2);
    private static readonly Pen ActiveBorderPen = new(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 2.0);
    private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
    private static readonly Typeface LabelTypeface = new("Segoe UI");

    static NeuralNetworkVisualizer()
    {
        BgBrush.Freeze();
        PosWeightPen.Freeze();
        NegWeightPen.Freeze();
        NodeBorderPen.Freeze();
        ActiveBorderPen.Freeze();
        TextBrush.Freeze();
    }

    public void UpdateSnapshot(NetworkVisualSnapshot snapshot, string[] inputLabels, string[] outputLabels, int selectedAction)
    {
        _snapshot = snapshot;
        _inputLabels = inputLabels;
        _outputLabels = outputLabels;
        _selectedAction = selectedAction;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        dc.DrawRoundedRectangle(BgBrush, null, new Rect(0, 0, w, h), 8, 8);

        if (_snapshot == null || _snapshot.LayerSizes.Length < 2)
        {
            var msg = new FormattedText("103KNN Engine Idle", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, LabelTypeface, 12, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(msg, new Point((w - msg.Width) / 2, (h - msg.Height) / 2));
            return;
        }

        int numLayers = _snapshot.LayerSizes.Length;
        double padX = 76;
        double padY = 20;
        double usableW = Math.Max(40, w - padX * 2);
        double usableH = Math.Max(40, h - padY * 2);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Cap rendered neurons per hidden layer for visual clarity
        int[] displayCounts = new int[numLayers];
        Point[][] positions = new Point[numLayers][];

        for (int l = 0; l < numLayers; l++)
        {
            int actual = _snapshot.LayerSizes[l];
            int count = (l == 0 || l == numLayers - 1) ? actual : Math.Min(actual, 12);
            displayCounts[l] = count;
            positions[l] = new Point[count];

            double x = padX + (usableW * l / (numLayers - 1));
            for (int i = 0; i < count; i++)
            {
                double y = count == 1
                    ? padY + usableH / 2
                    : padY + (usableH * i / (count - 1));
                positions[l][i] = new Point(x, y);
            }
        }

        // Draw synaptic connections
        for (int l = 0; l < numLayers - 1; l++)
        {
            int srcCount = displayCounts[l];
            int dstCount = displayCounts[l + 1];
            int actualSrc = _snapshot.LayerSizes[l];
            float[] weights = l < _snapshot.LayerWeights.Length ? _snapshot.LayerWeights[l] : Array.Empty<float>();

            for (int j = 0; j < dstCount; j++)
            {
                for (int i = 0; i < srcCount; i++)
                {
                    int wIdx = j * actualSrc + i;
                    float weight = wIdx < weights.Length ? weights[wIdx] : 0f;
                    if (Math.Abs(weight) < 0.05f) continue;

                    dc.DrawLine(weight >= 0 ? PosWeightPen : NegWeightPen, positions[l][i], positions[l + 1][j]);
                }
            }
        }

        // Draw neurons
        for (int l = 0; l < numLayers; l++)
        {
            int count = displayCounts[l];
            for (int i = 0; i < count; i++)
            {
                double activation = 0.2;
                bool isSelectedOutput = false;

                if (l == 0 && _snapshot.LastInput != null && i < _snapshot.LastInput.Length)
                {
                    activation = Math.Clamp(_snapshot.LastInput[i], 0f, 1f);
                }
                else if (l == numLayers - 1 && _snapshot.LastOutput != null && i < _snapshot.LastOutput.Length)
                {
                    activation = Math.Clamp(_snapshot.LastOutput[i], 0f, 1f);
                    isSelectedOutput = i == _selectedAction;
                }
                else
                {
                    activation = _snapshot.LifFiredCount > 0 ? 0.55 : 0.25;
                }

                byte g = (byte)(60 + activation * 165);
                byte b = (byte)(90 + activation * 160);
                var fill = new SolidColorBrush(Color.FromRgb(20, g, b));
                double radius = (l == 0 || l == numLayers - 1) ? 8 : 6;

                // Glowing radial aura for active neurons or selected action
                if (isSelectedOutput || activation > 0.6)
                {
                    Color glowColor = isSelectedOutput ? Color.FromRgb(34, 211, 238) : Color.FromRgb(56, 189, 248);
                    double auraRadius = isSelectedOutput ? radius * 2.8 : radius * 2.2;
                    var glowBrush = new RadialGradientBrush(
                        Color.FromArgb((byte)(isSelectedOutput ? 160 : 90), glowColor.R, glowColor.G, glowColor.B),
                        Color.FromArgb(0, glowColor.R, glowColor.G, glowColor.B));
                    dc.DrawEllipse(glowBrush, null, positions[l][i], auraRadius, auraRadius);
                }

                dc.DrawEllipse(fill, isSelectedOutput ? ActiveBorderPen : NodeBorderPen, positions[l][i], radius, radius);

                // Input labels on left
                if (l == 0 && i < _inputLabels.Length)
                {
                    var ft = new FormattedText(_inputLabels[i], CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, LabelTypeface, 10, TextBrush, dpi);
                    dc.DrawText(ft, new Point(positions[l][i].X - radius - ft.Width - 6, positions[l][i].Y - ft.Height / 2));
                }

                // Output labels on right
                if (l == numLayers - 1 && i < _outputLabels.Length)
                {
                    var brush = isSelectedOutput ? Brushes.Cyan : TextBrush;
                    var ft = new FormattedText(_outputLabels[i], CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, LabelTypeface, 10.5, brush, dpi);
                    dc.DrawText(ft, new Point(positions[l][i].X + radius + 6, positions[l][i].Y - ft.Height / 2));
                }
            }
        }
    }
}
