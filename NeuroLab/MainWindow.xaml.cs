using System;
using System.Windows;
using System.Windows.Input;
using NeuroLab.ViewModels;

namespace NeuroLab;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;

        _vm.VisualsUpdated += OnVisualsUpdated;
        Closed += (_, _) => _vm.Dispose();
        OnVisualsUpdated();
    }

    private void OnVisualsUpdated()
    {
        ArenaCanvas.ShowPredictionDetails = _vm.ShowPredictionDetails;
        ArenaCanvas.BindEnvironment(_vm.CurrentGame);
        NetworkVisualizer.UpdateSnapshot(
            _vm.GetVisualSnapshot(),
            _vm.CurrentGame.InputLabels,
            _vm.CurrentGame.ActionLabels,
            _vm.LastSelectedAction);
        LearningChart.UpdateMetrics(_vm.GetEpisodeHistory());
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
}
