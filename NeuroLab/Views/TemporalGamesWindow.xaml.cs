using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using _103KNN.Neuromorphic.Core;
using NeuroLab.TemporalGames;

namespace NeuroLab.Views;

public partial class TemporalGamesWindow : Window
{
    private readonly NeuroPulseGame _pulse = new(seed: 103);
    private readonly NeuroSonarGame _sonar = new(seed: 207);
    private ITemporalSequenceGame _active;
    private TemporalRoundResult? _lastResult;
    private readonly DispatcherTimer _timer;
    private bool _running;
    private bool _spanish = true;
    private bool _busy;
    private int _tickCount;
    private double? _lastEvalK3;
    private double? _lastEvalK1;
    private double? _lastEvalShuf;
    private double _radarAngle;

    private static readonly Color[] ChannelColors =
    {
        Color.FromRgb(56, 189, 248),  // cyan
        Color.FromRgb(52, 211, 153),  // emerald
        Color.FromRgb(251, 191, 36),  // amber
        Color.FromRgb(244, 114, 182), // pink
        Color.FromRgb(167, 139, 250), // violet
        Color.FromRgb(248, 113, 113)  // coral
    };

    public TemporalGamesWindow()
    {
        InitializeComponent();
        _active = _pulse;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _timer.Tick += Timer_Tick;
        Closed += (_, _) => _timer.Stop();
        ApplyLanguage();
        RebuildBars(null);
        RedrawAll();
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_busy) return;
        _tickCount++;
        _radarAngle = (_radarAngle + 34) % 360;
        bool shuffle = ShuffleCheck.IsChecked == true;
        bool silence = SilenceCheck.IsChecked == true && (_tickCount % 3 == 0);
        _lastResult = _active.StepRound(train: !shuffle, shuffleTimes: shuffle, simulateSilence: silence);
        UpdateKpis();
        RebuildBars(_lastResult);
        RedrawAll();
    }

    private void SelectPulseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _active = _pulse;
        _lastResult = null;
        _lastEvalK3 = _lastEvalK1 = _lastEvalShuf = null;
        ApplyLanguage();
        UpdateKpis();
        RebuildBars(null);
        RedrawAll();
    }

    private void SelectSonarBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _active = _sonar;
        _lastResult = null;
        _lastEvalK3 = _lastEvalK1 = _lastEvalShuf = null;
        ApplyLanguage();
        UpdateKpis();
        RebuildBars(null);
        RedrawAll();
    }

    private void LangBtn_Click(object sender, RoutedEventArgs e)
    {
        _spanish = !_spanish;
        ApplyLanguage();
        UpdateKpis();
        RebuildBars(_lastResult);
    }

    private void ToggleRunBtn_Click(object sender, RoutedEventArgs e)
    {
        _running = !_running;
        if (_running) _timer.Start();
        else _timer.Stop();
        ApplyLanguage();
    }

    private async void Train500Btn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        bool wasRunning = _running;
        _timer.Stop();
        Train500Btn.IsEnabled = false;
        EvalBtn.IsEnabled = false;
        LastOutcomeText.Text = _spanish ? "Entrenando 500 rondas..." : "Training 500 rounds...";

        var game = _active;
        var eval = await Task.Run(() =>
        {
            game.TrainBatch(500);
            return game.Evaluate(200);
        });

        _lastEvalK3 = eval.AccuracyK3;
        _lastEvalK1 = eval.AccuracyK1;
        _lastEvalShuf = eval.ShuffledAccuracyK3;
        _lastResult = game.StepRound(train: false, shuffleTimes: ShuffleCheck.IsChecked == true);
        _busy = false;
        Train500Btn.IsEnabled = true;
        EvalBtn.IsEnabled = true;
        UpdateKpis();
        RebuildBars(_lastResult);
        RedrawAll();
        if (wasRunning) _timer.Start();
    }

    private async void EvalBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        EvalBtn.IsEnabled = false;
        var game = _active;
        var eval = await Task.Run(() => game.Evaluate(200));
        _lastEvalK3 = eval.AccuracyK3;
        _lastEvalK1 = eval.AccuracyK1;
        _lastEvalShuf = eval.ShuffledAccuracyK3;
        _busy = false;
        EvalBtn.IsEnabled = true;
        UpdateKpis();
    }

    private void ResetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _active.ResetNetworks(_active.Id == "pulse" ? 103 : 207);
        _lastResult = null;
        _lastEvalK3 = _lastEvalK1 = _lastEvalShuf = null;
        UpdateKpis();
        RebuildBars(null);
        RedrawAll();
    }

    private void OptionCheck_Changed(object sender, RoutedEventArgs e)
    {
        UpdateKpis();
    }

    private void ApplyLanguage()
    {
        LangBtn.Content = _spanish ? "🌐 EN" : "🌐 ES";
        SubtitleText.Text = _spanish
            ? "Arenas nativas orientadas a eventos para TemporalMultiTauNetwork (K=3, τ = 0,05 / 0,25 / 1,25 s, 1.0.1-alpha.10)"
            : "Native event-driven arenas for TemporalMultiTauNetwork (K=3, τ = 0.05 / 0.25 / 1.25 s, 1.0.1-alpha.10)";

        GameTitleText.Text = _spanish ? _active.TitleEs : _active.TitleEn;
        GameDescText.Text = _spanish ? _active.DescriptionEs : _active.DescriptionEn;

        KpiK3Label.Text = _spanish ? "TEMPORAL K=3 (PREC.)" : "TEMPORAL K=3 (ACC)";
        KpiK1Label.Text = _spanish ? "CONTROL K=1 (PREC.)" : "CONTROL K=1 (ACC)";
        KpiShufLabel.Text = _spanish ? "CONTROL SHUFFLE" : "SHUFFLE CONTROL";
        KpiBurstLabel.Text = _spanish ? "RÁFAGA (SYNOPS / µS)" : "BURST (SYNOPS / µS)";
        KpiSilLabel.Text = _spanish ? "SILENCIO (SYNOPS / µS)" : "SILENCE (SYNOPS / µS)";
        KpiShufSub.Text = _spanish ? "Azar = 25,0%" : "Chance = 25.0%";
        KpiSilSub.Text = _spanish ? "Estado perezoso = 0 ops" : "Lazy state = zero ops";
        TimelineLabel.Text = _spanish
            ? "FLUJO DE EVENTOS GRADUADOS (mismos canales y duración en todas las clases)"
            : "GRADED EVENT STREAM (exact same channels & duration across classes)";
        ProbTitleText.Text = _spanish ? "Predicción en vivo (K=3 vs K=1)" : "Live Prediction (K=3 vs K=1)";

        ToggleRunBtn.Content = _running
            ? (_spanish ? "⏸ Pausar" : "⏸ Pause")
            : (_spanish ? "▶ Iniciar vivo" : "▶ Start Live");
        Train500Btn.Content = _spanish ? "⚡ Entrenar 500 rondas" : "⚡ Train 500 Rounds";
        EvalBtn.Content = _spanish ? "📊 Evaluar (200)" : "📊 Evaluate (200)";
        ShuffleCheck.Content = _spanish ? "Shuffle Times (control)" : "Shuffle Times (control)";
        SilenceCheck.Content = _spanish ? "Insertar silencio" : "Insert Silence Frames";
        ResetBtn.Content = _spanish ? "↺ Reiniciar" : "↺ Reset";

        HonestyTitle.Text = _spanish ? "Alcance y control honesto" : "Scope & Honest Control";
        HonestyBody.Text = _spanish
            ? "Estos dos juegos están diseñados nativamente para 103KNN.Temporal (TrainEventsCrossEntropy sobre GradedEvent). Todas las clases emiten exactamente los mismos canales y duran lo mismo; contar eventos no resuelve el juego.\n\n• Activa 'Shuffle Times' para desordenar timestamps: la precisión debe caer hacia ~25%.\n• K=3 usa 3× más parámetros de entrada y 3× más estado oculto que K=1 (se muestran los conteos exactos arriba).\n• Los 11 juegos clásicos de NeuroLab siguen intactos en 103KNN.Neuromorphic.Core / Tasks."
            : "These two games are built natively for 103KNN.Temporal (TrainEventsCrossEntropy on GradedEvent). Every class fires the exact same channels over the exact same duration; counting events cannot solve the game.\n\n• Toggle 'Shuffle Times' to scramble timestamps: accuracy must drop toward ~25%.\n• K=3 uses 3× more input weights and 3× more hidden state than K=1 (exact counts shown above).\n• The 11 classic NeuroLab games remain untouched on 103KNN.Neuromorphic.Core / Tasks.";

        KpiK3Sub.Text = $"Params: {_active.ParametersK3:N0} | State: {_active.StateFloatsK3}";
        KpiK1Sub.Text = $"Params: {_active.ParametersK1:N0} | State: {_active.StateFloatsK1}";
        UpdateKpis();
    }

    private void UpdateKpis()
    {
        double acc3 = _lastEvalK3 ?? _active.RollingAccuracyK3;
        double acc1 = _lastEvalK1 ?? _active.RollingAccuracyK1;
        KpiK3Val.Text = $"{acc3 * 100:F1}%";
        KpiK1Val.Text = $"{acc1 * 100:F1}%";
        KpiShufVal.Text = _lastEvalShuf.HasValue ? $"{_lastEvalShuf.Value * 100:F1}%" : "—";
        KpiBurstVal.Text = $"{_active.LastBurstSynOps:N0} | {_active.LastBurstLatencyUs:F1} µs";
        KpiSilVal.Text = $"{_active.LastSilenceSynOps} | {_active.LastSilenceLatencyUs:F2} µs";
        KpiRoundsSub.Text = _spanish
            ? $"Rondas: {_active.RoundsTrained:N0} | Racha: {_active.CurrentStreak} (máx {_active.BestStreak})"
            : $"Rounds: {_active.RoundsTrained:N0} | Streak: {_active.CurrentStreak} (best {_active.BestStreak})";

        if (_lastResult == null)
        {
            LastOutcomeText.Text = _spanish
                ? "Pulsa 'Entrenar 500 rondas' o 'Iniciar vivo'."
                : "Press 'Train 500 Rounds' or 'Start Live'.";
            return;
        }
        if (_lastResult.IsSilence)
        {
            LastOutcomeText.Text = _spanish
                ? $"SILENCIO — 0 SynOps, {_lastResult.SilenceLatencyUsK3:F2} µs"
                : $"SILENCE — 0 SynOps, {_lastResult.SilenceLatencyUsK3:F2} µs";
            return;
        }

        string[] labels = _spanish ? _active.ClassLabelsEs : _active.ClassLabelsEn;
        bool ok = _lastResult.PredictedK3 == _lastResult.GameClass;
        string mark = ok ? "✓" : "✗";
        string shuf = _lastResult.Shuffled ? " [SHUFFLED]" : "";
        LastOutcomeText.Text = _spanish
            ? $"{mark} Real: {labels[_lastResult.GameClass]} | K=3: {labels[_lastResult.PredictedK3]} | K=1: {labels[_lastResult.PredictedK1]}{shuf}"
            : $"{mark} True: {labels[_lastResult.GameClass]} | K=3: {labels[_lastResult.PredictedK3]} | K=1: {labels[_lastResult.PredictedK1]}{shuf}";
    }

    private void RebuildBars(TemporalRoundResult? res)
    {
        BarsPanel.Children.Clear();
        string[] labels = _spanish ? _active.ClassLabelsEs : _active.ClassLabelsEn;
        for (int i = 0; i < _active.OutputDim; i++)
        {
            float p3 = res != null ? res.ProbsK3[i] : 0.25f;
            float p1 = res != null ? res.ProbsK1[i] : 0.25f;
            bool isTarget = res != null && !res.IsSilence && res.GameClass == i;
            bool isPred = res != null && !res.IsSilence && res.PredictedK3 == i;

            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var head = new DockPanel();
            var lbl = new TextBlock
            {
                Text = $"{(isTarget ? "★ " : "")}{labels[i]}",
                FontSize = 11.5,
                FontWeight = isTarget || isPred ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isTarget
                    ? new SolidColorBrush(Color.FromRgb(52, 211, 153))
                    : new SolidColorBrush(Color.FromRgb(226, 232, 240))
            };
            var pct = new TextBlock
            {
                Text = $"K=3 {p3 * 100:F0}%  |  K=1 {p1 * 100:F0}%",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184))
            };
            DockPanel.SetDock(pct, Dock.Right);
            head.Children.Add(pct);
            head.Children.Add(lbl);
            row.Children.Add(head);

            row.Children.Add(MakeBar(p3, Color.FromRgb(52, 211, 153), 10));
            row.Children.Add(MakeBar(p1, Color.FromRgb(251, 191, 36), 5, topMargin: 2));
            BarsPanel.Children.Add(row);
        }
    }

    private static Border MakeBar(float frac, Color color, double height, double topMargin = 3)
    {
        var track = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            Margin = new Thickness(0, topMargin, 0, 0)
        };
        track.Child = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(Math.Clamp(frac, 0f, 1f), GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - Math.Clamp(frac, 0f, 1f)), GridUnitType.Star) }
            }
        };
        var fill = new Border
        {
            CornerRadius = new CornerRadius(height / 2),
            Background = new SolidColorBrush(color)
        };
        ((Grid)track.Child).Children.Add(fill);
        return track;
    }

    private void ArenaCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawArena();
    private void TimelineCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawTimeline();
    private void RedrawAll() { DrawArena(); DrawTimeline(); }

    private void DrawArena()
    {
        ArenaCanvas.Children.Clear();
        double w = ArenaCanvas.ActualWidth;
        double h = ArenaCanvas.ActualHeight;
        if (w < 40 || h < 40) return;

        if (_lastResult?.IsSilence == true)
        {
            var txt = new TextBlock
            {
                Text = _spanish ? "SILENCIO — 0 SYNOPS" : "SILENCE — 0 SYNOPS",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250))
            };
            Canvas.SetLeft(txt, w / 2 - 105);
            Canvas.SetTop(txt, h / 2 - 12);
            ArenaCanvas.Children.Add(txt);
            return;
        }

        if (_active.Id == "pulse")
            DrawPulseArena(w, h);
        else
            DrawSonarArena(w, h);
    }

    private void DrawPulseArena(double w, double h)
    {
        double cy = h * 0.5;
        int n = 4;
        double spacing = Math.Min(115, (w - 80) / n);
        double startX = (w - spacing * (n - 1)) / 2;
        string[] labels = _spanish ? _active.ClassLabelsEs : _active.ClassLabelsEn;

        for (int i = 0; i < n; i++)
        {
            double cx = startX + i * spacing;
            bool isTarget = _lastResult != null && _lastResult.GameClass == i;
            bool isPred = _lastResult != null && _lastResult.PredictedK3 == i;
            float prob = _lastResult?.ProbsK3[i] ?? 0.25f;
            double r = 30 + prob * 20;

            Color stroke = isTarget && isPred
                ? Color.FromRgb(52, 211, 153)
                : isTarget
                    ? Color.FromRgb(56, 189, 248)
                    : isPred
                        ? Color.FromRgb(248, 113, 113)
                        : Color.FromRgb(51, 65, 85);

            var ell = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Stroke = new SolidColorBrush(stroke),
                StrokeThickness = isTarget || isPred ? 3.5 : 1.5,
                Fill = new SolidColorBrush(Color.FromArgb((byte)(40 + prob * 140), stroke.R, stroke.G, stroke.B))
            };
            Canvas.SetLeft(ell, cx - r);
            Canvas.SetTop(ell, cy - r);
            ArenaCanvas.Children.Add(ell);

            var num = new TextBlock
            {
                Text = $"L{i}\n{prob * 100:F0}%",
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                Foreground = Brushes.White
            };
            Canvas.SetLeft(num, cx - 18);
            Canvas.SetTop(num, cy - 16);
            ArenaCanvas.Children.Add(num);

            var cap = new TextBlock
            {
                Text = labels[i],
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184))
            };
            Canvas.SetLeft(cap, cx - 36);
            Canvas.SetTop(cap, cy + 54);
            ArenaCanvas.Children.Add(cap);
        }
    }

    private void DrawSonarArena(double w, double h)
    {
        double cx = w / 2;
        double cy = h / 2;
        double maxR = Math.Min(w, h) * 0.41;

        for (int ring = 1; ring <= 3; ring++)
        {
            double r = maxR * ring / 3.0;
            var e = new Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Stroke = new SolidColorBrush(Color.FromArgb(90, 56, 189, 248)),
                StrokeThickness = 1
            };
            Canvas.SetLeft(e, cx - r);
            Canvas.SetTop(e, cy - r);
            ArenaCanvas.Children.Add(e);
        }

        double rad = _radarAngle * Math.PI / 180.0;
        ArenaCanvas.Children.Add(new Line
        {
            X1 = cx, Y1 = cy,
            X2 = cx + Math.Cos(rad) * maxR,
            Y2 = cy + Math.Sin(rad) * maxR,
            Stroke = new SolidColorBrush(Color.FromArgb(160, 52, 211, 153)),
            StrokeThickness = 2
        });

        // Directional hydrophones: 1=N, 2=E, 3=S, 4=W
        var dirs = new (int Ch, string Name, double AngleDeg)[]
        {
            (1, "N", -90), (2, "E", 0), (3, "S", 90), (4, "W", 180)
        };
        foreach (var (ch, name, deg) in dirs)
        {
            double a = deg * Math.PI / 180.0;
            double frac = 0.65;
            if (_lastResult != null)
            {
                foreach (var ev in _lastResult.Events)
                    if (ev.Source == ch)
                        frac = 0.25 + 0.72 * Math.Clamp(ev.Timestamp / _active.DurationSeconds, 0f, 1f);
            }
            double bx = cx + Math.Cos(a) * maxR * frac;
            double by = cy + Math.Sin(a) * maxR * frac;
            var col = ChannelColors[ch % ChannelColors.Length];
            var dot = new Ellipse
            {
                Width = 18, Height = 18,
                Fill = new SolidColorBrush(col),
                Stroke = Brushes.White,
                StrokeThickness = 1.2
            };
            Canvas.SetLeft(dot, bx - 9);
            Canvas.SetTop(dot, by - 9);
            ArenaCanvas.Children.Add(dot);

            var lbl = new TextBlock
            {
                Text = name, FontSize = 11, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(col)
            };
            Canvas.SetLeft(lbl, cx + Math.Cos(a) * (maxR + 12) - 6);
            Canvas.SetTop(lbl, cy + Math.Sin(a) * (maxR + 12) - 8);
            ArenaCanvas.Children.Add(lbl);
        }
    }

    private void DrawTimeline()
    {
        TimelineCanvas.Children.Clear();
        double w = TimelineCanvas.ActualWidth;
        double h = TimelineCanvas.ActualHeight;
        if (w < 60 || h < 40) return;

        int chCount = _active.InputDim;
        double leftPad = 42;
        double plotW = w - leftPad - 10;
        double rowH = h / chCount;

        for (int c = 0; c < chCount; c++)
        {
            double y = rowH * c + rowH / 2;
            var col = ChannelColors[c % ChannelColors.Length];
            var lbl = new TextBlock
            {
                Text = _active.ChannelLabels[c],
                FontSize = 9.5, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(col)
            };
            Canvas.SetLeft(lbl, 0);
            Canvas.SetTop(lbl, y - 7);
            TimelineCanvas.Children.Add(lbl);

            TimelineCanvas.Children.Add(new Line
            {
                X1 = leftPad, Y1 = y, X2 = w - 6, Y2 = y,
                Stroke = new SolidColorBrush(Color.FromArgb(60, 148, 163, 184)),
                StrokeThickness = 1
            });
        }

        if (_lastResult == null || _lastResult.IsSilence) return;
        foreach (var ev in _lastResult.Events)
        {
            int c = Math.Clamp(ev.Source, 0, chCount - 1);
            double x = leftPad + Math.Clamp(ev.Timestamp / _active.DurationSeconds, 0f, 1f) * plotW;
            double y = rowH * c + rowH / 2;
            var col = ChannelColors[c % ChannelColors.Length];
            var spike = new Rectangle
            {
                Width = 6,
                Height = Math.Max(8, rowH * 0.72),
                RadiusX = 2, RadiusY = 2,
                Fill = new SolidColorBrush(col)
            };
            Canvas.SetLeft(spike, x - 3);
            Canvas.SetTop(spike, y - spike.Height / 2);
            TimelineCanvas.Children.Add(spike);
        }
    }
}
