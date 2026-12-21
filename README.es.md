**Español** | [English](README.md)

# 103KNN NeuroLab

![.NET](https://img.shields.io/badge/.NET-10.0%20Windows-purple)
![WPF](https://img.shields.io/badge/UI-WPF%20Desktop-0E7490)
![Engine](https://img.shields.io/badge/103KNN.Neuromorphic-1.0.1--alpha.10-22D3EE)
![Build](https://github.com/sharkcode1001/NeuroLab/actions/workflows/build.yml/badge.svg)
![License](https://img.shields.io/badge/license-GPLv3%20%2F%20Commercial-blue)

**Un laboratorio interactivo WPF en .NET 10 con 11 entornos experimentales en tiempo real y el escaparate SHD de audio, impulsados por el motor SNN en C# puro [`103KNN.Neuromorphic`](https://github.com/sharkcode1001/103KNN).**

> ⚠️ **LABORATORIO EXPERIMENTAL (`103KNN.Neuromorphic 1.0.1-alpha.10`) — SUJETO A CAMBIOS**  
> Todo el entrenamiento e inferencia corren 100% en CPU con C# puro, sin dependencias de Python ni `libtorch`.

## Escaparate interactivo de dígitos hablados SHD (`🎙 SHD Demo`)

> **"A iso-parámetros, 103KNN supera al MLP de kernels multi-tau en SHD: +2 pp en validación y +10 pp con hablantes nuevos, silencio casi gratis; latencia en ráfaga densa aún mayor."**

Ábrelo desde la barra superior (botón **`🎙 SHD Demo`**) para ver una cascada de eventos en 700 canales lado a lado (`103KNN Base CE+Adam H=188`, `135.568` params vs `Rival MLP 2100→64→20`, `135.764` params), salida temprana (`TryDecideEarly`), botón honesto **`Shuffle Times`**, prueba real de silencio y selector bilingüe **`🌐 EN / ES`**.

*Divulgación: `shd_test` fue visto previamente en la corrida fallida de 2b; la evaluación en test oficial fue una única pasada congelada en época fija 12 sin ningún ajuste posterior. Val usa los mismos hablantes que train.*

| Split (5 semillas, época fija 12) | Rival MLP (`135.764` params) | 103KNN `H=188` (`135.568` params) | Δ emparejada | Victorias |
|---|---:|---:|---:|---:|
| **Val** *(mismos hablantes)* | `62,43 ± 2,19%` | **`64,38 ± 1,86%`** | `+1,95 ± 3,81 pp` | `4/5` |
| **Test oficial** *(hablantes nuevos)* | `52,16 ± 0,80%` | **`62,15 ± 2,24%`** | **`+9,99 ± 2,93 pp`** | **`5/5`** |

Controles en Test oficial: shuffle de timestamps **`7,36%`** (`−54,79 pp`), silencio **`0,0542 µs`** (`0` ops ocultas), ráfaga densa **`p50 = 1.327,1 µs`** (mayor que un paso denso estático de MLP). Harness reproducible: [`103KNN/benchmarks/ShdBenchmark`](https://github.com/sharkcode1001/103KNN/tree/master/benchmarks/ShdBenchmark).

## Demo en vivo (NeuroPong: antes vs. después de entrenar)

| Baseline sin entrenar (`ε = 0,10`) | Tras entrenar (`103knn_pong_checkpoint.json`) |
|---|---|
| ![NeuroPong Untrained](docs/media/pong-untrained.gif) | ![NeuroPong Trained](docs/media/pong-trained.gif) |

## Paquetes activos por juego (`1.0.1-alpha.10`)

- **`NeuroDodge`** → `103KNN.Neuromorphic.Core` (**`NeuromorphicEventNetwork` + `mini-batch` nativo CE+Adam**)
- **`NeuroDrone`** → **`103KNN.Temporal`** (**`TemporalMultiTauNetwork`**, `K=3` compartimentos multi-$\tau$)
- **`NeuroSnake`**, **`NeuroRacer`** → `103KNN.Neuromorphic.Tasks`
- **Resto de juegos** (`NeuroPong`, `NeuroMaze`, `NeuroCatch`, `NeuroEcosystem`, `NeuroLander`, `NeuroRoyale`, `NeuroInfiltrator`) → `103KNN.Neuromorphic.Core` (`NeuromorphicFeedforwardNetwork`)

Para el listado completo de los 11 entornos, checkpoints, estructura del proyecto y comandos de build/test, consulta [README.md](README.md) (inglés).
