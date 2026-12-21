[Español](README.es.md) | **English**

# 103KNN NeuroLab

![.NET](https://img.shields.io/badge/.NET-10.0%20Windows-purple)
![WPF](https://img.shields.io/badge/UI-WPF%20Desktop-0E7490)
![Engine](https://img.shields.io/badge/103KNN.Neuromorphic-1.0.1--alpha.10-22D3EE)
![Build](https://github.com/sharkcode1001/NeuroLab/actions/workflows/build.yml/badge.svg)
![License](https://img.shields.io/badge/license-GPLv3%20%2F%20Commercial-blue)

**An interactive .NET 10 WPF laboratory of 11 real-time experimental game & simulation environments powered by the pure C# [`103KNN.Neuromorphic`](https://github.com/sharkcode1001/103KNN) Spiking Neural Network (SNN) engine.**

`NeuroLab` is designed as a public experimental showcase for `103KNN.Neuromorphic`: you can watch spiking neural networks learn live in 2D arenas, run fast headless batch training/evaluation, inspect real-time LIF spikes and synaptic weights, tweak arbitrary network topologies and neuromorphic hyperparameters, and save/load trained `.json` or compact `.103k` binary checkpoints.

---

> ⚠️ **EXPERIMENTAL LABORATORY (`103KNN.Neuromorphic 1.0.1-alpha.10`) — SUBJECT TO CHANGE**
>
> This repository is an experimental testbed for the `103KNN.Neuromorphic` pre-release engine across 11 interactive environments. **Most game environments, sensors, reward shaping, physics, and scoring rules are under active iteration and subject to change** as experiments evolve.
>
> - All inference and training run 100% natively on CPU in pure C# with zero Python or `libtorch` dependencies.
> - Saved `.json` checkpoints and benchmark metrics from earlier commits may require retraining if an environment's input/output dimensions or mechanics change.

---

## Live Demo (NeuroPong: Before vs. After Training)

| Untrained Baseline (`ε = 0.10`) | After Training (`103knn_pong_checkpoint.json`) |
|---|---|
| ![NeuroPong Untrained](docs/media/pong-untrained.gif) | ![NeuroPong Trained](docs/media/pong-trained.gif) |

## Interactive SHD Spoken-Digit Showcase (`🎙 SHD Demo`)

> **"At iso-parameters, 103KNN outperforms the multi-tau kernel MLP on SHD: +2 pp on validation and +10 pp with new speakers, nearly free silence; dense-burst latency is still higher."**

Open it from the top toolbar (**`🎙 SHD Demo`** button) to inspect a 700-channel spoken-digit event cascade side by side (`103KNN Base CE+Adam H=188`, `135,568` params vs `Rival MLP 2100→64→20`, `135,764` params), `TryDecideEarly` margin exit, **`Shuffle Times`** honesty control, live silence benchmark, and an **`🌐 EN / ES`** language toggle.

*Disclosure: `shd_test` was previously seen in the failed 2b run; the official test run was a single frozen evaluation at fixed epoch 12 with no post-test tuning. Val uses same speakers as train.*

| Split (5 seeds, fixed ep 12) | Rival MLP (`135,764` params) | 103KNN `H=188` (`135,568` params) | Paired Δ | Wins |
|---|---:|---:|---:|---:|
| **Val** *(same speakers)* | `62.43 ± 2.19%` | **`64.38 ± 1.86%`** | `+1.95 ± 3.81 pp` | `4/5` |
| **Official Test** *(new speakers)* | `52.16 ± 0.80%` | **`62.15 ± 2.24%`** | **`+9.99 ± 2.93 pp`** | **`5/5`** |

Controls on Official Test: timestamp shuffle **`7.36%`** (`−54.79 pp`), silence **`0.0542 µs`** (`0` hidden ops), dense-burst **`p50 = 1,327.1 µs`** (higher than a static dense MLP pass). Reproducible harness: [`103KNN/benchmarks/ShdBenchmark`](https://github.com/sharkcode1001/103KNN/tree/master/benchmarks/ShdBenchmark).

---

## Key Features

- **11 Real-Time Experimental Environments (`NeuroLab/Games/`):**
  Covering classic control, spatial navigation, autonomous racing, stealth, tower defense, territory strategy, open-ended survival, evolutionary ecosystems, and a 30-agent battle royale.
- **Live Spiking Topology & Learning Analytics:**
  - **Live 103KNN Spiking Topology** (`NeuralNetworkVisualizer`): real-time visualization of input/hidden/output layers, synaptic weight polarity/strength, and active firing behavior.
  - **Learning Progress Chart** (`LearningChartControl`): tracks per-episode success rate and training loss over time.
  - **Real-Time Telemetry Bar**: monitors Episodes, Rolling (20-ep) & Global Success Rate, Training Loss, LIF Spikes, Inference Latency (`ms`), 103KNN Engine CPU/Memory, and App CPU/RAM.
- **Interactive Training Center:**
  - **Live Mode**: run simulations at `1x`, `2x`, `5x`, or `10x` speed with optional live STDP + experience replay training.
  - **Headless Batch Training & Evaluation**: run `+25`, `+50`, `+100`, `+250`, or custom episode counts asynchronously with optional early stopping (`Stop if Win ≥ target%`).
  - **SNN Regime Controls**: toggle **Live Training (STDP + Replay)**, **Oracle-Guided (Teacher)** bootstrapping with adjustable teacher weight, **Annealing ε** exploration decay, and **Strict Spiking SNN** mode.
  - **Custom Topology & Hyperparameters**: edit Hidden Layers (e.g. `32, 16` or `64, 32, 16`), Learning Rate, STDP Rate, Batch Size, Threshold ($V_{\text{th}}$), Membrane Decay ($\lambda$), and Exploration ($\varepsilon$), then click **Apply & Rebuild**.
  - **Model Persistence**: save and load trained 103KNN network checkpoints (`.json` and compact binary `.103k`).

---

## The 11 Experimental Environments

> *Note: Most environments below are active experimental sandboxes — their sensors, action spaces, reward shaping, and game mechanics are subject to ongoing tuning and breaking changes.*

| # | Experiment | Inputs | Actions | Package | Experimental Focus |
|---|---|---:|---:|---|---|
| 1 | **NeuroPong** | 6 | 3 | `Core` | Ball trajectory anticipation, rally control, optional human vs. AI (`W`/`S` or `↑`/`↓`) |
| 2 | **NeuroSnake** | 6 | 3 | `Tasks` | Food seeking, self/wall collision avoidance, spatial reward shaping |
| 3 | **NeuroMaze** | 6 | 3 | `Core` | Procedural cyber-labyrinth with `Training`, `Validation`, and `Unseen` splits for generalization testing |
| 4 | **NeuroRacer** | 6 | 4 | `Tasks` | Autonomous racing with ray sensors, turbos, oil slicks, rivals, and `Circuit` / `Technical` / `Oval` / `Random` tracks |
| 5 | **NeuroCatch** | 6 | 3 | `Core` | Sky-catch arcade: collect falling energy orbs and bonus stars while dodging plasma bombs |
| 6 | **NeuroEcosystem** | 8 | 4 | `Core` | Evolutionary ecosystem: foraging, predators, energy management, and reproduction |
| 7 | **NeuroDodge** | 8 | 5 | `Core (Event + Mini-Batch)` | Real-time projectile evasion using `NeuromorphicEventNetwork` + native `BeginMiniBatch` CE+Adam (`1.0.1-alpha.10`) |
| 8 | **NeuroDrone** | 6 | 3 | `103KNN.Temporal (K=3)` | Autonomous cyber-drone flight using opt-in `TemporalMultiTauNetwork` (`K=3` log-spaced compartments, `1.0.1-alpha.10`) |
| 9 | **NeuroLander** | 6 | 4 | `Core` | Autonomous 2D lunar rocket landing: pad alignment, descent braking, and soft touchdown |
| 10 | **NeuroRoyale (30)** | 9 | 5 | `Core` | 30 independent `103KNN` robot brains (or 1 vs 29 rivals) competing in a shrinking storm zone with loot & threat sensing |
| 11 | **NeuroInfiltrator** | 9 | 5 | `Core` | Stealth infiltration past configurable guards and security cameras using pillars as cover |

---

## Pre-Trained Checkpoints & Observed Results

Ready-to-load checkpoints are included in `checkpoints/` so you can select an environment in the UI, click **📂 Load Model**, and immediately observe trained `103KNN` behavior without waiting for training.

Observed headless evaluation results (20–25 episodes with exploration $\varepsilon = 0$, topology `32, 16`, `LR = 0.008`, `STDP = 0.002`, Oracle-Guided bootstrapping):

| Environment | Checkpoint | Topology | Untrained Baseline | After Training | Avg Inference Latency |
|---|---|---|---:|---:|---:|
| **NeuroPong** | `checkpoints/103knn_pong_checkpoint.json` | `6 → 32 → 16 → 3` | 20.0% win (Score 2.0) | **100.0% win (Score 65.0)** *(80 ep)* | **0.020 ms** |
| **NeuroMaze** *(Unseen)* | `checkpoints/103knn_maze_checkpoint.json` | `6 → 32 → 16 → 3` | 0.0% win (Score 0.0) | **4.0% win (Score 2.0)** *(80 ep)* | **0.011 ms** |
| **NeuroRacer** | `checkpoints/103knn_racer_checkpoint.json` | `6 → 32 → 16 → 4` | Score 15.9 | **Score 25.8** *(60 ep)* | **0.011 ms** |

---

## Architecture & Project Structure

```text
NeuroLab/
├── NeuroLab.slnx                        # .NET 10 solution file
├── nuget.config                         # NuGet configuration (nuget.org)
├── LICENSE                              # Dual-license notice (GPLv3 / Commercial)
├── checkpoints/                         # Pre-trained 103KNN .json checkpoints
├── docs/media/                          # README demo GIFs
├── NeuroLab.Tests/                      # xUnit smoke tests for all 11 environments & persistence
└── NeuroLab/
    ├── NeuroLab.csproj                  # WPF app targeting net10.0-windows
    ├── MainWindow.xaml(.cs)             # 3-column studio UI & keyboard input
    ├── Games/                           # IGameEnvironment + 11 simulation environments
    ├── Integration/
    │   └── Engine103KnnAdapter.cs       # Isolates 103KNN.Neuromorphic inference, training & persistence
    ├── Learning/
    │   ├── TrainingController.cs        # Live step & headless batch orchestration
    │   ├── ExperienceBuffer.cs          # Circular replay buffer
    │   ├── EvaluationService.cs         # Rolling/cumulative win rate, loss & latency metrics
    │   └── RewardSystem.cs              # Reward shaping & TD-like target computation
    ├── ViewModels/
    │   └── MainViewModel.cs             # MVVM state, commands, telemetry & hyperparameter bindings
    └── Views/Controls/
        ├── GameArenaCanvas.cs           # Custom high-FPS 2D renderer for all 11 environments
        ├── NeuralNetworkVisualizer.cs   # Live spiking topology & weight visualizer
        └── LearningChartControl.cs      # Episode win-rate & loss chart
```

---

## Prerequisites & Quick Start

### Prerequisites
- **OS:** Windows 10 / 11 (WPF desktop application)
- **SDK:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`net10.0-windows`)

### Build & Run

```powershell
git clone https://github.com/sharkcode1001/NeuroLab.git
cd NeuroLab
dotnet restore
dotnet build -c Release
dotnet test -c Release --no-build
dotnet run --project NeuroLab/NeuroLab.csproj -c Release
```

`103KNN.Neuromorphic` (`1.0.1-alpha.10`) is restored automatically from [NuGet.org](https://www.nuget.org/packages/103KNN.Neuromorphic/1.0.1-alpha.10).

---

## Related Repository

- **[103KNN](https://github.com/sharkcode1001/103KNN)** — The core pure-C# neuromorphic engine (`103KNN.Neuromorphic.Core`, `Tasks`, `Recurrent`, `Convolutional`, `Reservoir`), multi-architecture WPF studio, benchmarks, and scientific papers.

---

## Development Note

AI coding assistants were used to accelerate implementation and refactoring; the architecture design, experimental methodology, and verification through reproducible tests and benchmarks remain the responsibility of the author.

---

## Licensing

`103KNN NeuroLab` is dual-licensed under the **GNU General Public License v3.0 (GPLv3)** for open-source and academic use, and a **Private Commercial License** for proprietary or closed-source use. See [LICENSE](LICENSE) for full details.
