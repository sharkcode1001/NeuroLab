using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using _103KNN.Neuromorphic.Core;
using NeuroLab.Games;
using NeuroLab.Integration;
using NeuroLab.Learning;

namespace NeuroLab.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly Engine103KnnAdapter _adapter = new();
    private readonly ExperienceBuffer _buffer = new(32768);
    private readonly EvaluationService _evaluation = new();
    private readonly TrainingController _controller;
    private readonly DispatcherTimer _timer;

    private readonly PongEnvironment _pong = new();
    private readonly SnakeEnvironment _snake = new();
    private readonly MazeEnvironment _maze = new();
    private readonly RacerEnvironment _racer = new();
    private readonly CatchEnvironment _catch = new();
    private readonly EcosystemEnvironment _ecosystem = new();
    private readonly DodgeEnvironment _dodge = new();
    private readonly DroneEnvironment _drone = new();
    private readonly LanderEnvironment _lander = new();
    private readonly BattleRoyaleEnvironment _royale = new();
    private readonly InfiltratorEnvironment _infiltrator = new();
    private readonly PulseEnvironment _pulse = new();
    private readonly SonarEnvironment _sonar = new();
    private readonly NeuroGateEnvironment _gate = new();
    private readonly NeuroMeteorEnvironment _meteor = new();
    private readonly TemporalLanderEnvironment _tlander = new();

    private IGameEnvironment _currentGame;
    private int _lastSelectedAction = -1;

    private readonly Process _currentProcess = Process.GetCurrentProcess();
    private TimeSpan _prevAppCpuTime = Process.GetCurrentProcess().TotalProcessorTime;
    private DateTime _prevSampleUtc = DateTime.UtcNow;
    private readonly DispatcherTimer _telemetryTimer;

    public event Action? VisualsUpdated;

    public IReadOnlyList<IGameEnvironment> Games { get; }
    public IGameEnvironment CurrentGame
    {
        get => _currentGame;
        private set => SetProperty(ref _currentGame, value);
    }

    public bool IsPongSelected => _currentGame is PongEnvironment;
    public bool IsSnakeSelected => _currentGame is SnakeEnvironment;
    public bool IsMazeSelected => _currentGame is MazeEnvironment;
    public bool IsRacerSelected => _currentGame is RacerEnvironment;
    public bool IsCatchSelected => _currentGame is CatchEnvironment;
    public bool IsEcosystemSelected => _currentGame is EcosystemEnvironment;
    public bool IsDodgeSelected => _currentGame is DodgeEnvironment;
    public bool IsDroneSelected => _currentGame is DroneEnvironment;
    public bool IsLanderSelected => _currentGame is LanderEnvironment;
    public bool IsRoyaleSelected => _currentGame is BattleRoyaleEnvironment;
    public bool IsInfiltratorSelected => _currentGame is InfiltratorEnvironment;
    public bool IsPulseSelected => _currentGame is PulseEnvironment;
    public bool IsSonarSelected => _currentGame is SonarEnvironment;
    public bool IsGateSelected => _currentGame is NeuroGateEnvironment;
    public bool IsMeteorSelected => _currentGame is NeuroMeteorEnvironment;
    public bool IsTemporalLanderSelected => _currentGame is TemporalLanderEnvironment;
    public bool IsTemporalMode => _currentGame is PulseEnvironment or SonarEnvironment or NeuroGateEnvironment or NeuroMeteorEnvironment or TemporalLanderEnvironment;
    public bool IsClassicMode => !IsTemporalMode;

    public bool TemporalShuffleTimes
    {
        get => _currentGame switch
        {
            PulseEnvironment p => p.ShuffleTimes,
            SonarEnvironment s => s.ShuffleTimes,
            NeuroGateEnvironment g => g.ShuffleTimes,
            NeuroMeteorEnvironment m => m.ShuffleTimes,
            TemporalLanderEnvironment tl => tl.ShuffleTimes,
            _ => false
        };
        set
        {
            if (_currentGame is PulseEnvironment p) p.ShuffleTimes = value;
            else if (_currentGame is SonarEnvironment s) s.ShuffleTimes = value;
            else if (_currentGame is NeuroGateEnvironment g) g.ShuffleTimes = value;
            else if (_currentGame is NeuroMeteorEnvironment m) m.ShuffleTimes = value;
            else if (_currentGame is TemporalLanderEnvironment tl) tl.ShuffleTimes = value;
            OnPropertyChanged();
            VisualsUpdated?.Invoke();
        }
    }

    public bool TemporalIncludeSilence
    {
        get => _currentGame switch
        {
            PulseEnvironment p => p.IncludeSilenceWaves,
            SonarEnvironment s => s.IncludeSilenceWaves,
            NeuroGateEnvironment g => g.IncludeSilenceWaves,
            NeuroMeteorEnvironment m => m.IncludeSilenceWaves,
            TemporalLanderEnvironment tl => tl.IncludeSilenceWaves,
            _ => true
        };
        set
        {
            if (_currentGame is PulseEnvironment p) p.IncludeSilenceWaves = value;
            else if (_currentGame is SonarEnvironment s) s.IncludeSilenceWaves = value;
            else if (_currentGame is NeuroGateEnvironment g) g.IncludeSilenceWaves = value;
            else if (_currentGame is NeuroMeteorEnvironment m) m.IncludeSilenceWaves = value;
            else if (_currentGame is TemporalLanderEnvironment tl) tl.IncludeSilenceWaves = value;
            OnPropertyChanged();
            VisualsUpdated?.Invoke();
        }
    }

    private int _temporalTrainRounds = 600;
    public int TemporalTrainRounds
    {
        get => _temporalTrainRounds;
        set => SetProperty(ref _temporalTrainRounds, Math.Clamp(value, 50, 10000));
    }

    private float _temporalLearningRate = 0.002f;
    public float TemporalLearningRate
    {
        get => _temporalLearningRate;
        set => SetProperty(ref _temporalLearningRate, Math.Clamp(value, 0.0001f, 0.05f));
    }

    public string TemporalParamsSummary => _currentGame switch
    {
        PulseEnvironment p => $"K=3: {p.Core.ParametersK3:N0}p/{p.Core.StateFloatsK3}s | K=1: {p.Core.ParametersK1:N0}p/{p.Core.StateFloatsK1}s",
        SonarEnvironment s => $"K=3: {s.Core.ParametersK3:N0}p/{s.Core.StateFloatsK3}s | K=1: {s.Core.ParametersK1:N0}p/{s.Core.StateFloatsK1}s",
        NeuroGateEnvironment g => $"K=3: {g.Core.ParametersK3:N0}p/{g.Core.StateFloatsK3}s | K=1: {g.Core.ParametersK1:N0}p/{g.Core.StateFloatsK1}s",
        NeuroMeteorEnvironment m => $"K=3: {m.Core.ParametersK3:N0}p/{m.Core.StateFloatsK3}s | K=1: {m.Core.ParametersK1:N0}p/{m.Core.StateFloatsK1}s",
        TemporalLanderEnvironment tl => $"K=3: {tl.Core.ParametersK3:N0}p/{tl.Core.StateFloatsK3}s | K=1: {tl.Core.ParametersK1:N0}p/{tl.Core.StateFloatsK1}s",
        _ => "—"
    };

    public ICommand SelectModeCommand { get; private set; } = null!;

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetProperty(ref _isRunning, value))
            {
                if (value) _timer.Start();
                else _timer.Stop();
                OnPropertyChanged(nameof(PlayPauseText));
                StatusText = value ? "SIMULATION RUNNING" : "ENGINE READY";
            }
        }
    }

    public string PlayPauseText => IsRunning ? "⏸ Pause" : "▶ Run Live";

    private bool _isTrainingLive = true;
    public bool IsTrainingLive
    {
        get => _isTrainingLive;
        set => SetProperty(ref _isTrainingLive, value);
    }

    private bool _showPredictionDetails;
    public bool ShowPredictionDetails
    {
        get => _showPredictionDetails;
        set
        {
            if (SetProperty(ref _showPredictionDetails, value))
                VisualsUpdated?.Invoke();
        }
    }

    private bool _isBusyHeadless;
    public bool IsBusyHeadless
    {
        get => _isBusyHeadless;
        private set
        {
            if (SetProperty(ref _isBusyHeadless, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    // Hyperparameters & Custom Arbitrary Topology
    private string _hiddenLayersText = "32, 16";
    public string HiddenLayersText
    {
        get => _hiddenLayersText;
        set => SetProperty(ref _hiddenLayersText, value);
    }

    private float _learningRate = 0.002f;
    public float LearningRate
    {
        get => _learningRate;
        set
        {
            if (SetProperty(ref _learningRate, Math.Clamp(value, 0.0001f, 0.1f)))
                _controller.Config.LearningRate = _learningRate;
        }
    }

    private float _stdpRate = 0.002f;
    public float StdpRate
    {
        get => _stdpRate;
        set
        {
            if (SetProperty(ref _stdpRate, Math.Clamp(value, 0f, 0.05f)))
                _controller.Config.StdpRate = _stdpRate;
        }
    }

    private bool _useGuidedLearning = false;
    public bool UseGuidedLearning
    {
        get => _useGuidedLearning;
        set
        {
            if (SetProperty(ref _useGuidedLearning, value))
                _controller.Config.UseGuidedLearning = value;
        }
    }

    private bool _strictSpikingMode;
    public bool StrictSpikingMode
    {
        get => _strictSpikingMode;
        set
        {
            if (SetProperty(ref _strictSpikingMode, value))
                RebuildNetwork();
        }
    }

    private float _baseThreshold = 0.25f;
    public float BaseThreshold
    {
        get => _baseThreshold;
        set => SetProperty(ref _baseThreshold, Math.Clamp(value, 0.05f, 0.90f));
    }

    private float _membraneDecay = 0.90f;
    public float MembraneDecay
    {
        get => _membraneDecay;
        set => SetProperty(ref _membraneDecay, Math.Clamp(value, 0.50f, 0.99f));
    }

    private float _explorationRate = 0.10f;
    public float ExplorationRate
    {
        get => _explorationRate;
        set
        {
            if (SetProperty(ref _explorationRate, Math.Clamp(value, 0f, 0.50f)))
                _controller.Config.ExplorationRate = _explorationRate;
        }
    }

    private int _batchSize = 32;
    public int BatchSize
    {
        get => _batchSize;
        set
        {
            if (SetProperty(ref _batchSize, Math.Clamp(value, 8, 128)))
                _controller.Config.BatchSize = _batchSize;
        }
    }

    // Game-specific controls
    public float PongSpeedMultiplier
    {
        get => _pong.SpeedMultiplier;
        set
        {
            _pong.SpeedMultiplier = Math.Clamp(value, 0.5f, 2.2f);
            OnPropertyChanged();
        }
    }

    public bool HumanControlsLeft
    {
        get => _pong.HumanControlsLeft;
        set
        {
            _pong.HumanControlsLeft = value;
            OnPropertyChanged();
        }
    }

    public MazeSplit[] MazeSplits { get; } = { MazeSplit.Training, MazeSplit.Validation, MazeSplit.Unseen };
    public MazeSplit SelectedMazeSplit
    {
        get => _maze.CurrentSplit;
        set
        {
            if (_maze.CurrentSplit != value)
            {
                _maze.CurrentSplit = value;
                _maze.Reset();
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    public RacerTrackPreset[] TrackPresets { get; } = { RacerTrackPreset.Circuit, RacerTrackPreset.Technical, RacerTrackPreset.Oval, RacerTrackPreset.Random };
    public RacerTrackPreset SelectedTrackPreset
    {
        get => _racer.TrackPreset;
        set
        {
            if (_racer.TrackPreset != value)
            {
                _racer.TrackPreset = value;
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    public int[] InfiltratorGuardOptions { get; } = { 0, 1, 2, 3, 4, 5, 6, 8, 10 };
    public int[] InfiltratorCameraOptions { get; } = { 0, 1, 2, 3, 4, 5, 6, 8 };
    public string[] InfiltratorStepLimitOptions { get; } = { "Unlimited", "400", "500", "800", "1200", "2000" };

    public string InfiltratorStepLimit
    {
        get => _infiltrator.MaxSteps.HasValue ? _infiltrator.MaxSteps.Value.ToString() : "Unlimited";
        set
        {
            int? parsed = int.TryParse(value, out int limit) && limit > 0 ? limit : null;
            if (_infiltrator.MaxSteps != parsed)
            {
                _infiltrator.MaxSteps = parsed;
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    public int InfiltratorGuardCount
    {
        get => _infiltrator.GuardCount;
        set
        {
            if (_infiltrator.GuardCount != value)
            {
                _infiltrator.GuardCount = value;
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    public int InfiltratorCameraCount
    {
        get => _infiltrator.CameraCount;
        set
        {
            if (_infiltrator.CameraCount != value)
            {
                _infiltrator.CameraCount = value;
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    public int[] RoyaleBotCountOptions { get; } = { 5, 10, 15, 20, 25, 30 };

    public int RoyaleBotCount
    {
        get => _royale.ActiveBotCount;
        set
        {
            if (_royale.ActiveBotCount != value)
            {
                _royale.SetActiveBotCount(value);
                OnPropertyChanged();
                RefreshKpis(_evaluation.RollingLatencyMs, 0);
                VisualsUpdated?.Invoke();
            }
        }
    }

    public bool RoyaleAllNeuralNets
    {
        get => _royale.AllBotsUseNeuralNet;
        set
        {
            if (_royale.AllBotsUseNeuralNet != value)
            {
                _royale.AllBotsUseNeuralNet = value;
                OnPropertyChanged();
                VisualsUpdated?.Invoke();
            }
        }
    }

    // KPI Strings
    private string _statusText = "ENGINE READY";
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public void SetStatus(string status) => StatusText = status;

    private string _episodesText = "0";
    public string EpisodesText { get => _episodesText; private set => SetProperty(ref _episodesText, value); }

    private string _successRateText = "0.0%";
    public string SuccessRateText { get => _successRateText; private set => SetProperty(ref _successRateText, value); }

    private string _cumulativeSuccessRateText = "0.0%";
    public string CumulativeSuccessRateText { get => _cumulativeSuccessRateText; private set => SetProperty(ref _cumulativeSuccessRateText, value); }

    private string _trainingLossText = "0.000";
    public string TrainingLossText { get => _trainingLossText; private set => SetProperty(ref _trainingLossText, value); }

    private string _latencyText = "0.00 ms";
    public string LatencyText { get => _latencyText; private set => SetProperty(ref _latencyText, value); }

    private string _lifSpikesText = "0";
    public string LifSpikesText { get => _lifSpikesText; private set => SetProperty(ref _lifSpikesText, value); }

    private string _scoreSummaryText = "Score: 0";
    public string ScoreSummaryText { get => _scoreSummaryText; private set => SetProperty(ref _scoreSummaryText, value); }

    private string _cpuUsageText = "0.0%";
    public string CpuUsageText { get => _cpuUsageText; private set => SetProperty(ref _cpuUsageText, value); }

    private string _ramUsageText = "0 MB";
    public string RamUsageText { get => _ramUsageText; private set => SetProperty(ref _ramUsageText, value); }

    private string _appCpuText = "0.0%";
    public string AppCpuText { get => _appCpuText; private set => SetProperty(ref _appCpuText, value); }

    private string _appRamText = "0 MB";
    public string AppRamText { get => _appRamText; private set => SetProperty(ref _appRamText, value); }

    private string _learningSummaryText = "No episodes yet — press Run Live or Train";
    public string LearningSummaryText { get => _learningSummaryText; private set => SetProperty(ref _learningSummaryText, value); }

    private string _topologySummaryText = "—";
    public string TopologySummaryText { get => _topologySummaryText; private set => SetProperty(ref _topologySummaryText, value); }

    private string _neuralDetailsText = "Params: 0 | Events: 0 | SynOps: 0";
    public string NeuralDetailsText { get => _neuralDetailsText; private set => SetProperty(ref _neuralDetailsText, value); }

    // Training Center Advanced Properties
    private int _selectedTrainingTab = 0;
    public int SelectedTrainingTab
    {
        get => _selectedTrainingTab;
        set
        {
            if (SetProperty(ref _selectedTrainingTab, value))
            {
                OnPropertyChanged(nameof(IsTabBatchSelected));
                OnPropertyChanged(nameof(IsTabRegimeSelected));
                OnPropertyChanged(nameof(IsTabMemorySelected));
            }
        }
    }
    public bool IsTabBatchSelected => SelectedTrainingTab == 0;
    public bool IsTabRegimeSelected => SelectedTrainingTab == 1;
    public bool IsTabMemorySelected => SelectedTrainingTab == 2;

    private int _simulationSpeed = 1;
    public int SimulationSpeed
    {
        get => _simulationSpeed;
        set
        {
            if (SetProperty(ref _simulationSpeed, Math.Clamp(value, 1, 10)))
            {
                OnPropertyChanged(nameof(IsSpeed1x));
                OnPropertyChanged(nameof(IsSpeed2x));
                OnPropertyChanged(nameof(IsSpeed5x));
                OnPropertyChanged(nameof(IsSpeed10x));
            }
        }
    }
    public bool IsSpeed1x => SimulationSpeed == 1;
    public bool IsSpeed2x => SimulationSpeed == 2;
    public bool IsSpeed5x => SimulationSpeed == 5;
    public bool IsSpeed10x => SimulationSpeed == 10;

    private int _headlessEpisodeCount = 50;
    public int HeadlessEpisodeCount
    {
        get => _headlessEpisodeCount;
        set => SetProperty(ref _headlessEpisodeCount, Math.Clamp(value, 5, 2000));
    }

    private bool _enableEarlyStopping = false;
    public bool EnableEarlyStopping
    {
        get => _enableEarlyStopping;
        set => SetProperty(ref _enableEarlyStopping, value);
    }

    private double _targetSuccessRate = 80.0;
    public double TargetSuccessRate
    {
        get => _targetSuccessRate;
        set => SetProperty(ref _targetSuccessRate, Math.Clamp(value, 10.0, 100.0));
    }

    private float _oracleWeight = 0.85f;
    public float OracleWeight
    {
        get => _oracleWeight;
        set
        {
            if (SetProperty(ref _oracleWeight, Math.Clamp(value, 0f, 1f)))
            {
                _controller.Config.OracleWeight = _oracleWeight;
                OnPropertyChanged(nameof(OracleWeightPercent));
            }
        }
    }
    public int OracleWeightPercent => (int)(_oracleWeight * 100);

    private bool _annealExploration;
    public bool AnnealExploration
    {
        get => _annealExploration;
        set
        {
            if (SetProperty(ref _annealExploration, value))
                _controller.Config.AnnealExploration = value;
        }
    }

    public string BufferCountText => $"{_buffer.Count} / {_buffer.Capacity}";
    private CancellationTokenSource? _headlessCts;

    // Commands
    public ICommand SelectGameCommand { get; }
    public ICommand ToggleRunCommand { get; }
    public ICommand Train50Command { get; }
    public ICommand Train100Command { get; }
    public ICommand Evaluate20Command { get; }
    public ICommand ResetBrainCommand { get; }
    public ICommand SaveModelCommand { get; }
    public ICommand LoadModelCommand { get; }
    public ICommand SelectTrainingTabCommand { get; }
    public ICommand SetSpeedCommand { get; }
    public ICommand SetBatchPresetCommand { get; }
    public ICommand TrainBatchCommand { get; }
    public ICommand EvaluateBatchCommand { get; }
    public ICommand CancelHeadlessCommand { get; }
    public ICommand ClearBufferCommand { get; }
    public ICommand ResetMetricsCommand { get; }

    public MainViewModel()
    {
        _controller = new TrainingController(_adapter, _buffer, _evaluation);
        Games = new IGameEnvironment[] { _pong, _snake, _maze, _racer, _catch, _ecosystem, _dodge, _drone, _lander, _royale, _infiltrator };
        _currentGame = _pong;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(28) };
        _timer.Tick += OnTimerTick;

        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _telemetryTimer.Tick += (_, _) => UpdateSystemTelemetry();
        _telemetryTimer.Start();

        SelectGameCommand = new RelayCommand(p =>
        {
            if (p is string id) SwitchGame(id);
        });
        SelectModeCommand = new RelayCommand(p =>
        {
            if (p is string mode)
            {
                if (mode == "temporal" && !IsTemporalMode) SwitchGame("meteor");
                else if (mode == "classic" && IsTemporalMode) SwitchGame("pong");
            }
        });
        ToggleRunCommand = new RelayCommand(() => IsRunning = !IsRunning);
        Train50Command = new RelayCommand(async () => await RunHeadlessAsync(50, train: true), () => !IsBusyHeadless);
        Train100Command = new RelayCommand(async () => await RunHeadlessAsync(100, train: true), () => !IsBusyHeadless);
        Evaluate20Command = new RelayCommand(async () => await RunHeadlessAsync(20, train: false), () => !IsBusyHeadless);
        ResetBrainCommand = new RelayCommand(RebuildNetwork, () => !IsBusyHeadless);
        SaveModelCommand = new RelayCommand(SaveModel, () => !IsBusyHeadless);
        LoadModelCommand = new RelayCommand(LoadModel, () => !IsBusyHeadless);

        SelectTrainingTabCommand = new RelayCommand(p =>
        {
            if (p != null && int.TryParse(p.ToString(), out int tab))
                SelectedTrainingTab = tab;
        });
        SetSpeedCommand = new RelayCommand(p =>
        {
            if (p != null && int.TryParse(p.ToString(), out int spd))
                SimulationSpeed = spd;
        });
        SetBatchPresetCommand = new RelayCommand(p =>
        {
            if (p != null && int.TryParse(p.ToString(), out int cnt))
            {
                if (IsTemporalMode) TemporalTrainRounds = cnt;
                else HeadlessEpisodeCount = cnt;
            }
        });
        TrainBatchCommand = new RelayCommand(async () => await RunHeadlessAsync(IsTemporalMode ? TemporalTrainRounds : HeadlessEpisodeCount, train: true), () => !IsBusyHeadless);
        EvaluateBatchCommand = new RelayCommand(async () => await RunHeadlessAsync(IsTemporalMode ? 200 : Math.Min(HeadlessEpisodeCount, 50), train: false), () => !IsBusyHeadless);
        CancelHeadlessCommand = new RelayCommand(() => _headlessCts?.Cancel(), () => IsBusyHeadless);
        ClearBufferCommand = new RelayCommand(() =>
        {
            _buffer.Clear();
            OnPropertyChanged(nameof(BufferCountText));
            StatusText = "REPLAY BUFFER CLEARED (0 SAMPLES)";
        });
        ResetMetricsCommand = new RelayCommand(ResetMetrics, () => !IsBusyHeadless);

        SwitchGame("pong");
    }

    public void SetHumanPaddleInput(int direction)
    {
        _pong.HumanMoveDirection = direction;
    }

    public NetworkVisualSnapshot GetVisualSnapshot() => _adapter.GetVisualSnapshot();
    public IReadOnlyList<EpisodeMetric> GetEpisodeHistory() => _evaluation.History;
    public int LastSelectedAction => _lastSelectedAction;

    private void SwitchGame(string id)
    {
        IsRunning = false;
        CurrentGame = id switch
        {
            "snake" => _snake,
            "maze" => _maze,
            "racer" => _racer,
            "catch" => _catch,
            "ecosystem" => _ecosystem,
            "dodge" => _dodge,
            "drone" => _drone,
            "lander" => _lander,
            "royale" => _royale,
            "infiltrator" => _infiltrator,
            "pulse" => _pulse,
            "sonar" => _sonar,
            "gate" => _gate,
            "meteor" => _meteor,
            "tlander" => _tlander,
            _ => _pong
        };

        _timer.Interval = (_currentGame is PongEnvironment || _currentGame is RacerEnvironment || _currentGame is LanderEnvironment || _currentGame is DodgeEnvironment || _currentGame is CatchEnvironment || _currentGame is DroneEnvironment || _currentGame is BattleRoyaleEnvironment || _currentGame is PulseEnvironment || _currentGame is SonarEnvironment || _currentGame is NeuroGateEnvironment || _currentGame is NeuroMeteorEnvironment || _currentGame is TemporalLanderEnvironment)
            ? TimeSpan.FromMilliseconds(28)
            : ((_currentGame is EcosystemEnvironment || _currentGame is InfiltratorEnvironment)
                ? TimeSpan.FromMilliseconds(45)
                : TimeSpan.FromMilliseconds(75));

        OnPropertyChanged(nameof(IsPongSelected));
        OnPropertyChanged(nameof(IsSnakeSelected));
        OnPropertyChanged(nameof(IsMazeSelected));
        OnPropertyChanged(nameof(IsRacerSelected));
        OnPropertyChanged(nameof(IsCatchSelected));
        OnPropertyChanged(nameof(IsEcosystemSelected));
        OnPropertyChanged(nameof(IsDodgeSelected));
        OnPropertyChanged(nameof(IsDroneSelected));
        OnPropertyChanged(nameof(IsLanderSelected));
        OnPropertyChanged(nameof(IsRoyaleSelected));
        OnPropertyChanged(nameof(IsInfiltratorSelected));
        OnPropertyChanged(nameof(IsPulseSelected));
        OnPropertyChanged(nameof(IsSonarSelected));
        OnPropertyChanged(nameof(IsGateSelected));
        OnPropertyChanged(nameof(IsMeteorSelected));
        OnPropertyChanged(nameof(IsTemporalLanderSelected));
        OnPropertyChanged(nameof(IsTemporalMode));
        OnPropertyChanged(nameof(IsClassicMode));
        OnPropertyChanged(nameof(TemporalShuffleTimes));
        OnPropertyChanged(nameof(TemporalIncludeSilence));
        OnPropertyChanged(nameof(TemporalParamsSummary));

        RebuildNetwork();
    }

    private int[] ParseHiddenLayers()
    {
        var list = new List<int>();
        if (!string.IsNullOrWhiteSpace(HiddenLayersText))
        {
            foreach (string part in HiddenLayersText.Split(',', ';', ' '))
            {
                if (int.TryParse(part.Trim(), out int size) && size > 0)
                    list.Add(Math.Clamp(size, 1, 512));
            }
        }
        return list.ToArray();
    }

    private void RebuildNetwork()
    {
        var cfg = new CognitiveConfig
        {
            BaseThreshold = BaseThreshold,
            MembraneDecay = MembraneDecay,
            LateralInhibitionFactor = 0.05f,
            ThresholdAdaptationRate = 0.02f,
            TimeWindow = 1.0f,
            ExecutionMode = StrictSpikingMode ? NeuromorphicExecutionMode.StrictSpiking : NeuromorphicExecutionMode.Hybrid,
            EncodingMode = TimeToFirstSpikeMode.GlobalScale,
            GlobalEncodingScale = 1.0f
        };

        var hidden = ParseHiddenLayers();
        _adapter.Initialize(_currentGame.InputDim, hidden, _currentGame.OutputDim, cfg, seed: 103, packageKind: _currentGame.PackageKind);
        _buffer.Clear();
        _evaluation.Clear();
        _currentGame.Reset();
        if (_currentGame is PongEnvironment p) p.ResetMatchScores();
        if (_currentGame is InfiltratorEnvironment inf) inf.ResetStats();
        if (_currentGame is PulseEnvironment pe) pe.ResetBrain(103);
        if (_currentGame is SonarEnvironment se) se.ResetBrain(207);
        if (_currentGame is NeuroGateEnvironment ge) ge.ResetBrain(103);
        if (_currentGame is NeuroMeteorEnvironment me) me.ResetBrain(103);
        if (_currentGame is TemporalLanderEnvironment tl) tl.ResetBrain(103);
        _controller.ResetEpisodeAccumulators();
        _controller.ResetBestCheckpoint();
        _lastSelectedAction = -1;

        RefreshKpis(0, 0);
        StatusText = "ENGINE READY";
        VisualsUpdated?.Invoke();
    }

    private void ResetMetrics()
    {
        _evaluation.Clear();
        _controller.ResetEpisodeAccumulators();
        _controller.ResetBestCheckpoint();
        if (_currentGame is PongEnvironment p) p.ResetMatchScores();
        if (_currentGame is InfiltratorEnvironment inf) inf.ResetStats();
        if (_currentGame is NeuroMeteorEnvironment met) met.ResetStats();
        if (_currentGame is TemporalLanderEnvironment tl) tl.ResetStats();
        _currentGame.Reset();
        RefreshKpis(0, 0);
        StatusText = "METRICS RESET (WEIGHTS PRESERVED)";
        VisualsUpdated?.Invoke();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (IsBusyHeadless) return;

        int steps = Math.Clamp(SimulationSpeed, 1, 10);
        double lastLat = 0;
        long lastSpikes = 0;

        if (_currentGame is PulseEnvironment or SonarEnvironment or NeuroGateEnvironment or NeuroMeteorEnvironment or TemporalLanderEnvironment)
        {
            for (int i = 0; i < steps; i++)
            {
                StepOutcome outcome;
                double latMs;
                long spikes;
                int selAction;
                float loss;
                if (_currentGame is PulseEnvironment pe)
                {
                    outcome = pe.AdvanceFrame(IsTrainingLive);
                    latMs = pe.LastLatencyMs;
                    spikes = pe.LastHiddenEvents;
                    selAction = pe.LastResult?.PredictedK3 ?? -1;
                    loss = pe.LastLoss;
                }
                else if (_currentGame is SonarEnvironment se)
                {
                    outcome = se.AdvanceFrame(IsTrainingLive);
                    latMs = se.LastLatencyMs;
                    spikes = se.LastHiddenEvents;
                    selAction = se.LastResult?.PredictedK3 ?? -1;
                    loss = se.LastLoss;
                }
                else if (_currentGame is NeuroGateEnvironment ge)
                {
                    outcome = ge.AdvanceFrame(IsTrainingLive);
                    latMs = ge.LastLatencyMs;
                    spikes = ge.LastHiddenEvents;
                    selAction = ge.LastResult?.PredictedK3 ?? -1;
                    loss = ge.LastLoss;
                }
                else if (_currentGame is NeuroMeteorEnvironment me)
                {
                    outcome = me.AdvanceFrame(IsTrainingLive);
                    latMs = me.LastLatencyMs;
                    spikes = me.LastHiddenEvents;
                    selAction = me.LastResult?.PredictedK3 ?? -1;
                    loss = me.LastLoss;
                }
                else
                {
                    var tl = (TemporalLanderEnvironment)_currentGame;
                    outcome = tl.AdvanceFrame(IsTrainingLive);
                    latMs = tl.LastLatencyMs;
                    spikes = tl.LastHiddenEvents;
                    selAction = tl.LastResult?.PredictedK3 ?? -1;
                    loss = tl.LastLoss;
                }
                _lastSelectedAction = selAction;
                lastLat = latMs;
                lastSpikes = spikes;
                if (outcome.EpisodeEnded)
                {
                    _evaluation.RecordEpisode(new EpisodeMetric(
                        _evaluation.TotalEpisodes + 1,
                        outcome.Score,
                        outcome.Reward,
                        outcome.IsSuccess ? 1.0 : 0.0,
                        loss,
                        latMs,
                        spikes,
                        outcome.IsSuccess));
                    _currentGame.Reset();
                    break;
                }
            }
            RefreshKpis(lastLat, lastSpikes);
            VisualsUpdated?.Invoke();
            return;
        }

        for (int i = 0; i < steps; i++)
        {
            var (pred, outcome, _) = _controller.StepOnce(_currentGame, IsTrainingLive);
            _lastSelectedAction = pred.SelectedAction;
            lastLat = pred.LatencyMs;
            lastSpikes = pred.Metrics.LifFiredCount;

            if (_controller.Config.AnnealExploration)
            {
                _explorationRate = _controller.Config.ExplorationRate;
                OnPropertyChanged(nameof(ExplorationRate));
            }
            if (_controller.Config.DecayLearningRate && Math.Abs(_learningRate - _controller.Config.LearningRate) > 1e-6f)
            {
                _learningRate = _controller.Config.LearningRate;
                OnPropertyChanged(nameof(LearningRate));
            }

            // Update race details immediately when a lap is completed
            if (_currentGame is RacerEnvironment r && r.LapJustCompleted)
            {
                StatusText = r.LastLapSummary;
                RefreshKpis(lastLat, lastSpikes);
            }

            // If an episode ended, break out immediately so the UI can render the completion/defeat state
            if (outcome.EpisodeEnded)
                break;
        }

        RefreshKpis(lastLat, lastSpikes);
        VisualsUpdated?.Invoke();
    }

    private async Task RunHeadlessAsync(int episodes, bool train)
    {
        bool wasRunning = IsRunning;
        IsRunning = false;
        IsBusyHeadless = true;
        _headlessCts?.Dispose();
        _headlessCts = new CancellationTokenSource();
        StatusText = train ? $"TRAINING {episodes} EPISODES..." : $"EVALUATING {episodes} EPISODES...";

        var progress = new Progress<int>(done =>
        {
            EpisodesText = _evaluation.TotalEpisodes.ToString();
            SuccessRateText = $"{_evaluation.RollingSuccessRate:F1}%";
            CumulativeSuccessRateText = $"{_evaluation.CumulativeSuccessRate:F1}%";
            TrainingLossText = $"{_evaluation.RollingLoss:F4}";
            StatusText = train ? $"TRAINING ({done}/{episodes})..." : $"EVALUATING ({done}/{episodes})...";
            OnPropertyChanged(nameof(BufferCountText));
            if (_controller.Config.AnnealExploration)
            {
                _explorationRate = _controller.Config.ExplorationRate;
                OnPropertyChanged(nameof(ExplorationRate));
            }
            if (_controller.Config.DecayLearningRate && Math.Abs(_learningRate - _controller.Config.LearningRate) > 1e-6f)
            {
                _learningRate = _controller.Config.LearningRate;
                OnPropertyChanged(nameof(LearningRate));
            }
            VisualsUpdated?.Invoke();
        });

        double? stopTarget = (train && EnableEarlyStopping) ? TargetSuccessRate : null;

        try
        {
            if (_currentGame is PulseEnvironment or SonarEnvironment or NeuroGateEnvironment or NeuroMeteorEnvironment or TemporalLanderEnvironment)
            {
                int chunks = train ? Math.Clamp(episodes / 100, 1, 10) : 1;
                int perChunk = Math.Max(1, episodes / chunks);
                for (int c = 1; c <= chunks; c++)
                {
                    _headlessCts.Token.ThrowIfCancellationRequested();
                    int r = (c == chunks) ? (episodes - perChunk * (chunks - 1)) : perChunk;
                    double k3 = 0, k1 = 0, sh = 0;
                    float loss = 0;
                    double latMs = 0;
                    long spikes = 0;
                    int trained = 0;

                    await Task.Run(() =>
                    {
                        switch (_currentGame)
                        {
                            case PulseEnvironment pe:
                                pe.TrainBatchAndEval(r, train);
                                k3 = pe.LastEvalK3; k1 = pe.LastEvalK1; sh = pe.LastEvalShuffle;
                                loss = pe.LastLoss; latMs = pe.LastLatencyMs; spikes = pe.LastHiddenEvents; trained = pe.Core.RoundsTrained;
                                break;
                            case SonarEnvironment se:
                                se.TrainBatchAndEval(r, train);
                                k3 = se.LastEvalK3; k1 = se.LastEvalK1; sh = se.LastEvalShuffle;
                                loss = se.LastLoss; latMs = se.LastLatencyMs; spikes = se.LastHiddenEvents; trained = se.Core.RoundsTrained;
                                break;
                            case NeuroGateEnvironment ge:
                                ge.TrainBatchAndEval(r, train, TemporalLearningRate);
                                k3 = ge.LastEvalK3; k1 = ge.LastEvalK1; sh = ge.LastEvalShuffle;
                                loss = ge.LastLoss; latMs = ge.LastLatencyMs; spikes = ge.LastHiddenEvents; trained = ge.Core.RoundsTrained;
                                break;
                            case NeuroMeteorEnvironment me:
                                me.TrainBatchAndEval(r, train, TemporalLearningRate);
                                k3 = me.LastEvalK3; k1 = me.LastEvalK1; sh = me.LastEvalShuffle;
                                loss = me.LastLoss; latMs = me.LastLatencyMs; spikes = me.LastHiddenEvents; trained = me.Core.RoundsTrained;
                                break;
                            case TemporalLanderEnvironment tl:
                                tl.TrainBatchAndEval(r, train, TemporalLearningRate);
                                k3 = tl.LastEvalK3; k1 = tl.LastEvalK1; sh = tl.LastEvalShuffle;
                                loss = tl.LastLoss; latMs = tl.LastLatencyMs; spikes = tl.LastHiddenEvents; trained = tl.Core.RoundsTrained;
                                break;
                        }
                    }, _headlessCts.Token);

                    _evaluation.RecordEpisode(new EpisodeMetric(
                        _evaluation.TotalEpisodes + 1, k3 * 100.0, k3, k3, loss, latMs, spikes, k3 >= 0.60));
                    StatusText = train ? $"TRAINED {trained:N0}: {k3 * 100:F1}%" : $"EVAL: {k3 * 100:F1}%";
                    RefreshKpis(latMs, spikes);
                    VisualsUpdated?.Invoke();
                }
            }
            else
            {
                await _controller.RunHeadlessEpisodesAsync(_currentGame, episodes, train, progress, stopTarget, _headlessCts.Token);
                StatusText = train ? "TRAINING COMPLETE" : "EVALUATION COMPLETE";
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "TRAINING ABORTED BY USER";
        }
        catch (Exception ex)
        {
            StatusText = $"ERROR: {ex.Message}";
        }
        finally
        {
            IsBusyHeadless = false;
            RefreshKpis(_evaluation.RollingLatencyMs, 0);
            OnPropertyChanged(nameof(BufferCountText));
            VisualsUpdated?.Invoke();
            if (wasRunning) IsRunning = true;
        }
    }

    private void RefreshKpis(double latencyMs, long lifSpikes)
    {
        EpisodesText = _currentGame switch
        {
            PulseEnvironment pe => pe.Core.RoundsTrained.ToString("N0"),
            SonarEnvironment se => se.Core.RoundsTrained.ToString("N0"),
            NeuroGateEnvironment ge => ge.Core.RoundsTrained.ToString("N0"),
            NeuroMeteorEnvironment me => me.Core.RoundsTrained.ToString("N0"),
            TemporalLanderEnvironment tl => tl.Core.RoundsTrained.ToString("N0"),
            _ => _evaluation.TotalEpisodes.ToString()
        };
        SuccessRateText = $"{_evaluation.RollingSuccessRate:F1}%";
        CumulativeSuccessRateText = $"{_evaluation.CumulativeSuccessRate:F1}%";
        TrainingLossText = $"{(_evaluation.TotalEpisodes > 0 ? _evaluation.RollingLoss : _controller.LastLoss):F4}";
        LatencyText = $"{latencyMs:F2} ms";
        LifSpikesText = lifSpikes.ToString();

        ScoreSummaryText = _currentGame switch
        {
            PongEnvironment p => $"Hits: {p.AiHits} (Rally: {p.RallyHits})  |  Misses: {p.AiMisses}  |  Score: {p.CurrentScore:F0}",
            SnakeEnvironment s => $"Food: {s.FoodEaten}  |  Best: {s.HighScore}",
            MazeEnvironment m => $"Split: {m.CurrentSplit}  |  Steps: {m.StepCount}/{MazeEnvironment.MaxSteps}  |  Gems: {m.GemsCollected}/{m.TotalGems}",
            RacerEnvironment r => $"Laps: {r.LapsCompleted} (Best: {r.BestLaps})  |  Progress: {r.TrackProgress * 100:F0}%  |  Last: {(r.LastLapSteps > 0 ? $"{r.LastLapSteps}s" : "--")}  |  Best: {(r.BestLapSteps > 0 ? $"{r.BestLapSteps}s" : "--")}",
            CatchEnvironment ct => $"Caught: {ct.OrbsCaught} (Best: {ct.BestOrbs})  |  Lives: {ct.Lives}  |  {ct.LastOutcomeSummary}",
            EcosystemEnvironment eco => $"Gen: {eco.Generation}  |  Offspring: {eco.OffspringCount}  |  Best: {eco.BestSurvivalSteps}",
            DodgeEnvironment dg => $"Orbs: {dg.OrbsCollected} (Best: {dg.BestOrbs})  |  Waves: {dg.WavesCleared}  |  {dg.LastOutcomeSummary}",
            DroneEnvironment dr => $"Gates: {dr.GatesCleared} (Best: {dr.BestGates})  |  Step: {dr.StepCount}  |  {dr.LastOutcomeSummary}",
            LanderEnvironment ld => $"Landings: {ld.LandingsCount}/{ld.AttemptsCount}  |  Score: {ld.CurrentScore:F0}  |  Fuel: {ld.Fuel * 100:F0}%  |  {ld.LastOutcomeSummary}",
            BattleRoyaleEnvironment br => $"Match #{br.MatchNumber}  |  Alive: {br.AliveCount}/{br.ActiveBotCount}  |  Winner: {br.LastWinner}",
            InfiltratorEnvironment inf => $"Mission #{inf.MissionNumber}  |  Win: {inf.MissionsCleared}/{inf.TotalCompletedMissions} ({(inf.TotalCompletedMissions > 0 ? (inf.MissionsCleared * 100.0 / inf.TotalCompletedMissions) : 0):F1}%)  |  {inf.LastDefeatReason}",
            PulseEnvironment pe => $"Trained: {pe.Core.RoundsTrained:N0}  |  K=3: {(pe.LastEvalK3 > 0 ? pe.LastEvalK3 : pe.Core.RollingAccuracyK3) * 100:F1}%  |  K=1: {(pe.LastEvalK1 > 0 ? pe.LastEvalK1 : pe.Core.RollingAccuracyK1) * 100:F1}%  |  Shuffle: {(pe.LastEvalShuffle > 0 ? $"{pe.LastEvalShuffle * 100:F1}%" : "—")}  |  Silence: {pe.Core.LastSilenceSynOps} SynOps",
            SonarEnvironment se => $"Trained: {se.Core.RoundsTrained:N0}  |  K=3: {(se.LastEvalK3 > 0 ? se.LastEvalK3 : se.Core.RollingAccuracyK3) * 100:F1}%  |  K=1: {(se.LastEvalK1 > 0 ? se.LastEvalK1 : se.Core.RollingAccuracyK1) * 100:F1}%  |  Shuffle: {(se.LastEvalShuffle > 0 ? $"{se.LastEvalShuffle * 100:F1}%" : "—")}  |  Silence: {se.Core.LastSilenceSynOps} SynOps",
            NeuroGateEnvironment ge => $"Trained: {ge.Core.RoundsTrained:N0}  |  K=3: {(ge.LastEvalK3 > 0 ? ge.LastEvalK3 : ge.Core.RollingAccuracyK3) * 100:F1}%  |  K=1: {(ge.LastEvalK1 > 0 ? ge.LastEvalK1 : ge.Core.RollingAccuracyK1) * 100:F1}%  |  Shuffle: {(ge.LastEvalShuffle > 0 ? $"{ge.LastEvalShuffle * 100:F1}%" : "—")}  |  Silence: {ge.Core.LastSilenceSynOps} SynOps",
            NeuroMeteorEnvironment me => $"Trained: {me.Core.RoundsTrained:N0}  |  K=3: {(me.LastEvalK3 > 0 ? me.LastEvalK3 : me.Core.RollingAccuracyK3) * 100:F1}%  |  K=1: {(me.LastEvalK1 > 0 ? me.LastEvalK1 : me.Core.RollingAccuracyK1) * 100:F1}%  |  Shuffle: {(me.LastEvalShuffle > 0 ? $"{me.LastEvalShuffle * 100:F1}%" : "—")}  |  Silence: {me.Core.LastSilenceSynOps} SynOps",
            TemporalLanderEnvironment tl => $"Trained: {tl.Core.RoundsTrained:N0}  |  K=3: {(tl.LastEvalK3 > 0 ? tl.LastEvalK3 : tl.Core.RollingAccuracyK3) * 100:F1}%  |  K=1: {(tl.LastEvalK1 > 0 ? tl.LastEvalK1 : tl.Core.RollingAccuracyK1) * 100:F1}%  |  Shuffle: {(tl.LastEvalShuffle > 0 ? $"{tl.LastEvalShuffle * 100:F1}%" : "—")}  |  Silence: {tl.Core.LastSilenceSynOps} SynOps",
            _ => ""
        };

        TopologySummaryText = _adapter.TopologySummary;
        var metrics = _adapter.LastMetrics;
        double inferPerSec = _adapter.LastPredictMs > 0.0001 ? 1000.0 / _adapter.LastPredictMs : 0;
        NeuralDetailsText = $"Predict: {_adapter.LastPredictMs:F3}ms ({inferPerSec:F0}/s) | Train: {_adapter.LastTrainMs:F2}ms | Synapses: {_adapter.TotalSynapses} | SynOps: {metrics.SynapticOpsCount} | Steps: {_adapter.TrainingSteps}";

        var hist = _evaluation.History;
        if (hist.Count == 0)
        {
            LearningSummaryText = "No episodes yet — press Run Live or Train";
        }
        else
        {
            int earlyCount = Math.Min(5, hist.Count);
            double earlyRate = 0;
            for (int i = 0; i < earlyCount; i++) earlyRate += hist[i].IsSuccess ? 100.0 : 0.0;
            earlyRate /= earlyCount;

            int recentCount = Math.Min(10, hist.Count);
            double recentRate = 0;
            for (int i = hist.Count - recentCount; i < hist.Count; i++) recentRate += hist[i].IsSuccess ? 100.0 : 0.0;
            recentRate /= recentCount;

            LearningSummaryText = $"Start: {earlyRate:F0}%  →  Recent: {recentRate:F0}%   |   Loss: {hist[^1].AverageLoss:F4}";
        }
    }

    private void UpdateSystemTelemetry()
    {
        _currentProcess.Refresh();
        var now = DateTime.UtcNow;
        var appCpu = _currentProcess.TotalProcessorTime;
        double elapsedMs = (now - _prevSampleUtc).TotalMilliseconds;
        double engineMs = _adapter.ConsumeEngineTimeMs();

        if (elapsedMs > 50)
        {
            double engineCpuPct = Math.Clamp(engineMs / elapsedMs * 100.0, 0.0, 100.0);
            CpuUsageText = $"{engineCpuPct:F1}%";

            double appCpuMs = (appCpu - _prevAppCpuTime).TotalMilliseconds;
            double appCpuPct = Math.Clamp(appCpuMs / (Environment.ProcessorCount * elapsedMs) * 100.0, 0.0, 100.0);
            AppCpuText = $"{appCpuPct:F1}%";

            _prevAppCpuTime = appCpu;
            _prevSampleUtc = now;
        }

        RamUsageText = _adapter.NetworkMemoryKb >= 1024.0
            ? $"{_adapter.NetworkMemoryKb / 1024.0:F2} MB"
            : $"{_adapter.NetworkMemoryKb:F1} KB";
        AppRamText = $"{_currentProcess.WorkingSet64 / (1024.0 * 1024.0):F0} MB";
    }

    private void SaveModel()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save 103KNN Network Checkpoint",
            Filter = "103KNN Model (*.json)|*.json",
            FileName = $"103knn_{_currentGame.Id}_checkpoint.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                _adapter.SaveModel(dlg.FileName);
                StatusText = $"SAVED: {System.IO.Path.GetFileName(dlg.FileName)}";
            }
            catch (Exception ex)
            {
                StatusText = $"SAVE ERROR: {ex.Message}";
            }
        }
    }

    private void LoadModel()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Load 103KNN Network Checkpoint",
            Filter = "103KNN Model (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                _adapter.LoadModel(dlg.FileName, _currentGame.InputDim, _currentGame.OutputDim);
                var topo = _adapter.Topology;
                if (topo.Count > 2)
                {
                    var hidden = new int[topo.Count - 2];
                    for (int i = 0; i < hidden.Length; i++)
                        hidden[i] = topo[i + 1];
                    HiddenLayersText = string.Join(", ", hidden);
                }
                else
                {
                    HiddenLayersText = string.Empty;
                }
                StatusText = $"LOADED: {System.IO.Path.GetFileName(dlg.FileName)}";
                RefreshKpis(_evaluation.RollingLatencyMs, 0);
                VisualsUpdated?.Invoke();
            }
            catch (Exception ex)
            {
                StatusText = $"LOAD ERROR: {ex.Message}";
            }
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _telemetryTimer.Stop();
        _headlessCts?.Cancel();
        _headlessCts?.Dispose();
        _adapter.Dispose();
        _royale.Dispose();
    }
}
