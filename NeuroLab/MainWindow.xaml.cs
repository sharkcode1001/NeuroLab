using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using NeuroLab.Services;
using NeuroLab.ViewModels;

namespace NeuroLab;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly GifRecorder _gifRecorder = new(fps: 8, maxWidth: 1280, maxSeconds: 15);
    private int _lastChartEpisodeCount = -1;
    private string _lastChartGameId = string.Empty;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;

        _gifRecorder.FrameCaptured += count =>
        {
            if (_gifRecorder.IsRecording)
                RecordGifButton.Content = $"⏹ Stop GIF ({count})";
        };

        _vm.VisualsUpdated += OnVisualsUpdated;
        Closed += (_, _) =>
        {
            _gifRecorder.Dispose();
            _vm.Dispose();
        };
        OnVisualsUpdated();
    }

    private void OnVisualsUpdated()
    {
        ArenaCanvas.ShowPredictionDetails = _vm.ShowPredictionDetails;
        ArenaCanvas.BindEnvironment(_vm.CurrentGame);
        if (_vm.IsTemporalMode)
        {
            switch (_vm.CurrentGame)
            {
                case Games.PulseEnvironment pe:
                    TemporalVisualizer.UpdateState(
                        pe.LastResult, pe.InputLabels, pe.ActionLabels, pe.Core.DurationSeconds,
                        pe.LastEvalK3 > 0 ? pe.LastEvalK3 : pe.Core.RollingAccuracyK3,
                        pe.LastEvalK1 > 0 ? pe.LastEvalK1 : pe.Core.RollingAccuracyK1,
                        pe.LastEvalShuffle, pe.Core.ParametersK3, pe.Core.ParametersK1,
                        pe.Core.StateFloatsK3, pe.Core.StateFloatsK1,
                        pe.Core.LastSilenceSynOps, pe.Core.LastSilenceLatencyUs);
                    break;
                case Games.SonarEnvironment se:
                    TemporalVisualizer.UpdateState(
                        se.LastResult, se.InputLabels, se.ActionLabels, se.Core.DurationSeconds,
                        se.LastEvalK3 > 0 ? se.LastEvalK3 : se.Core.RollingAccuracyK3,
                        se.LastEvalK1 > 0 ? se.LastEvalK1 : se.Core.RollingAccuracyK1,
                        se.LastEvalShuffle, se.Core.ParametersK3, se.Core.ParametersK1,
                        se.Core.StateFloatsK3, se.Core.StateFloatsK1,
                        se.Core.LastSilenceSynOps, se.Core.LastSilenceLatencyUs);
                    break;
                case Games.NeuroGateEnvironment ge:
                    TemporalVisualizer.UpdateState(
                        ge.LastResult, ge.InputLabels, ge.ActionLabels, ge.Core.DurationSeconds,
                        ge.LastEvalK3 > 0 ? ge.LastEvalK3 : ge.Core.RollingAccuracyK3,
                        ge.LastEvalK1 > 0 ? ge.LastEvalK1 : ge.Core.RollingAccuracyK1,
                        ge.LastEvalShuffle, ge.Core.ParametersK3, ge.Core.ParametersK1,
                        ge.Core.StateFloatsK3, ge.Core.StateFloatsK1,
                        ge.Core.LastSilenceSynOps, ge.Core.LastSilenceLatencyUs);
                    break;
                case Games.NeuroMeteorEnvironment me:
                    TemporalVisualizer.UpdateState(
                        me.LastResult, me.InputLabels, me.ActionLabels, me.Core.DurationSeconds,
                        me.LastEvalK3 > 0 ? me.LastEvalK3 : me.Core.RollingAccuracyK3,
                        me.LastEvalK1 > 0 ? me.LastEvalK1 : me.Core.RollingAccuracyK1,
                        me.LastEvalShuffle, me.Core.ParametersK3, me.Core.ParametersK1,
                        me.Core.StateFloatsK3, me.Core.StateFloatsK1,
                        me.Core.LastSilenceSynOps, me.Core.LastSilenceLatencyUs);
                    break;
                case Games.TemporalLanderEnvironment tl:
                    TemporalVisualizer.UpdateState(
                        tl.LastResult, tl.InputLabels, tl.ActionLabels, tl.Core.DurationSeconds,
                        tl.LastEvalK3 > 0 ? tl.LastEvalK3 : tl.Core.RollingAccuracyK3,
                        tl.LastEvalK1 > 0 ? tl.LastEvalK1 : tl.Core.RollingAccuracyK1,
                        tl.LastEvalShuffle, tl.Core.ParametersK3, tl.Core.ParametersK1,
                        tl.Core.StateFloatsK3, tl.Core.StateFloatsK1,
                        tl.Core.LastSilenceSynOps, tl.Core.LastSilenceLatencyUs);
                    break;
            }
        }
        else
        {
            NetworkVisualizer.UpdateSnapshot(
                _vm.GetVisualSnapshot(),
                _vm.CurrentGame.InputLabels,
                _vm.CurrentGame.ActionLabels,
                _vm.LastSelectedAction);
        }

        var history = _vm.GetEpisodeHistory();
        string gameId = _vm.CurrentGame.Id;
        if (history.Count != _lastChartEpisodeCount || gameId != _lastChartGameId)
        {
            _lastChartEpisodeCount = history.Count;
            _lastChartGameId = gameId;
            LearningChart.UpdateMetrics(history);
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.W or Key.Up)
            _vm.SetHumanPaddleInput(-1);
        else if (e.Key is Key.S or Key.Down)
            _vm.SetHumanPaddleInput(1);
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.W or Key.Up or Key.S or Key.Down)
            _vm.SetHumanPaddleInput(0);
    }

    private void ShdDemoButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new Views.ShdShowcaseWindow { Owner = this };
        win.Show();
    }

    private async void RecordGifButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_gifRecorder.IsRecording)
        {
            if (Content is not FrameworkElement target) return;

            RecordGifButton.Style = (Style)FindResource("DangerButton");
            RecordGifButton.Content = "⏹ Stop GIF (0)";
            _gifRecorder.Start(target);
            _vm.SetStatus("RECORDING GIF...");
            return;
        }

        RecordGifButton.IsEnabled = false;
        RecordGifButton.Content = "⏳ Encoding...";
        _vm.SetStatus("ENCODING GIF...");

        try
        {
            byte[] gifBytes = await _gifRecorder.StopAndEncodeAsync();
            if (gifBytes.Length == 0)
            {
                _vm.SetStatus("GIF RECORDING EMPTY");
                return;
            }

            var dlg = new SaveFileDialog
            {
                Title = "Save NeuroLab Demo GIF",
                Filter = "Animated GIF (*.gif)|*.gif",
                FileName = $"neurolab_{_vm.CurrentGame.Id}_demo.gif"
            };

            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, gifBytes);
                _vm.SetStatus($"GIF SAVED: {Path.GetFileName(dlg.FileName)} ({gifBytes.Length / 1024} KB)");
            }
            else
            {
                _vm.SetStatus("GIF SAVE CANCELLED");
            }
        }
        catch (Exception ex)
        {
            _vm.SetStatus($"GIF ERROR: {ex.Message}");
        }
        finally
        {
            RecordGifButton.Style = (Style)FindResource("NeuroButton");
            RecordGifButton.Content = "⏺ Record GIF";
            RecordGifButton.IsEnabled = true;
        }
    }
}
