using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NeuroLab.Games;

namespace NeuroLab.Views.Controls;

/// <summary>
/// High-FPS DrawingContext renderer for NeuroPong, NeuroSnake, and NeuroMaze.
/// </summary>
public sealed class GameArenaCanvas : FrameworkElement
{
    private IGameEnvironment? _env;
    public bool ShowPredictionDetails { get; set; }

    private static readonly Brush ArenaBg = new SolidColorBrush(Color.FromRgb(10, 15, 28));
    private static readonly Pen BorderPen = new(new SolidColorBrush(Color.FromRgb(30, 58, 95)), 1.5);
    private static readonly Pen CenterLinePen = new(new SolidColorBrush(Color.FromArgb(70, 148, 163, 184)), 1.5)
    {
        DashStyle = DashStyles.Dash
    };
    private static readonly Brush CyanGlow = new SolidColorBrush(Color.FromRgb(34, 211, 238));
    private static readonly Brush EmeraldBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
    private static readonly Brush AmberBrush = new SolidColorBrush(Color.FromRgb(251, 191, 36));
    private static readonly Brush CoralBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
    private static readonly Brush WallBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(30, 148, 163, 184)), 0.8);
    private static readonly Pen SensorPen = new(new SolidColorBrush(Color.FromArgb(140, 251, 191, 36)), 1.4);
    private static readonly Typeface HudFont = new("Segoe UI Semibold");

    private static readonly Brush MazeFloorBrush = new SolidColorBrush(Color.FromRgb(10, 16, 28));
    private static readonly Pen MazeWallEdgePen = new(new SolidColorBrush(Color.FromArgb(110, 56, 189, 248)), 1.0);
    private static readonly Brush MazeWallInnerBrush = new SolidColorBrush(Color.FromRgb(20, 30, 48));
    private static readonly Brush MazeVisitLowBrush = new SolidColorBrush(Color.FromArgb(32, 34, 211, 238));
    private static readonly Brush MazeVisitHighBrush = new SolidColorBrush(Color.FromArgb(46, 251, 191, 36));
    private static readonly Brush RoyaleHudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
    private static readonly Brush RoyaleStormFloor = new SolidColorBrush(Color.FromRgb(48, 14, 18));
    private static readonly Brush RoyaleZoneFill = new RadialGradientBrush(Color.FromRgb(18, 30, 52), Color.FromRgb(10, 18, 34));
    private static readonly Pen RoyaleZonePen = new(new SolidColorBrush(Color.FromRgb(34, 211, 238)), 2.0);
    private static readonly Pen RoyaleLootPen = new(Brushes.White, 0.8);
    private static readonly Pen RoyaleBotOutlinePen = new(Brushes.Black, 1.0);
    private static readonly Pen RoyaleBotBarrelPen = new(Brushes.White, 1.5);
    private static readonly Pen RoyaleRadarRingPen = new(new SolidColorBrush(Color.FromArgb(45, 34, 211, 238)), 1.0);
    private static readonly Pen RoyaleShieldPen = new(new SolidColorBrush(Color.FromArgb(190, 56, 189, 248)), 1.5);
    private static readonly Pen RoyaleBoltTrailPen = new(new SolidColorBrush(Color.FromArgb(190, 251, 191, 36)), 2.2);
    private static readonly Pen RoyaleHeroBoltPen = new(new SolidColorBrush(Color.FromArgb(220, 34, 211, 238)), 2.5);
    private static readonly Pen RoyaleMedkitCrossPen = new(Brushes.White, 1.4);
    private static readonly Brush RoyaleWaitTextBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
    private static readonly Brush RoyaleRowTopBg = new SolidColorBrush(Color.FromArgb(80, 251, 191, 36));
    private static readonly Brush RoyaleRowHeroBg = new SolidColorBrush(Color.FromArgb(70, 34, 211, 238));
    private static readonly Brush RoyaleRowBg = new SolidColorBrush(Color.FromRgb(18, 28, 46));
    private static readonly Brush RoyaleHistTextBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
    private static readonly Dictionary<(Color Color, byte Alpha), RadialGradientBrush> GlowBrushCache = new();

    private int _cachedRoyaleRankedMatch = -1;
    private int _cachedRoyaleBotCount = -1;
    private double _cachedRoyaleDpi = -1;
    private bool _cachedRoyaleAllNeural = true;
    private readonly List<FormattedText> _cachedRoyaleRowTexts = new();
    private readonly List<FormattedText> _cachedRoyaleHistTexts = new();
    private FormattedText? _cachedRoyaleRankTitle;
    private FormattedText? _cachedRoyaleHistTitle;
    private FormattedText? _cachedRoyaleHeroTag;
    private double _cachedRoyaleHeroTagDpi = -1;

    static GameArenaCanvas()
    {
        ArenaBg.Freeze();
        BorderPen.Freeze();
        CenterLinePen.Freeze();
        CyanGlow.Freeze();
        EmeraldBrush.Freeze();
        AmberBrush.Freeze();
        CoralBrush.Freeze();
        WallBrush.Freeze();
        GridPen.Freeze();
        SensorPen.Freeze();
        MazeFloorBrush.Freeze();
        MazeWallEdgePen.Freeze();
        MazeWallInnerBrush.Freeze();
        MazeVisitLowBrush.Freeze();
        MazeVisitHighBrush.Freeze();
        RoyaleHudBg.Freeze();
        RoyaleStormFloor.Freeze();
        RoyaleZoneFill.Freeze();
        RoyaleZonePen.Freeze();
        RoyaleLootPen.Freeze();
        RoyaleBotOutlinePen.Freeze();
        RoyaleBotBarrelPen.Freeze();
        RoyaleRadarRingPen.Freeze();
        RoyaleShieldPen.Freeze();
        RoyaleBoltTrailPen.Freeze();
        RoyaleHeroBoltPen.Freeze();
        RoyaleMedkitCrossPen.Freeze();
        RoyaleWaitTextBrush.Freeze();
        RoyaleRowTopBg.Freeze();
        RoyaleRowHeroBg.Freeze();
        RoyaleRowBg.Freeze();
        RoyaleHistTextBrush.Freeze();
    }

    public void BindEnvironment(IGameEnvironment env)
    {
        _env = env;
        InvalidateVisual();
    }

    private static void DrawRadialGlow(DrawingContext dc, Point center, double radius, Color glowColor, double opacity = 0.5)
    {
        byte alpha = (byte)(255 * Math.Clamp(opacity, 0.0, 1.0));
        var key = (glowColor, alpha);
        if (!GlowBrushCache.TryGetValue(key, out var glowBrush))
        {
            glowBrush = new RadialGradientBrush(
                Color.FromArgb(alpha, glowColor.R, glowColor.G, glowColor.B),
                Color.FromArgb(0, glowColor.R, glowColor.G, glowColor.B));
            glowBrush.Freeze();
            if (GlowBrushCache.Count < 256)
                GlowBrushCache[key] = glowBrush;
        }
        dc.DrawEllipse(glowBrush, null, center, radius, radius);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        dc.DrawRoundedRectangle(ArenaBg, BorderPen, new Rect(0, 0, w, h), 10, 10);

        if (_env == null) return;

        // Synchronize with background headless training steps/resets so no game collection is mutated mid-render
        lock (_env)
        {
            switch (_env)
            {
                case PongEnvironment pong:
                    RenderPong(dc, pong, w, h);
                    break;
                case SnakeEnvironment snake:
                    RenderSnake(dc, snake, w, h);
                    break;
                case MazeEnvironment maze:
                    RenderMaze(dc, maze, w, h);
                    break;
                case RacerEnvironment racer:
                    RenderRacer(dc, racer, w, h);
                    break;
                case CatchEnvironment catchEnv:
                    RenderCatch(dc, catchEnv, w, h);
                    break;
                case EcosystemEnvironment eco:
                    RenderEcosystem(dc, eco, w, h);
                    break;
                case DodgeEnvironment dodge:
                    RenderDodge(dc, dodge, w, h);
                    break;
                case DroneEnvironment drone:
                    RenderDrone(dc, drone, w, h);
                    break;
                case LanderEnvironment lander:
                    RenderLander(dc, lander, w, h);
                    break;
                case BattleRoyaleEnvironment royale:
                    RenderBattleRoyale(dc, royale, w, h);
                    break;
                case InfiltratorEnvironment infiltrator:
                    RenderInfiltrator(dc, infiltrator, w, h);
                    break;
                case PulseEnvironment pulse:
                    RenderPulse(dc, pulse, w, h);
                    break;
                case SonarEnvironment sonar:
                    RenderSonar(dc, sonar, w, h);
                    break;
                case NeuroGateEnvironment gate:
                    RenderGate(dc, gate, w, h);
                    break;
                case NeuroMeteorEnvironment meteor:
                    RenderMeteor(dc, meteor, w, h);
                    break;
                case TemporalLanderEnvironment tlander:
                    RenderTemporalLander(dc, tlander, w, h);
                    break;
            }
        }
    }

    private void RenderPong(DrawingContext dc, PongEnvironment pong, double w, double h)
    {
        dc.DrawLine(CenterLinePen, new Point(w / 2, 12), new Point(w / 2, h - 12));

        double paddleW = 12;
        double paddleH = pong.PaddleHeight * h;

        // Left paddle (Human / Sparring Bot)
        double leftY = pong.LeftPaddleY * h - paddleH / 2;
        DrawRadialGlow(dc, new Point(w * 0.04 + paddleW / 2, leftY + paddleH / 2), paddleH * 0.7, Color.FromRgb(52, 211, 153), 0.35);
        dc.DrawRoundedRectangle(EmeraldBrush, null, new Rect(w * 0.04, leftY, paddleW, paddleH), 4, 4);

        // Right paddle (103KNN AI)
        double rightY = pong.RightPaddleY * h - paddleH / 2;
        DrawRadialGlow(dc, new Point(w * 0.96 - paddleW / 2, rightY + paddleH / 2), paddleH * 0.7, Color.FromRgb(34, 211, 238), 0.35);
        dc.DrawRoundedRectangle(CyanGlow, null, new Rect(w * 0.96 - paddleW, rightY, paddleW, paddleH), 4, 4);

        // Estimated impact reticle when ball is approaching AI
        if (pong.BallVx > 0)
        {
            double estY = pong.EstimateImpactY() * h;
            dc.DrawEllipse(null, SensorPen, new Point(w * 0.94, estY), 6, 6);
        }

        // Ball with glowing aura
        double bx = pong.BallX * w;
        double by = pong.BallY * h;
        DrawRadialGlow(dc, new Point(bx, by), 22, Color.FromRgb(251, 191, 36), 0.6);
        dc.DrawEllipse(AmberBrush, null, new Point(bx, by), 7, 7);

        // Score HUD
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string leftLabel = pong.HumanControlsLeft ? $"HUMAN  {pong.HumanScore}" : $"BOT  {pong.HumanScore}";
        string rightLabel = $"{pong.AiScore}  103KNN";
        var ftL = new FormattedText(leftLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 15, EmeraldBrush, dpi);
        var ftR = new FormattedText(rightLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 15, CyanGlow, dpi);
        dc.DrawText(ftL, new Point(w * 0.25 - ftL.Width / 2, 14));
        dc.DrawText(ftR, new Point(w * 0.75 - ftR.Width / 2, 14));
    }

    private void RenderSnake(DrawingContext dc, SnakeEnvironment snake, double w, double h)
    {
        double size = Math.Min(w, h) - 24;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.008);

        var boardRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(8, 13, 28), Color.FromRgb(14, 22, 42), 90),
            BorderPen, boardRect, 10, 10);

        double padTop = 38;
        double gridSize = size - padTop - 10;
        double gOffX = offX + (size - gridSize) / 2;
        double gOffY = offY + padTop;
        double cellW = gridSize / snake.GridWidth;
        double cellH = gridSize / snake.GridHeight;

        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(10, 16, 32)),
            new Pen(new SolidColorBrush(Color.FromRgb(51, 65, 85)), 1.4),
            new Rect(gOffX, gOffY, gridSize, gridSize), 6, 6);

        // Subtle Grid
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(26, 148, 163, 184)), 1.0);
        for (int i = 1; i < snake.GridWidth; i++)
            dc.DrawLine(gridPen, new Point(gOffX + i * cellW, gOffY), new Point(gOffX + i * cellW, gOffY + gridSize));
        for (int j = 1; j < snake.GridHeight; j++)
            dc.DrawLine(gridPen, new Point(gOffX, gOffY + j * cellH), new Point(gOffX + gridSize, gOffY + j * cellH));

        // Glowing Apple / Energy Food
        var fx = gOffX + (snake.Food.X + 0.5) * cellW;
        var fy = gOffY + (snake.Food.Y + 0.5) * cellH;
        double foodR = cellW * (0.36 + pulse * 0.04);
        DrawRadialGlow(dc, new Point(fx, fy), cellW * 1.6, Color.FromRgb(248, 113, 113), 0.60);
        var appleGrad = new RadialGradientBrush(Color.FromRgb(254, 202, 202), Color.FromRgb(220, 38, 38))
        {
            GradientOrigin = new Point(0.32, 0.32)
        };
        dc.DrawEllipse(appleGrad, new Pen(Brushes.White, 1.0), new Point(fx, fy), foodR, foodR);
        dc.DrawLine(new Pen(EmeraldBrush, 1.8), new Point(fx, fy - foodR), new Point(fx + 2.5, fy - foodR - 3.5));

        // Accurate sensor rays from head (subtle)
        if (snake.Body.Count > 0)
        {
            var head = snake.Body[0];
            var state = snake.GetState();
            double hx = gOffX + (head.X + 0.5) * cellW;
            double hy = gOffY + (head.Y + 0.5) * cellH;
            int[] dirs = { snake.Direction, (snake.Direction + 3) % 4, (snake.Direction + 1) % 4 };
            int[] dx = { 0, 1, 0, -1 };
            int[] dy = { -1, 0, 1, 0 };

            for (int r = 0; r < 3; r++)
            {
                double danger = state[r];
                double distCells = Math.Max(0.5, (1.0 / danger) - 1.0);
                double ex = hx + dx[dirs[r]] * distCells * cellW;
                double ey = hy + dy[dirs[r]] * distCells * cellH;
                var rayCol = danger >= 0.48 ? Color.FromArgb(145, 248, 113, 113) : Color.FromArgb(75, 56, 189, 248);
                dc.DrawLine(new Pen(new SolidColorBrush(rayCol), 1.3) { DashStyle = DashStyles.Dash }, new Point(hx, hy), new Point(ex, ey));
            }
        }

        // Snake body with smooth color gradient & tapering tail + directional head
        int count = snake.Body.Count;
        for (int i = count - 1; i >= 0; i--)
        {
            var seg = snake.Body[i];
            double t = count > 1 ? 1.0 - (double)i / (count - 1) : 1.0;
            double inset = i == 0 ? 1.0 : 1.6 + (1.0 - t) * (cellW * 0.16);
            var rect = new Rect(gOffX + seg.X * cellW + inset, gOffY + seg.Y * cellH + inset,
                Math.Max(4, cellW - inset * 2), Math.Max(4, cellH - inset * 2));

            if (i == 0)
            {
                double hx = rect.X + rect.Width / 2;
                double hy = rect.Y + rect.Height / 2;
                DrawRadialGlow(dc, new Point(hx, hy), cellW * 1.4, Color.FromRgb(34, 211, 238), 0.45);
                dc.DrawRoundedRectangle(CyanGlow, new Pen(Brushes.White, 1.3), rect, 6, 6);

                // Eyes facing direction
                int[] dx = { 0, 1, 0, -1 };
                int[] dy = { -1, 0, 1, 0 };
                double fxDir = dx[snake.Direction];
                double fyDir = dy[snake.Direction];
                double rxDir = -fyDir;
                double ryDir = fxDir;

                double eyeFwd = rect.Width * 0.22;
                double eyeSide = rect.Width * 0.22;
                var e1 = new Point(hx + fxDir * eyeFwd + rxDir * eyeSide, hy + fyDir * eyeFwd + ryDir * eyeSide);
                var e2 = new Point(hx + fxDir * eyeFwd - rxDir * eyeSide, hy + fyDir * eyeFwd - ryDir * eyeSide);
                dc.DrawEllipse(Brushes.White, null, e1, 2.6, 2.6);
                dc.DrawEllipse(Brushes.White, null, e2, 2.6, 2.6);
                dc.DrawEllipse(Brushes.Black, null, e1, 1.2, 1.2);
                dc.DrawEllipse(Brushes.Black, null, e2, 1.2, 1.2);
            }
            else
            {
                byte gCol = (byte)(145 + t * 75);
                byte bCol = (byte)(95 + t * 55);
                var segBrush = new SolidColorBrush(Color.FromRgb(16, gCol, bCol));
                dc.DrawRoundedRectangle(segBrush, null, rect, 5, 5);
            }
        }

        // Top HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(210, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 6, size - 20, 26), 6, 6);
        string hud = $"🍎 FOOD: {snake.FoodEaten} (Best: {snake.HighScore})   |   LENGTH: {snake.Body.Count}   |   STEP: {snake.StepCount}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.2, Brushes.White, dpi);
        dc.DrawText(ft, new Point(offX + (size - ft.Width) / 2, offY + 12));
    }

    private void RenderMaze(DrawingContext dc, MazeEnvironment maze, double w, double h)
    {
        double topMargin = 26;
        double size = Math.Min(w - 24, h - topMargin - 16);
        if (size <= 20) return;

        double offX = (w - size) / 2;
        double offY = topMargin + (h - topMargin - size) / 2;
        double cellW = size / maze.Width;
        double cellH = size / maze.Height;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double timeSec = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
        double pulse = 0.5 + 0.5 * Math.Sin(timeSec * 4.5);

        // Floor background & subtle grid
        dc.DrawRoundedRectangle(MazeFloorBrush, BorderPen, new Rect(offX, offY, size, size), 6, 6);

        for (int i = 1; i < maze.Width; i++)
        {
            double gx = offX + i * cellW;
            dc.DrawLine(GridPen, new Point(gx, offY), new Point(gx, offY + size));
        }
        for (int j = 1; j < maze.Height; j++)
        {
            double gy = offY + j * cellH;
            dc.DrawLine(GridPen, new Point(offX, gy), new Point(offX + size, gy));
        }

        // Visited heatmap, walls, and hazards
        var wallEdgePen = MazeWallEdgePen;
        var wallInnerBrush = MazeWallInnerBrush;
        var visitLowBrush = MazeVisitLowBrush;
        var visitHighBrush = MazeVisitHighBrush;

        for (int x = 0; x < maze.Width; x++)
        {
            for (int y = 0; y < maze.Height; y++)
            {
                var cellRect = new Rect(offX + x * cellW, offY + y * cellH, cellW, cellH);

                if (maze.Walls[x, y])
                {
                    dc.DrawRoundedRectangle(WallBrush, wallEdgePen,
                        new Rect(cellRect.X + 0.8, cellRect.Y + 0.8, Math.Max(1, cellW - 1.6), Math.Max(1, cellH - 1.6)), 3, 3);
                    dc.DrawRoundedRectangle(wallInnerBrush, null,
                        new Rect(cellRect.X + 3, cellRect.Y + 3, Math.Max(1, cellW - 6), Math.Max(1, cellH - 6)), 2, 2);
                    continue;
                }

                int visits = maze.VisitCounts[x, y];
                if (visits > 0)
                {
                    dc.DrawRectangle(visits <= 2 ? visitLowBrush : visitHighBrush, null,
                        new Rect(cellRect.X + 1.5, cellRect.Y + 1.5, Math.Max(1, cellW - 3), Math.Max(1, cellH - 3)));
                }
            }
        }

        // Breadcrumb trail
        if (maze.Trail.Count >= 2)
        {
            var trailGeo = new StreamGeometry();
            using (var ctx = trailGeo.Open())
            {
                var p0 = maze.Trail[0];
                ctx.BeginFigure(new Point(offX + (p0.X + 0.5) * cellW, offY + (p0.Y + 0.5) * cellH), false, false);
                for (int i = 1; i < maze.Trail.Count; i++)
                {
                    var pt = maze.Trail[i];
                    ctx.LineTo(new Point(offX + (pt.X + 0.5) * cellW, offY + (pt.Y + 0.5) * cellH), true, false);
                }
            }
            trailGeo.Freeze();
            var trailPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 34, 211, 238)), 2.0);
            trailPen.Freeze();
            dc.DrawGeometry(null, trailPen, trailGeo);
        }

        // Collectible data gems
        foreach (var (gx, gy) in maze.Gems)
        {
            double cx = offX + (gx + 0.5) * cellW;
            double cy = offY + (gy + 0.5) * cellH;
            double r = cellW * (0.26 + 0.04 * pulse);
            DrawRadialGlow(dc, new Point(cx, cy), cellW * 0.8, Color.FromRgb(251, 191, 36), 0.50);

            var diamond = new StreamGeometry();
            using (var ctx = diamond.Open())
            {
                ctx.BeginFigure(new Point(cx, cy - r), true, true);
                ctx.LineTo(new Point(cx + r, cy), true, false);
                ctx.LineTo(new Point(cx, cy + r), true, false);
                ctx.LineTo(new Point(cx - r, cy), true, false);
            }
            diamond.Freeze();
            dc.DrawGeometry(AmberBrush, null, diamond);
        }

        // Animated Exit Portal
        double exX = offX + (maze.ExitX + 0.5) * cellW;
        double exY = offY + (maze.ExitY + 0.5) * cellH;
        DrawRadialGlow(dc, new Point(exX, exY), cellW * (1.5 + 0.3 * pulse), Color.FromRgb(52, 211, 153), 0.60);
        var portalPen = new Pen(EmeraldBrush, 1.8);
        portalPen.Freeze();
        dc.DrawEllipse(null, portalPen, new Point(exX, exY), cellW * (0.36 + 0.05 * pulse), cellH * (0.36 + 0.05 * pulse));
        dc.DrawRoundedRectangle(EmeraldBrush, null,
            new Rect(offX + maze.ExitX * cellW + cellW * 0.25, offY + maze.ExitY * cellH + cellH * 0.25, cellW * 0.5, cellH * 0.5), 4, 4);

        // Agent lidar sensor beams (Front, Left, Right)
        double ax = offX + (maze.AgentX + 0.5) * cellW;
        double ay = offY + (maze.AgentY + 0.5) * cellH;
        int[] dx = { 0, 1, 0, -1 };
        int[] dy = { -1, 0, 1, 0 };
        int[] checkDirs = { maze.AgentDir, (maze.AgentDir + 3) % 4, (maze.AgentDir + 1) % 4 };

        foreach (int dir in checkDirs)
        {
            int nx = maze.AgentX + dx[dir];
            int ny = maze.AgentY + dy[dir];
            bool blocked = nx < 0 || nx >= maze.Width || ny < 0 || ny >= maze.Height || maze.Walls[nx, ny];
            double len = blocked ? cellW * 0.58 : cellW * 0.88;
            var rayPen = new Pen(new SolidColorBrush(blocked ? Color.FromArgb(180, 248, 113, 113) : Color.FromArgb(140, 34, 211, 238)), 1.5);
            rayPen.Freeze();
            dc.DrawLine(rayPen, new Point(ax, ay), new Point(ax + dx[dir] * len, ay + dy[dir] * len));
        }

        // Agent cyber-drone chevron
        DrawRadialGlow(dc, new Point(ax, ay), cellW * 1.4, Color.FromRgb(34, 211, 238), 0.60);
        double fx = dx[maze.AgentDir];
        double fy = dy[maze.AgentDir];
        double px = -fy;
        double py = fx;
        double droneR = cellW * 0.36;

        var droneGeo = new StreamGeometry();
        using (var ctx = droneGeo.Open())
        {
            ctx.BeginFigure(new Point(ax + fx * droneR * 1.15, ay + fy * droneR * 1.15), true, true);
            ctx.LineTo(new Point(ax - fx * droneR * 0.8 + px * droneR * 0.85, ay - fy * droneR * 0.8 + py * droneR * 0.85), true, false);
            ctx.LineTo(new Point(ax - fx * droneR * 0.35, ay - fy * droneR * 0.35), true, false);
            ctx.LineTo(new Point(ax - fx * droneR * 0.8 - px * droneR * 0.85, ay - fy * droneR * 0.8 - py * droneR * 0.85), true, false);
        }
        droneGeo.Freeze();
        dc.DrawGeometry(CyanGlow, null, droneGeo);

        // Top HUD bar
        string hud = $"SPLIT: {maze.CurrentSplit}  |  STEPS: {maze.StepCount}/{MazeEnvironment.MaxSteps}  |  GEMS: {maze.GemsCollected}/{maze.TotalGems}  |  SEED: #{maze.CurrentMazeSeed & 0xFFFF}";
        var hudFt = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, CyanGlow, dpi);
        dc.DrawText(hudFt, new Point(offX + 4, Math.Max(4, offY - 19)));
    }

    private void RenderRacer(DrawingContext dc, RacerEnvironment racer, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;

        if (racer.Waypoints.Count >= 2)
        {
            var trackGeo = new StreamGeometry();
            using (var ctx = trackGeo.Open())
            {
                var p0 = racer.Waypoints[0];
                ctx.BeginFigure(new Point(offX + p0.X * size, offY + p0.Y * size), false, true);
                for (int i = 1; i < racer.Waypoints.Count; i++)
                {
                    var p = racer.Waypoints[i];
                    ctx.LineTo(new Point(offX + p.X * size, offY + p.Y * size), true, true);
                }
            }
            trackGeo.Freeze();

            double roadPx = RacerEnvironment.TrackHalfWidth * 2.0 * size;
            var curbPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 244, 63, 94)), roadPx + 9)
            {
                LineJoin = PenLineJoin.Round,
                DashStyle = new DashStyle(new double[] { 0.8, 0.8 }, 0)
            };
            var outerPen = new Pen(new SolidColorBrush(Color.FromRgb(51, 65, 85)), roadPx + 6)
            {
                LineJoin = PenLineJoin.Round
            };
            var roadPen = new Pen(new SolidColorBrush(Color.FromRgb(18, 25, 40)), roadPx)
            {
                LineJoin = PenLineJoin.Round
            };
            dc.DrawGeometry(null, curbPen, trackGeo);
            dc.DrawGeometry(null, outerPen, trackGeo);
            dc.DrawGeometry(null, roadPen, trackGeo);
            dc.DrawGeometry(null, CenterLinePen, trackGeo);

            // Checkered Start/Finish gate
            var s0 = racer.Waypoints[0];
            var s1 = racer.Waypoints[1];
            double ang = Math.Atan2(s1.Y - s0.Y, s1.X - s0.X);
            double sx = offX + s0.X * size;
            double sy = offY + s0.Y * size;
            dc.PushTransform(new RotateTransform(ang * 180.0 / Math.PI, sx, sy));
            double halfRoad = roadPx * 0.48;
            int checks = 6;
            double stepY = (halfRoad * 2) / checks;
            for (int c = 0; c < checks; c++)
            {
                double cy = sy - halfRoad + c * stepY;
                dc.DrawRectangle(c % 2 == 0 ? Brushes.White : Brushes.Black, null, new Rect(sx - 3, cy, 3, stepY));
                dc.DrawRectangle(c % 2 == 1 ? Brushes.White : Brushes.Black, null, new Rect(sx, cy, 3, stepY));
            }
            dc.Pop();
        }

        // Render Turbo Boost Pads & Oil Slicks
        foreach (var z in racer.Zones)
        {
            double zx = offX + z.X * size;
            double zy = offY + z.Y * size;
            double zr = z.Radius * size;
            if (z.IsBoost)
            {
                dc.PushTransform(new RotateTransform(z.Angle * 180.0 / Math.PI, zx, zy));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(95, 16, 185, 129)),
                    new Pen(EmeraldBrush, 1.3), new Rect(zx - zr, zy - zr * 0.65, zr * 2, zr * 1.3), 4, 4);
                dc.DrawLine(new Pen(Brushes.White, 1.8), new Point(zx - 3, zy - 4), new Point(zx + 4, zy));
                dc.DrawLine(new Pen(Brushes.White, 1.8), new Point(zx - 3, zy + 4), new Point(zx + 4, zy));
                dc.Pop();
            }
            else
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(145, 120, 53, 15)),
                    new Pen(AmberBrush, 1.0), new Point(zx, zy), zr, zr * 0.78);
            }
        }

        // 5 Raycast lidar sensors on the car (color-coded by distance)
        if (ShowPredictionDetails && racer.Cars.Count > 0)
        {
            double cx = offX + racer.CarX * size;
            double cy = offY + racer.CarY * size;
            float[] rayAngles = { -60f, -30f, 0f, 30f, 60f };
            for (int i = 0; i < 5; i++)
            {
                double rad = racer.CarAngle + rayAngles[i] * (Math.PI / 180.0);
                double rawDist = racer.LastRayDistances[i];
                double norm = rawDist / RacerEnvironment.MaxRayDistance;
                double dist = rawDist * size;
                double ex = cx + Math.Cos(rad) * dist;
                double ey = cy + Math.Sin(rad) * dist;

                Brush rayBrush = norm < 0.35 ? CoralBrush : (norm < 0.65 ? AmberBrush : EmeraldBrush);
                var rayPen = new Pen(rayBrush, 1.6);
                rayPen.Freeze();
                dc.DrawLine(rayPen, new Point(cx, cy), new Point(ex, ey));
                dc.DrawEllipse(rayBrush, null, new Point(ex, ey), 3.0, 3.0);
            }
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Render car trails (exhaust, nitro flame & skid marks)
        foreach (var car in racer.Cars)
        {
            if (car.Trail.Count < 2) continue;
            Color baseCol = car.Id switch
            {
                0 => Color.FromRgb(34, 211, 238),
                1 => Color.FromRgb(244, 63, 94),
                _ => Color.FromRgb(245, 158, 11)
            };

            for (int t = 1; t < car.Trail.Count; t++)
            {
                var pA = car.Trail[t - 1];
                var pB = car.Trail[t];
                double alpha = (double)t / car.Trail.Count;
                Color segCol = pB.Boosting
                    ? Color.FromRgb(52, 211, 153)
                    : (pB.Sliding ? Color.FromRgb(148, 163, 184) : baseCol);
                byte a = (byte)(alpha * (pB.Boosting ? 190 : 95));
                var tPen = new Pen(new SolidColorBrush(Color.FromArgb(a, segCol.R, segCol.G, segCol.B)), pB.Boosting ? 3.5 : 2.0);
                tPen.Freeze();
                dc.DrawLine(tPen, new Point(offX + pA.X * size, offY + pA.Y * size), new Point(offX + pB.X * size, offY + pB.Y * size));
            }
        }

        // Render all 3 competing cars with distinct colors, aura & status badges
        foreach (var car in racer.Cars)
        {
            double rx = offX + car.X * size;
            double ry = offY + car.Y * size;
            Brush bodyBrush = car.Id switch
            {
                0 => CyanGlow,
                1 => CoralBrush,
                _ => AmberBrush
            };
            if (car.IsEliminated)
                bodyBrush = new SolidColorBrush(Color.FromArgb(120, 148, 163, 184));

            if (!car.IsEliminated && car.BoostTicks > 0)
                DrawRadialGlow(dc, new Point(rx, ry), 22, Color.FromRgb(52, 211, 153), 0.55);
            else if (!car.IsEliminated && car.OilTicks > 0)
                dc.DrawEllipse(null, new Pen(AmberBrush, 1.4), new Point(rx, ry), 14, 14);

            dc.PushTransform(new RotateTransform(car.Angle * 180.0 / Math.PI, rx, ry));
            // Rear wing + sleek chassis + cockpit + headlights
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(15, 23, 42)), null, new Rect(rx - 11, ry - 7, 3, 14));
            dc.DrawRoundedRectangle(bodyBrush, new Pen(Brushes.White, 1.4),
                new Rect(rx - 9, ry - 5.5, 19, 11), 3.5, 3.5);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 23, 42)), null,
                new Rect(rx - 2, ry - 3, 7, 6), 2, 2);
            dc.DrawRectangle(Brushes.White, null, new Rect(rx + 7, ry - 4.2, 2.5, 2.0));
            dc.DrawRectangle(Brushes.White, null, new Rect(rx + 7, ry + 2.2, 2.5, 2.0));
            dc.Pop();

            if (car.IsEliminated || car.FinishedLap)
            {
                string badge = car.IsEliminated ? "OUT" : "GOAL";
                Brush badgeBrush = car.IsEliminated ? CoralBrush : EmeraldBrush;
                var badgeFt = new FormattedText(badge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.0, badgeBrush, dpi);
                dc.DrawText(badgeFt, new Point(rx - badgeFt.Width / 2, ry - 20));
            }
        }

        // Race HUD Banner
        var hudBg = new SolidColorBrush(Color.FromArgb(205, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 26), 6, 6);
        string lapStr = racer.LastLapSteps > 0 ? $"{racer.LastLapSteps}s" : "--";
        string bestLapStr = racer.BestLapSteps > 0 ? $"{racer.BestLapSteps}s" : "--";
        string speedPct = $"{(racer.CarSpeed / RacerEnvironment.MaxSpeed) * 100:F0}%";
        string raceHud = $"LAPS: {racer.LapsCompleted}   |   PROGRESS: {racer.TrackProgress * 100:F0}%   |   SPEED: {speedPct}   |   LAST: {lapStr}   |   BEST: {bestLapStr}";
        var hudFt = new FormattedText(raceHud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi);
        dc.DrawText(hudFt, new Point(offX + 20, offY + 13));
    }

    private void RenderCatch(DrawingContext dc, CatchEnvironment catchEnv, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.008);

        var arenaRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(8, 13, 28), Color.FromRgb(17, 25, 45), 90),
            BorderPen, arenaRect, 12, 12);
        dc.PushClip(new RectangleGeometry(arenaRect, 12, 12));

        // Subtle starfield
        for (int i = 0; i < 32; i++)
        {
            double sx = offX + ((i * 193 + 37) % 991) / 991.0 * size;
            double sy = offY + ((i * 271 + 61) % 887) / 887.0 * size;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(95, 203, 213, 225)), null, new Point(sx, sy), 1.1, 1.1);
        }

        // Falling items (Orbs, 5-point Bonus Stars, Spiked Plasma Bombs)
        foreach (var item in catchEnv.Items)
        {
            double ix = offX + item.X * size;
            double iy = offY + item.Y * size;
            if (item.Kind == FallingItemKind.Bomb)
            {
                double r = Math.Max(9, size * 0.019);
                var dangerHalo = new RadialGradientBrush(
                    Color.FromArgb((byte)(120 + pulse * 60), 239, 68, 68),
                    Color.FromArgb(0, 239, 68, 68));
                dc.DrawEllipse(dangerHalo, null, new Point(ix, iy), r * 2.2, r * 2.2);

                // 8 hazard spikes
                var spikePen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 2.0) { EndLineCap = PenLineCap.Round };
                for (int s = 0; s < 8; s++)
                {
                    double ang = s * Math.PI / 4.0 + Environment.TickCount64 * 0.002;
                    dc.DrawLine(spikePen,
                        new Point(ix + Math.Cos(ang) * r * 0.7, iy + Math.Sin(ang) * r * 0.7),
                        new Point(ix + Math.Cos(ang) * r * 1.32, iy + Math.Sin(ang) * r * 1.32));
                }

                // Metallic bomb body + pulsing red core
                var bombGrad = new RadialGradientBrush(Color.FromRgb(71, 85, 105), Color.FromRgb(15, 23, 42))
                {
                    GradientOrigin = new Point(0.35, 0.35)
                };
                dc.DrawEllipse(bombGrad, new Pen(CoralBrush, 1.4), new Point(ix, iy), r, r);
                dc.DrawEllipse(CoralBrush, null, new Point(ix, iy), r * (0.35 + pulse * 0.15), r * (0.35 + pulse * 0.15));

                // Top fuse spark
                dc.DrawLine(new Pen(AmberBrush, 1.5), new Point(ix, iy - r), new Point(ix + 3, iy - r - 4));
                dc.DrawEllipse(Brushes.Yellow, null, new Point(ix + 3, iy - r - 4), 2.2, 2.2);
            }
            else if (item.Kind == FallingItemKind.BonusStar)
            {
                double rOuter = Math.Max(11, size * 0.023);
                double rInner = rOuter * 0.46;
                var starHalo = new RadialGradientBrush(
                    Color.FromArgb((byte)(110 + pulse * 60), 251, 191, 36),
                    Color.FromArgb(0, 251, 191, 36));
                dc.DrawEllipse(starHalo, null, new Point(ix, iy), rOuter * 2.0, rOuter * 2.0);

                var starGeo = new StreamGeometry();
                using (var ctx = starGeo.Open())
                {
                    double rot = Environment.TickCount64 * 0.0025;
                    for (int p = 0; p < 10; p++)
                    {
                        double rad = (p % 2 == 0) ? rOuter : rInner;
                        double ang = rot + p * Math.PI / 5.0 - Math.PI / 2.0;
                        var pt = new Point(ix + Math.Cos(ang) * rad, iy + Math.Sin(ang) * rad);
                        if (p == 0) ctx.BeginFigure(pt, true, true);
                        else ctx.LineTo(pt, true, true);
                    }
                }
                starGeo.Freeze();
                var starGrad = new RadialGradientBrush(Color.FromRgb(254, 240, 138), Color.FromRgb(217, 119, 6));
                dc.DrawGeometry(starGrad, new Pen(Brushes.White, 1.2), starGeo);
            }
            else
            {
                double r = Math.Max(8.5, size * 0.018);
                var orbHalo = new RadialGradientBrush(
                    Color.FromArgb((byte)(100 + pulse * 55), 52, 211, 153),
                    Color.FromArgb(0, 52, 211, 153));
                dc.DrawEllipse(orbHalo, null, new Point(ix, iy), r * 2.2, r * 2.2);

                var orbGrad = new RadialGradientBrush(Color.FromRgb(167, 243, 208), Color.FromRgb(5, 150, 105))
                {
                    GradientOrigin = new Point(0.32, 0.32)
                };
                dc.DrawEllipse(orbGrad, new Pen(Brushes.White, 1.2), new Point(ix, iy), r, r);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), null,
                    new Point(ix - r * 0.3, iy - r * 0.3), r * 0.24, r * 0.24);
            }
        }

        // Sci-fi Energy Catcher Paddle
        double px = offX + catchEnv.PaddleX * size;
        double py = offY + CatchEnvironment.PaddleY * size;
        double pw = CatchEnvironment.PaddleHalfWidth * 2 * size;
        double ph = Math.Max(15, size * 0.03);

        var fieldGlow = new RadialGradientBrush(
            Color.FromArgb((byte)(70 + pulse * 35), 34, 211, 238),
            Color.FromArgb(0, 34, 211, 238));
        dc.DrawEllipse(fieldGlow, null, new Point(px, py - ph * 0.5), pw * 0.65, ph * 1.4);

        // Magnetic catch field line above tray
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(150 + pulse * 80), 34, 211, 238)), 2.2),
            new Point(px - pw * 0.44, py - ph * 0.72), new Point(px + pw * 0.44, py - ph * 0.72));

        // Metallic chassis + glowing core
        var chassisBrush = new LinearGradientBrush(Color.FromRgb(51, 65, 85), Color.FromRgb(15, 23, 42), 90);
        dc.DrawRoundedRectangle(chassisBrush, new Pen(CyanGlow, 1.8),
            new Rect(px - pw / 2, py - ph / 2, pw, ph), 6, 6);
        dc.DrawRoundedRectangle(CyanGlow, null,
            new Rect(px - pw * 0.32, py - 2.5, pw * 0.64, 5), 2.5, 2.5);

        // Side emitter pods
        dc.DrawEllipse(Brushes.White, new Pen(CyanGlow, 1.5), new Point(px - pw / 2 + 4, py), 4.5, 4.5);
        dc.DrawEllipse(Brushes.White, new Pen(CyanGlow, 1.5), new Point(px + pw / 2 - 4, py), 4.5, 4.5);

        // Top HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(210, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 32), 7, 7);
        string livesStr = new string('♥', Math.Max(0, catchEnv.Lives));
        string hud = $"🎯 CAUGHT: {catchEnv.OrbsCaught} (Best: {catchEnv.BestOrbs})   |   LIVES: {livesStr}   |   STEP: {catchEnv.StepCount}   |   {catchEnv.LastOutcomeSummary}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.2, Brushes.White, dpi);
        dc.DrawText(ft, new Point(offX + (size - ft.Width) / 2, offY + 16));

        dc.Pop();
    }

    private void RenderEcosystem(DrawingContext dc, EcosystemEnvironment eco, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double timeSec = Environment.TickCount64 * 0.001;
        double pulse = 0.5 + 0.5 * Math.Sin(timeSec * 3.0);

        // 1. Deep bioluminescent microscopic petri-dish background
        var dishRect = new Rect(offX, offY, size, size);
        var dishBrush = new RadialGradientBrush
        {
            GradientStops = new GradientStopCollection
            {
                new(Color.FromRgb(14, 42, 54), 0.0),
                new(Color.FromRgb(7, 22, 32), 0.65),
                new(Color.FromRgb(3, 10, 16), 1.0)
            }
        };
        var glassRimPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 56, 189, 248)), 2.0);
        dc.DrawRoundedRectangle(dishBrush, glassRimPen, dishRect, 18, 18);

        // Subtle microscope reticle rings & crosshairs
        double cx = offX + size / 2;
        double cy = offY + size / 2;
        var reticlePen = new Pen(new SolidColorBrush(Color.FromArgb(24, 148, 163, 184)), 1.0);
        dc.DrawEllipse(null, reticlePen, new Point(cx, cy), size * 0.22, size * 0.22);
        dc.DrawEllipse(null, reticlePen, new Point(cx, cy), size * 0.40, size * 0.40);
        dc.DrawLine(reticlePen, new Point(offX + 20, cy), new Point(offX + size - 20, cy));
        dc.DrawLine(reticlePen, new Point(cx, offY + 20), new Point(cx, offY + size - 20));

        // Ambient drifting microscopic plankton motes
        var moteBrush = new SolidColorBrush(Color.FromArgb(35, 165, 243, 252));
        for (int i = 0; i < 22; i++)
        {
            double mx = offX + ((Math.Sin(timeSec * 0.25 + i * 1.7) * 0.45 + 0.5) * 0.92 + 0.04) * size;
            double my = offY + ((Math.Cos(timeSec * 0.21 + i * 2.3) * 0.45 + 0.5) * 0.92 + 0.04) * size;
            dc.DrawEllipse(moteBrush, null, new Point(mx, my), 1.6, 1.6);
        }

        // 2. Organic Plant, Meat & Toxic Pellets
        foreach (var p in eco.Pellets)
        {
            double px = offX + p.X * size;
            double py = offY + p.Y * size;
            if (p.Kind == PelletKind.Plant)
            {
                // Glowing Green Algae Food
                DrawRadialGlow(dc, new Point(px, py), 12, Color.FromRgb(52, 211, 153), 0.4);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(35 + pulse * 20), 52, 211, 153)), null,
                    new Point(px, py), 8.5, 8.5);
                dc.DrawEllipse(EmeraldBrush, null, new Point(px - 1.6, py - 1.2), 2.7, 2.7);
                dc.DrawEllipse(EmeraldBrush, null, new Point(px + 1.8, py - 0.8), 2.5, 2.5);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(167, 243, 208)), null, new Point(px, py + 1.4), 2.3, 2.3);
            }
            else if (p.Kind == PelletKind.Toxic)
            {
                // Glowing Red Toxic Food (Shrinks agent size!)
                DrawRadialGlow(dc, new Point(px, py), 14, Color.FromRgb(239, 68, 68), 0.55);
                dc.DrawEllipse(CoralBrush, null, new Point(px, py), 5.5, 5.5);
                dc.DrawEllipse(Brushes.DarkRed, null, new Point(px, py), 2.8, 2.8);
            }
            else
            {
                // Meat Pellets
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(55, 248, 113, 113)), null, new Point(px, py), 8.5, 8.5);
                dc.DrawEllipse(CoralBrush, new Pen(new SolidColorBrush(Color.FromRgb(127, 29, 29)), 0.9), new Point(px, py), 4.2, 3.4);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(254, 202, 202)), null, new Point(px - 1, py - 1), 1.3, 1.3);
            }
        }

        // 3. Autonomous Bibites
        foreach (var b in eco.Bibites)
        {
            double bx = offX + b.X * size;
            double by = offY + b.Y * size;
            Color primary = b.Species switch
            {
                BibiteSpecies.Predator => Color.FromRgb(239, 68, 68),
                BibiteSpecies.PlayerOffspring => Color.FromRgb(56, 189, 248),
                _ => Color.FromRgb(52, 211, 153)
            };
            Color core = b.Species switch
            {
                BibiteSpecies.Predator => Color.FromRgb(251, 146, 60),
                BibiteSpecies.PlayerOffspring => Color.FromRgb(186, 230, 253),
                _ => Color.FromRgb(167, 243, 208)
            };
            float energyRatio = b.Energy / EcosystemEnvironment.MaxEnergy;
            DrawBibite(dc, bx, by, b.Angle, primary, core, energyRatio,
                isPredator: b.Species == BibiteSpecies.Predator, isFocal: false, timeSec: timeSec, sizeScale: 1.0f);

            // Show numeric health/energy for predators
            if (b.Species == BibiteSpecies.Predator)
            {
                var hpText = new FormattedText($"{b.Energy:F0}", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, HudFont, 8.5, Brushes.White, dpi);
                dc.DrawText(hpText, new Point(bx - hpText.Width / 2, by - 18));
            }
        }

        // 4. Focal 103KNN Bibite (distinctive Bright Gold to stand out from herbivores/predators)
        double fx = offX + eco.PlayerX * size;
        double fy = offY + eco.PlayerY * size;
        float playerHealthRatio = eco.Health / EcosystemEnvironment.MaxHealth;
        DrawBibite(dc, fx, fy, eco.PlayerAngle, Color.FromRgb(250, 204, 21), Color.FromRgb(254, 249, 195),
            playerHealthRatio, isPredator: false, isFocal: true, timeSec: timeSec, sizeScale: eco.PlayerSizeScale);

        // 5. Scientific Glass HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(205, 5, 14, 24));
        var hudRect = new Rect(offX + 10, offY + 10, size - 20, 32);
        dc.DrawRoundedRectangle(hudBg, glassRimPen, hudRect, 8, 8);

        double curX = hudRect.X + 12;
        double barY = hudRect.Y + 11;

        var engLbl = new FormattedText("ENG", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, CyanGlow, dpi);
        dc.DrawText(engLbl, new Point(curX, barY - 2));
        curX += engLbl.Width + 5;
        dc.DrawRoundedRectangle(WallBrush, null, new Rect(curX, barY, 64, 9), 3, 3);
        dc.DrawRoundedRectangle(CyanGlow, null, new Rect(curX, barY, 64 * Math.Clamp(eco.Energy / EcosystemEnvironment.MaxEnergy, 0, 1), 9), 3, 3);
        curX += 74;

        var hpLbl = new FormattedText("HP", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, EmeraldBrush, dpi);
        dc.DrawText(hpLbl, new Point(curX, barY - 2));
        curX += hpLbl.Width + 5;
        dc.DrawRoundedRectangle(WallBrush, null, new Rect(curX, barY, 56, 9), 3, 3);
        dc.DrawRoundedRectangle(eco.Health > 35 ? EmeraldBrush : CoralBrush, null,
            new Rect(curX, barY, 56 * Math.Clamp(eco.Health / 100.0, 0, 1), 9), 3, 3);
        curX += 68;

        Brush seasonBrush = eco.CurrentSeason switch
        {
            EcoSeason.Spring => EmeraldBrush,
            EcoSeason.Summer => AmberBrush,
            EcoSeason.Autumn => CoralBrush,
            _ => CyanGlow
        };

        var statsFt = new FormattedText($"{eco.CurrentSeason.ToString().ToUpper()} | SIZE {eco.PlayerSizeScale:F1}x | HP {eco.Health:F0} | KILLS {eco.PredatorKills} | FOOD {eco.Pellets.Count}",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, seasonBrush, dpi);
        dc.DrawText(statsFt, new Point(curX, barY - 2));
    }

    private static void DrawBibite(DrawingContext dc, double x, double y, float angleRad,
        Color primary, Color core, float energyRatio, bool isPredator, bool isFocal, double timeSec, float sizeScale = 1.0f)
    {
        double deg = angleRad * 180.0 / Math.PI;
        double baseRadius = 10.0;
        double rx = baseRadius * energyRatio * sizeScale;
        double ry = rx * 0.7; // Maintain aspect ratio
        rx = Math.Max(4, rx); // Minimum size
        ry = Math.Max(3, ry);
        double swimWave = Math.Sin(timeSec * (isFocal ? 10.0 : 7.0) + x * 0.1) * 3.2;

        // Soft bioluminescent aura
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(isFocal ? (byte)55 : (byte)28, primary.R, primary.G, primary.B)),
            null, new Point(x, y), rx * 1.9, rx * 1.9);

        dc.PushTransform(new RotateTransform(deg, x, y));

        if (isFocal)
        {
            // Smooth gradient vision cone
            var cone = new StreamGeometry();
            using (var ctx = cone.Open())
            {
                ctx.BeginFigure(new Point(x + rx * 0.7, y), true, true);
                ctx.LineTo(new Point(x + 54, y - 24), true, false);
                ctx.LineTo(new Point(x + 54, y + 24), true, false);
            }
            cone.Freeze();
            var coneBrush = new LinearGradientBrush(
                Color.FromArgb(50, primary.R, primary.G, primary.B),
                Color.FromArgb(0, primary.R, primary.G, primary.B), 0);
            dc.DrawGeometry(coneBrush, null, cone);

            // Twin sensory antennae
            var antPen = new Pen(new SolidColorBrush(core), 1.2);
            dc.DrawLine(antPen, new Point(x + rx * 0.8, y - 2.5), new Point(x + rx + 7, y - 6));
            dc.DrawLine(antPen, new Point(x + rx * 0.8, y + 2.5), new Point(x + rx + 7, y + 6));
        }

        // Animated undulating flagellum tail
        var tailGeo = new StreamGeometry();
        using (var ctx = tailGeo.Open())
        {
            ctx.BeginFigure(new Point(x - rx * 0.8, y), false, false);
            ctx.QuadraticBezierTo(
                new Point(x - rx - 5, y + swimWave),
                new Point(x - rx - 12, y - swimWave * 0.6), true, false);
        }
        tailGeo.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(180, primary.R, primary.G, primary.B)), 2.0), tailGeo);

        // Side cilia / fins
        var finPen = new Pen(new SolidColorBrush(Color.FromArgb(150, core.R, core.G, core.B)), 1.5);
        dc.DrawLine(finPen, new Point(x, y - ry), new Point(x - 3, y - ry - 4));
        dc.DrawLine(finPen, new Point(x, y + ry), new Point(x - 3, y + ry + 4));

        // Translucent cell membrane body with radial gradient
        var bodyBrush = new RadialGradientBrush(
            Color.FromArgb(230, core.R, core.G, core.B),
            Color.FromArgb(190, primary.R, primary.G, primary.B));
        var rimPen = new Pen(new SolidColorBrush(isFocal ? Colors.White : core), isFocal ? 1.6 : 1.0);
        dc.DrawEllipse(bodyBrush, rimPen, new Point(x, y), rx, ry);

        // Internal stomach / energy nucleus
        byte glowAlpha = (byte)(90 + Math.Clamp(energyRatio, 0f, 1f) * 155);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(glowAlpha, 255, 255, 255)), null,
            new Point(x - 1.5, y), rx * 0.36, ry * 0.42);

        // Eyes & predator mandibles
        if (isPredator)
        {
            var mPen = new Pen(Brushes.White, 1.6);
            dc.DrawLine(mPen, new Point(x + rx - 1, y - 3), new Point(x + rx + 6, y - 1.2));
            dc.DrawLine(mPen, new Point(x + rx - 1, y + 3), new Point(x + rx + 6, y + 1.2));
        }
        dc.DrawEllipse(Brushes.White, null, new Point(x + rx * 0.56, y - ry * 0.44), 1.8, 1.8);
        dc.DrawEllipse(Brushes.White, null, new Point(x + rx * 0.56, y + ry * 0.44), 1.8, 1.8);
        dc.DrawEllipse(Brushes.Black, null, new Point(x + rx * 0.62, y - ry * 0.44), 0.8, 0.8);
        dc.DrawEllipse(Brushes.Black, null, new Point(x + rx * 0.62, y + ry * 0.44), 0.8, 0.8);

        dc.Pop();
    }

    private void RenderDodge(DrawingContext dc, DodgeEnvironment dodge, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.008);

        var arenaRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(new RadialGradientBrush(Color.FromRgb(16, 25, 45), Color.FromRgb(7, 11, 22)),
            BorderPen, arenaRect, 12, 12);
        dc.PushClip(new RectangleGeometry(arenaRect, 12, 12));

        // Subtle tactical grid
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(24, 148, 163, 184)), 1.0);
        for (int i = 1; i < 10; i++)
        {
            double p = i / 10.0 * size;
            dc.DrawLine(gridPen, new Point(offX + p, offY), new Point(offX + p, offY + size));
            dc.DrawLine(gridPen, new Point(offX, offY + p), new Point(offX + size, offY + p));
        }

        // Energy Orb
        double ox = offX + dodge.OrbX * size;
        double oy = offY + dodge.OrbY * size;
        double orbR = Math.Max(8, size * 0.018);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(45 + pulse * 40), 52, 211, 153)),
            null, new Point(ox, oy), orbR * 2.1, orbR * 2.1);
        dc.DrawEllipse(EmeraldBrush, new Pen(Brushes.White, 1.4), new Point(ox, oy), orbR, orbR);

        // Player motion trail
        for (int i = 1; i < dodge.Trail.Count; i++)
        {
            double alpha = (double)i / dodge.Trail.Count;
            var p1 = new Point(offX + dodge.Trail[i - 1].X * size, offY + dodge.Trail[i - 1].Y * size);
            var p2 = new Point(offX + dodge.Trail[i].X * size, offY + dodge.Trail[i].Y * size);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 140), 34, 211, 238)), 2.5), p1, p2);
        }

        // Incoming plasma bolts + velocity tails
        foreach (var b in dodge.Bolts)
        {
            double bx = offX + b.X * size;
            double by = offY + b.Y * size;
            double br = Math.Max(5.5, b.Radius * size);
            double tailX = bx - b.Vx * size * 2.4;
            double tailY = by - b.Vy * size * 2.4;

            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(140, 248, 113, 113)), 2.2),
                new Point(tailX, tailY), new Point(bx, by));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(65, 248, 113, 113)), null, new Point(bx, by), br * 1.7, br * 1.7);
            dc.DrawEllipse(CoralBrush, new Pen(Brushes.White, 1.0), new Point(bx, by), br, br);
        }

        // Player cyber-ship
        double px = offX + dodge.PlayerX * size;
        double py = offY + dodge.PlayerY * size;
        double pr = Math.Max(9, DodgeEnvironment.PlayerRadius * size);
        Brush shipBrush = dodge.HitByBolt ? CoralBrush : CyanGlow;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 34, 211, 238)), null, new Point(px, py), pr * 1.7, pr * 1.7);
        dc.DrawEllipse(shipBrush, new Pen(Brushes.White, 1.8), new Point(px, py), pr, pr);

        // Top HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(210, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 30), 7, 7);
        string hud = $"⚡ ORBS: {dodge.OrbsCollected} (Best: {dodge.BestOrbs})   |   BOLTS: {dodge.Bolts.Count}   |   STEP: {dodge.StepCount}/{DodgeEnvironment.MaxSteps}   |   {dodge.LastOutcomeSummary}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.2, Brushes.White, dpi);
        dc.DrawText(ft, new Point(offX + (size - ft.Width) / 2, offY + 16));

        dc.Pop();
    }

    private void RenderDrone(DrawingContext dc, DroneEnvironment drone, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.01);

        var arenaRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(7, 11, 24), Color.FromRgb(15, 23, 42), 90),
            BorderPen, arenaRect, 12, 12);
        dc.PushClip(new RectangleGeometry(arenaRect, 12, 12));

        var linePen = new Pen(new SolidColorBrush(Color.FromArgb(26, 56, 189, 248)), 1.0);
        for (int i = 0; i < 8; i++)
        {
            double ly = offY + (i + 1) / 9.0 * size;
            dc.DrawLine(linePen, new Point(offX, ly), new Point(offX + size, ly));
        }

        double gateW = 0.045 * size;
        foreach (var g in drone.Gates)
        {
            double gx = offX + g.X * size;
            double gapTop = offY + (g.GapCenterY - g.GapHalfHeight) * size;
            double gapBot = offY + (g.GapCenterY + g.GapHalfHeight) * size;

            var laserGlow = new SolidColorBrush(Color.FromArgb(65, 248, 113, 113));
            var pylonBrush = new LinearGradientBrush(Color.FromRgb(51, 65, 85), Color.FromRgb(15, 23, 42), 0);

            if (gapTop > offY)
            {
                dc.DrawRectangle(laserGlow, null, new Rect(gx - gateW * 0.65, offY, gateW * 1.3, gapTop - offY));
                dc.DrawRoundedRectangle(pylonBrush, new Pen(CoralBrush, 1.4),
                    new Rect(gx - gateW * 0.5, offY, gateW, gapTop - offY), 3, 3);
                dc.DrawEllipse(g.Passed ? EmeraldBrush : CoralBrush, null, new Point(gx, gapTop), 4.5, 4.5);
            }

            if (gapBot < offY + size)
            {
                dc.DrawRectangle(laserGlow, null, new Rect(gx - gateW * 0.65, gapBot, gateW * 1.3, offY + size - gapBot));
                dc.DrawRoundedRectangle(pylonBrush, new Pen(CoralBrush, 1.4),
                    new Rect(gx - gateW * 0.5, gapBot, gateW, offY + size - gapBot), 3, 3);
                dc.DrawEllipse(g.Passed ? EmeraldBrush : CoralBrush, null, new Point(gx, gapBot), 4.5, 4.5);
            }
        }

        for (int i = 1; i < drone.Trail.Count; i++)
        {
            double alpha = (double)i / drone.Trail.Count;
            var p1 = new Point(offX + drone.Trail[i - 1].X * size, offY + drone.Trail[i - 1].Y * size);
            var p2 = new Point(offX + drone.Trail[i].X * size, offY + drone.Trail[i].Y * size);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 160), 34, 211, 238)), 2.8), p1, p2);
        }

        double dx = offX + DroneEnvironment.DroneX * size;
        double dy = offY + drone.DroneY * size;
        double dr = Math.Max(11, DroneEnvironment.DroneRadius * size);
        double pitchDeg = Math.Clamp(drone.VelY * 750.0, -24.0, 24.0);

        dc.PushTransform(new RotateTransform(pitchDeg, dx, dy));

        if (drone.LastAction == 0)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(140, 251, 191, 36)), null,
                new Point(dx - dr * 0.25, dy + dr * 0.95), dr * 0.35, dr * (0.55 + pulse * 0.25));
        }

        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(148, 163, 184)), null,
            new Rect(dx - dr * 0.95, dy - dr * 0.72, dr * 0.75, 3.5), 1.5, 1.5);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(148, 163, 184)), null,
            new Rect(dx + dr * 0.20, dy - dr * 0.72, dr * 0.75, 3.5), 1.5, 1.5);

        Brush bodyBrush = drone.Crashed ? CoralBrush : CyanGlow;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(55, 34, 211, 238)), null, new Point(dx, dy), dr * 1.55, dr * 1.3);
        dc.DrawRoundedRectangle(bodyBrush, new Pen(Brushes.White, 1.6),
            new Rect(dx - dr * 0.85, dy - dr * 0.48, dr * 1.7, dr * 0.96), 5, 5);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(15, 23, 42)), new Pen(Brushes.White, 1.0),
            new Point(dx + dr * 0.35, dy), dr * 0.28, dr * 0.28);

        dc.Pop();

        var hudBg = new SolidColorBrush(Color.FromArgb(210, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 32), 7, 7);
        string hud = $"🛸 GATES: {drone.GatesCleared} (Best: {drone.BestGates})   |   STEP: {drone.StepCount}   |   {drone.LastOutcomeSummary}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi);
        dc.DrawText(ft, new Point(offX + (size - ft.Width) / 2, offY + 16));

        dc.Pop();
    }

    private void RenderLander(DrawingContext dc, LanderEnvironment lander, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.008);

        var skyRect = new Rect(offX, offY, size, size);
        var skyBrush = new LinearGradientBrush(Color.FromRgb(7, 11, 22), Color.FromRgb(17, 25, 44), 90);
        dc.DrawRoundedRectangle(skyBrush, BorderPen, skyRect, 12, 12);
        dc.PushClip(new RectangleGeometry(skyRect, 12, 12));

        // Deterministic starfield
        for (int i = 0; i < 42; i++)
        {
            double sx = offX + ((i * 197 + 41) % 997) / 997.0 * size;
            double sy = offY + ((i * 313 + 73) % 701) / 701.0 * (size * 0.72);
            byte alpha = (byte)(90 + (i * 37) % 140);
            double r = (i % 5 == 0) ? 1.6 : 1.0;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 226, 232, 240)), null, new Point(sx, sy), r, r);
        }

        // Lunar terrain polygon
        var terrainGeo = new StreamGeometry();
        using (var ctx = terrainGeo.Open())
        {
            int count = lander.TerrainHeights.Length;
            ctx.BeginFigure(new Point(offX, offY + size), true, true);
            for (int i = 0; i < count; i++)
            {
                double tx = offX + ((double)i / (count - 1)) * size;
                double ty = offY + lander.TerrainHeights[i] * size;
                ctx.LineTo(new Point(tx, ty), true, false);
            }
            ctx.LineTo(new Point(offX + size, offY + size), true, false);
        }
        terrainGeo.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(30, 41, 59)), new Pen(new SolidColorBrush(Color.FromRgb(71, 85, 105)), 1.5), terrainGeo);

        // Illuminated Landing Pad
        double padLeft = offX + (lander.PadX - LanderEnvironment.PadHalfWidth) * size;
        double padRight = offX + (lander.PadX + LanderEnvironment.PadHalfWidth) * size;
        double padY = offY + LanderEnvironment.PadY * size;
        double padW = padRight - padLeft;

        var padGlow = new SolidColorBrush(Color.FromArgb((byte)(35 + pulse * 35), 52, 211, 153));
        dc.DrawRectangle(padGlow, null, new Rect(padLeft, padY - 14, padW, 14));
        dc.DrawRoundedRectangle(EmeraldBrush, new Pen(Brushes.White, 1.0), new Rect(padLeft, padY - 4, padW, 5), 2, 2);
        dc.DrawEllipse(AmberBrush, null, new Point(padLeft + 2, padY - 6), 3.5, 3.5);
        dc.DrawEllipse(AmberBrush, null, new Point(padRight - 2, padY - 6), 3.5, 3.5);

        // Trajectory trail
        for (int i = 1; i < lander.Trail.Count; i++)
        {
            double alpha = (double)i / lander.Trail.Count;
            var p1 = new Point(offX + lander.Trail[i - 1].X * size, offY + lander.Trail[i - 1].Y * size);
            var p2 = new Point(offX + lander.Trail[i].X * size, offY + lander.Trail[i].Y * size);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 150), 34, 211, 238)), 2.0), p1, p2);
        }

        // Lander spacecraft
        double lx = offX + lander.X * size;
        double ly = offY + lander.Y * size;
        double shipR = Math.Max(11, size * 0.024);

        // 5 lower-180° raycast sensors every 45° (cyan=pad on 3 downward rays, amber/red/green=ground/obstacles)
        if (!lander.Landed && !lander.Crashed)
        {
            for (int r = 0; r < lander.LastRayHits.Length; r++)
            {
                var (hx, hy, prox, hitPad) = lander.LastRayHits[r];
                if (hx == 0f && hy == 0f) continue;
                var rayColor = hitPad
                    ? Color.FromArgb(200, 34, 211, 238)
                    : (prox > 0.55f
                        ? Color.FromArgb(180, 248, 113, 113)
                        : (prox > 0.15f ? Color.FromArgb(150, 251, 191, 36) : Color.FromArgb(75, 52, 211, 153)));
                var rayPen = new Pen(new SolidColorBrush(rayColor), (hitPad || prox > 0.15f) ? 1.5 : 1.0)
                {
                    DashStyle = DashStyles.Dash
                };
                var hitPt = new Point(offX + hx * size, offY + hy * size);
                dc.DrawLine(rayPen, new Point(lx, ly), hitPt);
                if (prox > 0f)
                    dc.DrawEllipse(new SolidColorBrush(rayColor), null, hitPt, hitPad ? 3.0 : 2.5, hitPad ? 3.0 : 2.5);
            }
        }

        dc.PushTransform(new RotateTransform(lander.Angle * 180.0 / Math.PI, lx, ly));

        // Main thruster flame
        if (lander.MainThrustActive)
        {
            double flameLen = shipR * (1.35 + pulse * 0.65);
            var flameGeo = new StreamGeometry();
            using (var fctx = flameGeo.Open())
            {
                fctx.BeginFigure(new Point(lx - shipR * 0.36, ly + shipR * 0.72), true, true);
                fctx.LineTo(new Point(lx, ly + shipR * 0.72 + flameLen), true, false);
                fctx.LineTo(new Point(lx + shipR * 0.36, ly + shipR * 0.72), true, false);
            }
            flameGeo.Freeze();
            dc.DrawGeometry(AmberBrush, new Pen(new SolidColorBrush(Color.FromRgb(249, 115, 22)), 1.2), flameGeo);
        }

        // RCS side thrusters
        if (lander.LeftRcsActive)
            dc.DrawEllipse(CyanGlow, null, new Point(lx - shipR * 0.95, ly - shipR * 0.25), 4.5, 2.5);
        if (lander.RightRcsActive)
            dc.DrawEllipse(CyanGlow, null, new Point(lx + shipR * 0.95, ly - shipR * 0.25), 4.5, 2.5);

        // Landing legs
        var legPen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 2.0);
        dc.DrawLine(legPen, new Point(lx - shipR * 0.55, ly + shipR * 0.45), new Point(lx - shipR * 0.95, ly + shipR * 1.0));
        dc.DrawLine(legPen, new Point(lx + shipR * 0.55, ly + shipR * 0.45), new Point(lx + shipR * 0.95, ly + shipR * 1.0));

        // Capsule body & cockpit
        Brush bodyBrush = lander.Crashed ? CoralBrush : (lander.Landed ? EmeraldBrush : CyanGlow);
        dc.DrawRoundedRectangle(bodyBrush, new Pen(Brushes.White, 1.5),
            new Rect(lx - shipR * 0.58, ly - shipR * 0.72, shipR * 1.16, shipR * 1.32), 4, 4);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(15, 23, 42)), new Pen(Brushes.White, 1.0),
            new Point(lx, ly - shipR * 0.22), shipR * 0.30, shipR * 0.26);

        dc.Pop();

        // Top Telemetry HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(210, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 44), 7, 7);

        double vyAbs = Math.Abs(lander.Vy);
        double vxAbs = Math.Abs(lander.Vx);
        double angDeg = lander.Angle * 180.0 / Math.PI;
        Brush speedBrush = (vyAbs <= LanderEnvironment.MaxSafeVy && vxAbs <= LanderEnvironment.MaxSafeVx) ? EmeraldBrush : AmberBrush;

        string telemetry = $"🚀 LANDINGS: {lander.LandingsCount}/{lander.AttemptsCount}   |   Vy: {lander.Vy:+0.00;-0.00}   Vx: {lander.Vx:+0.00;-0.00}   |   Angle: {angDeg:+0.0;-0.0}°   |   {lander.LastOutcomeSummary}";
        var ftHud = new FormattedText(telemetry, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, speedBrush, dpi);
        dc.DrawText(ftHud, new Point(offX + (size - ftHud.Width) / 2, offY + 13));

        // Fuel bar inside HUD
        double fuelW = Math.Min(180, size * 0.28);
        double fuelX = offX + (size - fuelW) / 2;
        dc.DrawRoundedRectangle(WallBrush, null, new Rect(fuelX, offY + 34, fuelW, 7), 3, 3);
        dc.DrawRoundedRectangle(lander.Fuel > 0.25f ? CyanGlow : CoralBrush, null,
            new Rect(fuelX, offY + 34, fuelW * Math.Clamp(lander.Fuel, 0, 1), 7), 3, 3);

        var ftFuel = new FormattedText($"FUEL {lander.Fuel * 100:F0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 8.5, Brushes.White, dpi);
        dc.DrawText(ftFuel, new Point(fuelX - ftFuel.Width - 8, offY + 32));

        dc.Pop();
    }

    private void RenderBattleRoyale(DrawingContext dc, BattleRoyaleEnvironment br, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Split view: Left = Arena (~66%), Right = Global Ranking Panel (~34%)
        double labW = Math.Clamp(w * 0.34, 290, 390);
        double arenaAreaW = w - labW - 14;
        double size = Math.Min(arenaAreaW - 12, h - 52);
        double offX = (arenaAreaW - size) / 2;
        double offY = 44 + ((h - 50) - size) / 2;

        // Top HUD bar
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(8, 8, w - 16, 30), 6, 6);
        int activeBots = br.ActiveBotCount;
        string modeTag = br.AllBotsUseNeuralNet ? $"{activeBots}× 103KNN" : $"1× 103KNN (R01) vs {activeBots - 1} Rivals";
        string hud = $"🤖 MATCH #{br.MatchNumber} [{modeTag}]  |  ALIVE: {br.AliveCount}/{activeBots}  |  ZONE: {br.ZoneRadius * 100:F0}%  |  WINNER: {br.LastWinner}";
        var hudFt = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.2, Brushes.White, dpi);
        dc.DrawText(hudFt, new Point(16, 15));

        // 1. Arena Floor + Tactical Grid + Shrinking Storm Ring
        var arenaRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(RoyaleStormFloor, BorderPen, arenaRect, 10, 10);

        double cx = offX + size * 0.5;
        double cy = offY + size * 0.5;
        double zr = br.ZoneRadius * size;
        dc.PushClip(new RectangleGeometry(arenaRect));

        // Subtle tactical grid across arena
        const int gridDivs = 10;
        for (int g = 1; g < gridDivs; g++)
        {
            double gx = offX + size * g / gridDivs;
            double gy = offY + size * g / gridDivs;
            dc.DrawLine(GridPen, new Point(gx, offY), new Point(gx, offY + size));
            dc.DrawLine(GridPen, new Point(offX, gy), new Point(offX + size, gy));
        }

        dc.DrawEllipse(RoyaleZoneFill, RoyaleZonePen, new Point(cx, cy), zr, zr);
        if (zr > 30)
        {
            dc.DrawEllipse(null, RoyaleRadarRingPen, new Point(cx, cy), zr * 0.55, zr * 0.55);
            dc.DrawLine(RoyaleRadarRingPen, new Point(cx - 10, cy), new Point(cx + 10, cy));
            dc.DrawLine(RoyaleRadarRingPen, new Point(cx, cy - 10), new Point(cx, cy + 10));
        }

        // 2. Loot Pickups (distinct tactical icons)
        foreach (var l in br.Loots)
        {
            double lx = offX + l.X * size;
            double ly = offY + l.Y * size;
            switch (l.Kind)
            {
                case RoyaleLootKind.Weapon:
                    dc.DrawEllipse(AmberBrush, RoyaleLootPen, new Point(lx, ly), 4.2, 4.2);
                    dc.DrawEllipse(Brushes.White, null, new Point(lx, ly), 1.4, 1.4);
                    break;
                case RoyaleLootKind.Shield:
                    dc.DrawEllipse(CyanGlow, RoyaleLootPen, new Point(lx, ly), 4.2, 4.2);
                    dc.DrawEllipse(null, RoyaleBotOutlinePen, new Point(lx, ly), 2.1, 2.1);
                    break;
                default:
                    dc.DrawRoundedRectangle(EmeraldBrush, RoyaleLootPen, new Rect(lx - 4.0, ly - 4.0, 8.0, 8.0), 2, 2);
                    dc.DrawLine(RoyaleMedkitCrossPen, new Point(lx - 2.3, ly), new Point(lx + 2.3, ly));
                    dc.DrawLine(RoyaleMedkitCrossPen, new Point(lx, ly - 2.3), new Point(lx, ly + 2.3));
                    break;
            }
        }

        // 3. Projectiles (directional energy bolts with tracer tail)
        foreach (var p in br.Projectiles)
        {
            double px = offX + p.X * size;
            double py = offY + p.Y * size;
            double tx = offX + (p.X - p.Vx * 2.4) * size;
            double ty = offY + (p.Y - p.Vy * 2.4) * size;
            bool isHeroShot = !br.AllBotsUseNeuralNet && p.OwnerId == 0;
            dc.DrawLine(isHeroShot ? RoyaleHeroBoltPen : RoyaleBoltTrailPen, new Point(tx, ty), new Point(px, py));
            dc.DrawEllipse(Brushes.White, null, new Point(px, py), 1.8, 1.8);
        }

        // 4. 30 Autonomous Robots (highlight R01 in 1-vs-29 mode)
        if (_cachedRoyaleHeroTag == null || Math.Abs(_cachedRoyaleHeroTagDpi - dpi) > 0.01)
        {
            _cachedRoyaleHeroTagDpi = dpi;
            _cachedRoyaleHeroTag = new FormattedText("R01", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 10.5, CyanGlow, dpi);
        }

        foreach (var b in br.Bots)
        {
            if (!b.Alive) continue;
            double bx = offX + b.X * size;
            double by = offY + b.Y * size;
            double cos = Math.Cos(b.Angle);
            double sin = Math.Sin(b.Angle);

            bool isSoleNeural = !br.AllBotsUseNeuralNet && b.Id == 0;
            double bodyR = isSoleNeural ? 6.8 : 5.6;

            if (isSoleNeural)
            {
                dc.DrawEllipse(null, RoyaleZonePen, new Point(bx, by), 11.5, 11.5);
                dc.DrawEllipse(null, RoyaleRadarRingPen, new Point(bx, by), 16.0, 16.0);
            }
            else if (b.Shield > 1f)
            {
                dc.DrawEllipse(null, RoyaleShieldPen, new Point(bx, by), bodyR + 2.4, bodyR + 2.4);
            }

            var botBrush = isSoleNeural
                ? CyanGlow
                : (!br.AllBotsUseNeuralNet
                    ? CoralBrush
                    : (b.WeaponTier >= 3 ? AmberBrush : (b.Shield > 10 ? CyanGlow : EmeraldBrush)));
            dc.DrawEllipse(botBrush, RoyaleBotOutlinePen, new Point(bx, by), bodyR, bodyR);
            dc.DrawEllipse(Brushes.White, null, new Point(bx, by), 1.6, 1.6);
            dc.DrawLine(RoyaleBotBarrelPen, new Point(bx + cos * 2.5, by + sin * 2.5), new Point(bx + cos * (bodyR + 3.8), by + sin * (bodyR + 3.8)));

            // HP + Shield bars
            dc.DrawRectangle(Brushes.Black, null, new Rect(bx - 7, by - bodyR - 5.5, 14, 2.5));
            dc.DrawRectangle(isSoleNeural ? CyanGlow : EmeraldBrush, null, new Rect(bx - 7, by - bodyR - 5.5, 14 * Math.Clamp(b.Hp / b.MaxHp, 0, 1), 2.5));
            if (b.Shield > 1f)
            {
                dc.DrawRectangle(CyanGlow, null, new Rect(bx - 7, by - bodyR - 2.6, 14 * Math.Clamp(b.Shield / 60f, 0, 1), 1.5));
            }
            if (isSoleNeural)
            {
                dc.DrawText(_cachedRoyaleHeroTag, new Point(bx - _cachedRoyaleHeroTag.Width / 2, by - bodyR - 17));
            }
        }
        dc.Pop();

        // 5. Right Panel: Finished Round Ranking & Overall Champions
        double labX = arenaAreaW + 6;
        double labY = 44;
        double labH = h - 52;
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(labX, labY, labW, labH), 8, 8);

        if (_cachedRoyaleRankTitle == null || _cachedRoyaleRankedMatch != br.LastRankedMatch ||
            _cachedRoyaleBotCount != br.ActiveBotCount ||
            _cachedRoyaleAllNeural != br.AllBotsUseNeuralNet || Math.Abs(_cachedRoyaleDpi - dpi) > 0.01)
        {
            _cachedRoyaleRankedMatch = br.LastRankedMatch;
            _cachedRoyaleBotCount = br.ActiveBotCount;
            _cachedRoyaleAllNeural = br.AllBotsUseNeuralNet;
            _cachedRoyaleDpi = dpi;
            string rankTitle = br.LastRankedMatch > 0
                ? $"🏆 GLOBAL ({br.LastRoundRanking.Count} PLAYERS, {br.LastRankedMatch} RDS)"
                : $"🏆 GLOBAL ({br.ActiveBotCount} PLAYERS, 0 RDS)";
            _cachedRoyaleRankTitle = new FormattedText(rankTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 11.2, AmberBrush, dpi);

            _cachedRoyaleRowTexts.Clear();
            int showCap = br.LastRoundRanking.Count;
            double rowFontSize = showCap > 15 ? 8.8 : 9.8;
            for (int i = 0; i < showCap; i++)
            {
                var entry = br.LastRoundRanking[i];
                bool isHeroRow = !br.AllBotsUseNeuralNet && entry.Tag == "R01";
                var rankBrush = isHeroRow
                    ? CyanGlow
                    : entry.Rank switch
                    {
                        1 => AmberBrush,
                        2 => CyanGlow,
                        3 => EmeraldBrush,
                        _ => Brushes.White
                    };
                string medal = entry.Rank switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => $"#{entry.Rank}" };
                string heroMark = isHeroRow ? "★" : "";
                string rowTxt = showCap > 15
                    ? $"{medal,-3}{heroMark}{entry.Tag} {entry.TotalScore}p W{entry.TotalWins} K{entry.TotalKills}"
                    : $"{medal,-3}{heroMark}{entry.Tag}  Pts:{entry.TotalScore}  W:{entry.TotalWins}  K:{entry.TotalKills}  Ø#{entry.AvgRank:F1}";
                _cachedRoyaleRowTexts.Add(new FormattedText(rowTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    HudFont, rowFontSize, rankBrush, dpi));
            }

            _cachedRoyaleHistTitle = new FormattedText("📜 CHAMPIONS HISTORY", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 10.5, CyanGlow, dpi);
            _cachedRoyaleHistTexts.Clear();
            for (int i = 0; i < Math.Min(3, br.SurvivorLog.Count); i++)
            {
                _cachedRoyaleHistTexts.Add(new FormattedText(br.SurvivorLog[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    HudFont, 9.5, RoyaleHistTextBrush, dpi));
            }
        }

        dc.DrawText(_cachedRoyaleRankTitle, new Point(labX + 10, labY + 8));

        if (br.LastRoundRanking.Count == 0)
        {
            var waitFt = new FormattedText("Cumulative ranking will appear\nafter the first round finishes.",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.0, RoyaleWaitTextBrush, dpi);
            dc.DrawText(waitFt, new Point(labX + 12, labY + 40));
            return;
        }

        int showCount = _cachedRoyaleRowTexts.Count;
        int cols = showCount > 15 ? 2 : 1;
        int rowsPerCol = (int)Math.Ceiling(showCount / (double)cols);
        double rowH = Math.Max(15.5, Math.Min(23.0, (labH - 98) / Math.Max(1, rowsPerCol)));
        double colW = (labW - 16 - (cols - 1) * 6) / cols;

        for (int i = 0; i < showCount; i++)
        {
            int col = i / rowsPerCol;
            int row = i % rowsPerCol;
            double x = labX + 8 + col * (colW + 6);
            double y = labY + 30 + row * rowH;
            var rowRect = new Rect(x, y, colW, rowH - 2.0);
            var entry = br.LastRoundRanking[i];
            bool isHeroRow = !br.AllBotsUseNeuralNet && entry.Tag == "R01";
            var bg = isHeroRow ? RoyaleRowHeroBg : (entry.Rank == 1 ? RoyaleRowTopBg : RoyaleRowBg);
            dc.DrawRoundedRectangle(bg, isHeroRow ? RoyaleZonePen : null, rowRect, 3, 3);
            dc.DrawText(_cachedRoyaleRowTexts[i], new Point(rowRect.X + 4, rowRect.Y + 1.5));
        }

        // Overall History Log at bottom of Ranking Panel
        double histY = labY + 36 + rowsPerCol * rowH;
        if (_cachedRoyaleHistTitle != null && histY + 22 < labY + labH)
        {
            dc.DrawText(_cachedRoyaleHistTitle, new Point(labX + 10, histY));
            for (int i = 0; i < _cachedRoyaleHistTexts.Count; i++)
            {
                double lineY = histY + 16 + i * 14.5;
                if (lineY + 14 > labY + labH) break;
                dc.DrawText(_cachedRoyaleHistTexts[i], new Point(labX + 10, lineY));
            }
        }
    }

    private void RenderInfiltrator(DrawingContext dc, InfiltratorEnvironment inf, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.006);

        // 1. Dark Stealth Facility Floor
        var floorBrush = new RadialGradientBrush(Color.FromRgb(20, 29, 46), Color.FromRgb(8, 12, 22));
        dc.DrawRoundedRectangle(floorBrush, BorderPen, new Rect(offX, offY, size, size), 10, 10);

        // Subtle metallic floor grid
        for (int i = 1; i < 10; i++)
        {
            double p = size * i / 10.0;
            dc.DrawLine(GridPen, new Point(offX + p, offY), new Point(offX + p, offY + size));
            dc.DrawLine(GridPen, new Point(offX, offY + p), new Point(offX + size, offY + p));
        }

        // Snapshot collections once per frame so background training resets cannot race with UI enumeration
        var pillars = inf.Pillars;
        var cameras = inf.Cameras;
        var guards = inf.Guards;

        // 2. Sweeping Red Vision Cones (raycasted against pillars so they never pass through obstacles)
        foreach (var c in cameras)
            DrawVisionCone(dc, pillars, offX, offY, size, c.X, c.Y, c.CurrentAngle, 0.46, c.Range);

        foreach (var g in guards)
            DrawVisionCone(dc, pillars, offX, offY, size, g.X, g.Y, g.Angle, 0.46, g.Range);

        // 3. 2.5D Metallic Cover Pillars
        var shadowBrush = new SolidColorBrush(Color.FromArgb(145, 0, 0, 0));
        var pillarBrush = new LinearGradientBrush(Color.FromRgb(56, 70, 96), Color.FromRgb(26, 34, 50), 45);
        foreach (var p in pillars)
        {
            var r = new Rect(offX + p.X * size, offY + p.Y * size, p.W * size, p.H * size);
            dc.DrawRoundedRectangle(shadowBrush, null, new Rect(r.X + 6, r.Y + 8, r.Width, r.Height), 4, 4);
            dc.DrawRoundedRectangle(pillarBrush, new Pen(new SolidColorBrush(Color.FromRgb(100, 116, 139)), 1.3), r, 4, 4);
        }

        // 4. Objective Extraction Terminal
        double gx = offX + inf.GoalX * size;
        double gy = offY + inf.GoalY * size;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(50 + pulse * 40), 52, 211, 153)), null, new Point(gx, gy), 20, 20);
        dc.DrawRoundedRectangle(EmeraldBrush, new Pen(Brushes.White, 1.5), new Rect(gx - 10, gy - 10, 20, 20), 4, 4);
        var goalFt = new FormattedText("TARGET", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 8.5, EmeraldBrush, dpi);
        dc.DrawText(goalFt, new Point(gx - goalFt.Width / 2, gy + 13));

        // 5. Security Cameras & Patrol Guards
        foreach (var c in cameras)
        {
            double cx = offX + c.X * size;
            double cy = offY + c.Y * size;
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(226, 232, 240)), new Pen(CoralBrush, 1.5), new Point(cx, cy), 6, 6);
            dc.DrawEllipse(CoralBrush, null, new Point(cx, cy), 2.5, 2.5);
        }

        double proxRad = inf.GuardProximityRadius * size;
        var proxFillBrush = new SolidColorBrush(Color.FromArgb(22, 244, 63, 94));
        var proxDashedPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 244, 63, 94)), 1.1)
        {
            DashStyle = new DashStyle(new double[] { 3, 3 }, 0)
        };

        foreach (var g in guards)
        {
            double x = offX + g.X * size;
            double y = offY + g.Y * size;

            // Guard Physical Proximity Zone (Cannot be breached!)
            dc.DrawEllipse(proxFillBrush, proxDashedPen, new Point(x, y), proxRad, proxRad);

            // Guard Bot Body & Heading Indicator
            dc.PushTransform(new RotateTransform(g.Angle * 180.0 / Math.PI, x, y));
            dc.DrawEllipse(CoralBrush, new Pen(Brushes.White, 1.2), new Point(x, y), 7.5, 7.5);
            dc.DrawLine(new Pen(Brushes.White, 2.0), new Point(x + 3, y), new Point(x + 10, y));
            dc.Pop();
        }

        // 6. Stealth Infiltrator Robot
        double px = offX + inf.PlayerX * size;
        double py = offY + inf.PlayerY * size;
        double pr = inf.IsCrouching ? 6.5 : 8.0;
        dc.DrawEllipse(shadowBrush, null, new Point(px + 2, py + 4), pr, pr * 0.8);
        dc.PushTransform(new RotateTransform(inf.PlayerAngle * 180.0 / Math.PI, px, py));
        dc.DrawEllipse(inf.IsCrouching ? new SolidColorBrush(Color.FromRgb(14, 116, 144)) : CyanGlow,
            new Pen(Brushes.White, 1.5), new Point(px, py), pr, pr);
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(px + 2, py - 2.5, 4, 5), 1, 1);
        dc.Pop();

        // 7. Stealth HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 10, size - 20, 28), 6, 6);

        bool showOutcomeBanner = inf.DefeatBannerCountdown > 0;
        if (showOutcomeBanner) inf.DefeatBannerCountdown--;

        bool isDefeat = showOutcomeBanner && !inf.LastMissionWasSuccess;
        bool isSuccess = showOutcomeBanner && inf.LastMissionWasSuccess;

        Brush statusColor = isDefeat ? CoralBrush : EmeraldBrush;
        string statusText = isDefeat ? "ALERT" : (isSuccess ? "CLEAR" : "STEALTH");

        dc.DrawRoundedRectangle(statusColor, null, new Rect(offX + 18, offY + 20, 7, 7), 3.5, 3.5);
        var statusLbl = new FormattedText(statusText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, statusColor, dpi);
        dc.DrawText(statusLbl, new Point(offX + 30, offY + 16));

        string clearText = inf.TotalCompletedMissions > 0
            ? $"{inf.MissionsCleared}/{inf.TotalCompletedMissions} ({(inf.MissionsCleared * 100.0 / inf.TotalCompletedMissions):F1}%)"
            : $"{inf.MissionsCleared}";

        string hud;
        Brush hudTextBrush = Brushes.White;
        if (showOutcomeBanner)
        {
            hud = $"[MISSION #{Math.Max(1, inf.MissionNumber - 1)}]  {inf.LastDefeatReason.ToUpperInvariant()}";
            hudTextBrush = isDefeat ? CoralBrush : EmeraldBrush;
        }
        else
        {
            string stepsLabel = inf.MaxSteps.HasValue ? $"STEPS: {inf.StepCount}/{inf.MaxSteps.Value}" : $"STEPS: {inf.StepCount}";
            string memStatus = inf.MemoryGuardTrace > 0.18f
                ? $"MEM: GUARD TRACE {inf.MemoryGuardTrace * 100:F0}%"
                : (inf.MemoryThreatFlux > 0.60f ? "MEM: CONE APPROACHING ▲" : (inf.MemoryThreatFlux < 0.40f ? "MEM: CONE RECEDING ▼" : stepsLabel));
            hud = $"MISSION #{inf.MissionNumber}   |   CLEAR: {clearText}   |   {memStatus}";
        }

        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, hudTextBrush, dpi);
        dc.DrawText(ft, new Point(offX + 88, offY + 16));
    }

    private static void DrawVisionCone(DrawingContext dc, IReadOnlyList<ObstacleRect> pillars,
        double offX, double offY, double size, float ox, float oy, double angleRad, double halfFov, float rangeNorm)
    {
        const int rayCount = 24;
        const int steps = 16;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(offX + ox * size, offY + oy * size), true, true);
            for (int r = 0; r <= rayCount; r++)
            {
                double a = angleRad - halfFov + (2.0 * halfFov * r / rayCount);
                float cos = (float)Math.Cos(a);
                float sin = (float)Math.Sin(a);
                float hitDist = rangeNorm;

                for (int s = 1; s <= steps; s++)
                {
                    float d = rangeNorm * s / steps;
                    float px = ox + cos * d;
                    float py = oy + sin * d;
                    if (px <= 0.02f || px >= 0.98f || py <= 0.02f || py >= 0.98f)
                    {
                        hitDist = d;
                        break;
                    }
                    bool hitPillar = false;
                    foreach (var p in pillars)
                    {
                        if (px >= p.X && px <= p.X + p.W && py >= p.Y && py <= p.Y + p.H)
                        {
                            hitPillar = true;
                            break;
                        }
                    }
                    if (hitPillar)
                    {
                        hitDist = d;
                        break;
                    }
                }

                ctx.LineTo(new Point(offX + (ox + cos * hitDist) * size, offY + (oy + sin * hitDist) * size), true, false);
            }
        }
        geo.Freeze();

        var coneBrush = new RadialGradientBrush(
            Color.FromArgb(95, 239, 68, 68),
            Color.FromArgb(15, 239, 68, 68));
        dc.DrawGeometry(coneBrush, new Pen(new SolidColorBrush(Color.FromArgb(120, 248, 113, 113)), 1.0), geo);
    }

    private void RenderPulse(DrawingContext dc, PulseEnvironment env, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var res = env.LastResult;

        double hudH = 38;
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(12, 10, w - 24, hudH), 8, 8);
        string accTxt = env.LastEvalK3 > 0 ? $"{env.LastEvalK3 * 100:F1}%" : $"{env.Core.RollingAccuracyK3 * 100:F1}%";
        string k1Txt = env.LastEvalK1 > 0 ? $"{env.LastEvalK1 * 100:F1}%" : $"{env.Core.RollingAccuracyK1 * 100:F1}%";
        string shufTxt = env.LastEvalShuffle > 0 ? $"{env.LastEvalShuffle * 100:F1}%" : "—";
        string hudText = $"103KNN.Temporal K=3  |  ACC: {accTxt}  |  K=1: {k1Txt}  |  SHUFFLE: {shufTxt}  |  SCORE: {env.TotalWins}/{env.TotalRounds}  |  SILENCE: {env.Core.LastSilenceSynOps} SynOps";
        dc.DrawText(new FormattedText(hudText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.5, CyanGlow, dpi), new Point(24, 21));

        if (res == null || res.IsSilence)
        {
            var silTxt = new FormattedText("🔇 SILENCE — 0 SynOps (Lazy state sleeping)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 20, new SolidColorBrush(Color.FromRgb(167, 139, 250)), dpi);
            dc.DrawText(silTxt, new Point((w - silTxt.Width) / 2, h / 2 - 14));
            var sub = new FormattedText($"Last silence pass: {env.Core.LastSilenceLatencyUs:F2} µs", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 12.5, RoyaleHistTextBrush, dpi);
            dc.DrawText(sub, new Point((w - sub.Width) / 2, h / 2 + 18));
            return;
        }

        double leftX = 86;
        double rightX = Math.Max(leftX + 180, w - 265);
        double laneTop = 98;
        double laneH = Math.Max(60, (h - 155) / 3.0);
        Color[] laneCols = { Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(244, 114, 182) };
        string[] laneNames = { "PULSE A", "PULSE B", "PULSE C" };

        // Draw emitter lanes (channels 1, 2, 3)
        for (int i = 0; i < 3; i++)
        {
            double y = laneTop + i * laneH + laneH / 2;
            var col = laneCols[i];
            var colBrush = new SolidColorBrush(col);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(65, col.R, col.G, col.B)), 2.0) { DashStyle = DashStyles.Dash }, new Point(leftX, y), new Point(rightX, y));
            dc.DrawEllipse(colBrush, RoyaleLootPen, new Point(leftX, y), 14, 14);
            var lbl = new FormattedText(laneNames[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, colBrush, dpi);
            dc.DrawText(lbl, new Point(18, y - 7));
        }

        // Time progress vertical scanner bar
        float prog = env.WaveProgress;
        double scanX = leftX + prog * (rightX - leftX);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(95, 56, 189, 248)), 1.5), new Point(scanX, laneTop), new Point(scanX, laneTop + laneH * 3));

        // Traveling pulses mapped by exact arrival timestamp
        float dur = env.Core.DurationSeconds;
        foreach (var ev in res.Events)
        {
            if (ev.Source is < 1 or > 3) continue;
            int idx = ev.Source - 1;
            double y = laneTop + idx * laneH + laneH / 2;
            float arrivalFrac = Math.Clamp(ev.Timestamp / dur, 0f, 1f);
            double orbX = leftX + (1f - arrivalFrac + prog) * (rightX - leftX);
            if (orbX > rightX + 8) orbX = rightX;
            if (orbX < leftX) continue;

            var col = laneCols[idx];
            DrawRadialGlow(dc, new Point(orbX, y), 24, col, 0.50);
            dc.DrawEllipse(new SolidColorBrush(col), RoyaleLootPen, new Point(orbX, y), 11, 11);
            var tTxt = new FormattedText($"{ev.Timestamp * 1000:F0}ms", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.5, Brushes.White, dpi);
            dc.DrawText(tTxt, new Point(orbX - tTxt.Width / 2, y - 26));
        }

        // Draw the 4 Shield Gates on the right
        double gateX = rightX + 26;
        double gateW = w - gateX - 20;
        double gateTop = 88;
        double gateH = Math.Max(46, (h - 132) / 4.0);
        for (int g = 0; g < 4; g++)
        {
            double gy = gateTop + g * gateH + 4;
            double gh = gateH - 10;
            bool isTarget = res.GameClass == g;
            bool isPred = res.PredictedK3 == g;
            float prob = res.ProbsK3[g];

            Color borderCol = env.IsImpactFlash
                ? (isTarget && isPred ? Color.FromRgb(52, 211, 153) : isTarget ? Color.FromRgb(56, 189, 248) : isPred ? Color.FromRgb(248, 113, 113) : Color.FromRgb(51, 65, 85))
                : (isPred ? Color.FromRgb(251, 191, 36) : Color.FromRgb(51, 65, 85));

            var fill = new SolidColorBrush(Color.FromArgb((byte)(35 + prob * 115), borderCol.R, borderCol.G, borderCol.B));
            dc.DrawRoundedRectangle(fill, new Pen(new SolidColorBrush(borderCol), isPred || (env.IsImpactFlash && isTarget) ? 2.8 : 1.2), new Rect(gateX, gy, gateW, gh), 7, 7);

            string tag = $"{(isTarget && env.IsImpactFlash ? "★ " : "")}{env.ActionLabels[g]}";
            dc.DrawText(new FormattedText(tag, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11, Brushes.White, dpi), new Point(gateX + 10, gy + 8));

            string pStr = $"K=3: {prob * 100:F0}%  {(isPred ? "◀ SHIELD" : "")}";
            dc.DrawText(new FormattedText(pStr, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, isPred ? AmberBrush : RoyaleHistTextBrush, dpi), new Point(gateX + 10, gy + 26));
        }

        // Bottom clear explanation banner
        string status = env.IsImpactFlash
            ? (env.LastWaveWon
                ? $"✓ SHIELD BLOCKED! True = {env.ActionLabels[res.GameClass]}  |  K=3 predicted {env.ActionLabels[res.PredictedK3]}"
                : $"✗ MISSED! True = {env.ActionLabels[res.GameClass]}  |  K=3 predicted {env.ActionLabels[res.PredictedK3]}")
            : $"Incoming pulses (same 3 orbs, same 500 ms window) — watch ORDER & EARLY/LATE timing...";
        var sBrush = env.IsImpactFlash ? (env.LastWaveWon ? EmeraldBrush : CoralBrush) : RoyaleHistTextBrush;
        dc.DrawText(new FormattedText(status, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 12.5, sBrush, dpi), new Point(22, h - 30));
    }

    private void RenderSonar(DrawingContext dc, SonarEnvironment env, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var res = env.LastResult;

        double hudH = 38;
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(12, 10, w - 24, hudH), 8, 8);
        string accTxt = env.LastEvalK3 > 0 ? $"{env.LastEvalK3 * 100:F1}%" : $"{env.Core.RollingAccuracyK3 * 100:F1}%";
        string k1Txt = env.LastEvalK1 > 0 ? $"{env.LastEvalK1 * 100:F1}%" : $"{env.Core.RollingAccuracyK1 * 100:F1}%";
        string shufTxt = env.LastEvalShuffle > 0 ? $"{env.LastEvalShuffle * 100:F1}%" : "—";
        string hudText = $"103KNN.Temporal K=3  |  ACC: {accTxt}  |  K=1: {k1Txt}  |  SHUFFLE: {shufTxt}  |  SCORE: {env.TotalWins}/{env.TotalRounds}  |  SILENCE: {env.Core.LastSilenceSynOps} SynOps";
        dc.DrawText(new FormattedText(hudText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.5, CyanGlow, dpi), new Point(24, 21));

        double cx = w * 0.42;
        double cy = h * 0.53;
        double maxR = Math.Max(60, Math.Min(w * 0.36, h * 0.38));

        // Radar concentric rings & crosshairs
        for (int rIdx = 1; rIdx <= 3; rIdx++)
        {
            double rr = maxR * rIdx / 3.0;
            dc.DrawEllipse(null, RoyaleRadarRingPen, new Point(cx, cy), rr, rr);
        }
        dc.DrawLine(RoyaleRadarRingPen, new Point(cx - maxR, cy), new Point(cx + maxR, cy));
        dc.DrawLine(RoyaleRadarRingPen, new Point(cx, cy - maxR), new Point(cx, cy + maxR));

        // Sweeping radar beam
        double sweepRad = env.RadarAngleDeg * Math.PI / 180.0;
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(180, 52, 211, 153)), 2.2),
            new Point(cx, cy), new Point(cx + Math.Cos(sweepRad) * maxR, cy + Math.Sin(sweepRad) * maxR));

        // Center submarine icon
        DrawRadialGlow(dc, new Point(cx, cy), 22, Color.FromRgb(34, 211, 238), 0.35);
        dc.DrawEllipse(CyanGlow, RoyaleLootPen, new Point(cx, cy), 10, 10);
        dc.DrawText(new FormattedText("SUB", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9, Brushes.White, dpi), new Point(cx - 11, cy + 13));

        // 4 hydrophone buoys: N (1), E (2), S (3), W (4)
        var buoys = new (int Ch, string Name, double Deg)[] { (1, "N", -90), (2, "E", 0), (3, "S", 90), (4, "W", 180) };
        float tNow = env.WaveProgress * env.Core.DurationSeconds;
        foreach (var (ch, name, deg) in buoys)
        {
            double a = deg * Math.PI / 180.0;
            double bx = cx + Math.Cos(a) * (maxR * 0.94);
            double by = cy + Math.Sin(a) * (maxR * 0.94);

            bool active = false;
            if (res != null && !res.IsSilence)
            {
                foreach (var ev in res.Events)
                    if (ev.Source == ch && MathF.Abs(tNow - ev.Timestamp) < 0.09f)
                        active = true;
            }
            if (active)
                DrawRadialGlow(dc, new Point(bx, by), 28, Color.FromRgb(251, 191, 36), 0.65);

            dc.DrawEllipse(active ? AmberBrush : new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                new Pen(active ? Brushes.White : CyanGlow, 1.4), new Point(bx, by), active ? 10 : 7, active ? 10 : 7);
            dc.DrawText(new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11, active ? AmberBrush : CyanGlow, dpi),
                new Point(cx + Math.Cos(a) * (maxR + 18) - 5, cy + Math.Sin(a) * (maxR + 18) - 7));
        }

        if (res == null || res.IsSilence)
        {
            var silTxt = new FormattedText("🔇 SILENCE — 0 SynOps (0 µs work)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 16, new SolidColorBrush(Color.FromRgb(167, 139, 250)), dpi);
            dc.DrawText(silTxt, new Point(cx - silTxt.Width / 2, cy - maxR - 30));
            return;
        }

        // Animated target trajectory matching class (CW/CCW & Approach/Retreat)
        bool retreat = res.GameClass is 1 or 3;
        bool ccw = res.GameClass is 2 or 3;
        float p = env.WaveProgress;
        double targetAngle = (ccw ? (180 - p * 270) : (-90 + p * 270)) * Math.PI / 180.0;
        double targetR = maxR * (retreat ? (0.28 + 0.62 * p) : (0.90 - 0.62 * p));
        double tx = cx + Math.Cos(targetAngle) * targetR;
        double ty = cy + Math.Sin(targetAngle) * targetR;
        Color tCol = env.IsImpactFlash ? (env.LastWaveWon ? Color.FromRgb(52, 211, 153) : Color.FromRgb(248, 113, 113)) : Color.FromRgb(244, 114, 182);
        DrawRadialGlow(dc, new Point(tx, ty), 26, tCol, 0.60);
        dc.DrawEllipse(new SolidColorBrush(tCol), RoyaleLootPen, new Point(tx, ty), 9, 9);
        string arrowHint = retreat ? "OUT ↗" : "IN ↘";
        dc.DrawText(new FormattedText(arrowHint, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, new SolidColorBrush(tCol), dpi), new Point(tx + 12, ty - 7));

        // Right-side maneuver prediction panel
        double px = cx + maxR + 52;
        double pw = Math.Max(140, w - px - 18);
        double py = 86;
        double ph = Math.Max(46, (h - 140) / 4.0);
        for (int i = 0; i < 4; i++)
        {
            double gy = py + i * ph + 4;
            double gh = ph - 10;
            bool isTarget = res.GameClass == i;
            bool isPred = res.PredictedK3 == i;
            float prob = res.ProbsK3[i];
            Color bc = env.IsImpactFlash
                ? (isTarget && isPred ? Color.FromRgb(52, 211, 153) : isTarget ? Color.FromRgb(56, 189, 248) : isPred ? Color.FromRgb(248, 113, 113) : Color.FromRgb(51, 65, 85))
                : (isPred ? Color.FromRgb(251, 191, 36) : Color.FromRgb(51, 65, 85));
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(35 + prob * 115), bc.R, bc.G, bc.B)),
                new Pen(new SolidColorBrush(bc), isPred || (env.IsImpactFlash && isTarget) ? 2.6 : 1.2), new Rect(px, gy, pw, gh), 7, 7);
            dc.DrawText(new FormattedText($"{(isTarget && env.IsImpactFlash ? "★ " : "")}{env.ActionLabels[i]}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.8, Brushes.White, dpi), new Point(px + 10, gy + 7));
            dc.DrawText(new FormattedText($"K=3: {prob * 100:F0}%  |  K=1: {res.ProbsK1[i] * 100:F0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.8, isPred ? AmberBrush : RoyaleHistTextBrush, dpi), new Point(px + 10, gy + 25));
        }

        string status = env.IsImpactFlash
            ? (env.LastWaveWon
                ? $"✓ INTERCEPTED! True = {env.ActionLabels[res.GameClass]}  |  K=3 predicted {env.ActionLabels[res.PredictedK3]}"
                : $"✗ MISSED! True = {env.ActionLabels[res.GameClass]}  |  K=3 predicted {env.ActionLabels[res.PredictedK3]}")
            : $"Watch the N/E/S/W buoys flash & the target move ({(ccw ? "CCW" : "CW")}, {(retreat ? "retreating" : "approaching")})...";
        dc.DrawText(new FormattedText(status, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 12.5,
            env.IsImpactFlash ? (env.LastWaveWon ? EmeraldBrush : CoralBrush) : RoyaleHistTextBrush, dpi), new Point(22, h - 30));
    }

    private void RenderGate(DrawingContext dc, NeuroGateEnvironment env, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var res = env.LastResult;

        // Scrolling starfield background
        var starBrush = new SolidColorBrush(Color.FromArgb(145, 226, 232, 240));
        for (int s = 0; s < 28; s++)
        {
            double speed = 0.5 + (s % 4) * 0.45;
            double sx = w - ((env.ScrollOffset * speed + s * 197.3) % Math.Max(w, 1));
            double sy = 56 + ((s * 83.7) % Math.Max(h - 90, 40));
            double sr = (s % 3 == 0) ? 1.8 : 1.1;
            dc.DrawEllipse(starBrush, null, new Point(sx, sy), sr, sr);
        }

        // Top HUD bar
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(12, 10, w - 24, 36), 8, 8);
        string accTxt = env.LastEvalK3 > 0 ? $"{env.LastEvalK3 * 100:F1}%" : $"{env.Core.RollingAccuracyK3 * 100:F1}%";
        string k1Txt = env.LastEvalK1 > 0 ? $"{env.LastEvalK1 * 100:F1}%" : $"{env.Core.RollingAccuracyK1 * 100:F1}%";
        string shufTxt = env.LastEvalShuffle > 0 ? $"{env.LastEvalShuffle * 100:F1}%" : "—";
        string hud = $"🚀 NeuroGate  |  K=3 ACC: {accTxt}  |  K=1: {k1Txt}  |  SHUFFLE: {shufTxt}  |  SCORE: {env.TotalWins}/{env.TotalRounds}  |  SILENCE: {env.Core.LastSilenceSynOps} SynOps";
        dc.DrawText(new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.2, CyanGlow, dpi), new Point(22, 20));

        // 3 Warning Beacon Lights (TOP / MID / BOT) so player immediately sees the flash pattern
        double playTop = 104;
        double playBottom = h - 42;
        double playH = Math.Max(120, playBottom - playTop);
        float tNow = env.WaveProgress * env.Core.DurationSeconds;
        string[] bNames = { "TOP", "MID", "BOT" };
        Color[] bCols = { Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(244, 114, 182) };
        double beaconStartX = w * 0.5 - 132;
        for (int b = 0; b < 3; b++)
        {
            bool lit = false;
            if (res != null && !res.IsSilence)
            {
                foreach (var ev in res.Events)
                    if (ev.Source == b + 1 && MathF.Abs(tNow - ev.Timestamp) < 0.085f)
                        lit = true;
            }
            double bx = beaconStartX + b * 108;
            double by = 74;
            if (lit) DrawRadialGlow(dc, new Point(bx, by), 30, bCols[b], 0.72);
            dc.DrawEllipse(lit ? new SolidColorBrush(bCols[b]) : new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                new Pen(new SolidColorBrush(bCols[b]), 2.0), new Point(bx, by), lit ? 13 : 10, lit ? 13 : 10);
            dc.DrawText(new FormattedText(bNames[b], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, lit ? Brushes.White : RoyaleHistTextBrush, dpi),
                new Point(bx + 18, by - 7));
        }

        // Hero spaceship on left
        double shipX = 110;
        double shipY = playTop + env.ShipY * playH;
        // Thruster flame
        var flame = new StreamGeometry();
        using (var ctx = flame.Open())
        {
            double flick = 14 + (env.WaveFrame % 4) * 4;
            ctx.BeginFigure(new Point(shipX - 18, shipY - 7), true, true);
            ctx.LineTo(new Point(shipX - 18 - flick, shipY), true, false);
            ctx.LineTo(new Point(shipX - 18, shipY + 7), true, false);
        }
        dc.DrawGeometry(AmberBrush, null, flame);
        // Ship hull
        var hull = new StreamGeometry();
        using (var ctx = hull.Open())
        {
            ctx.BeginFigure(new Point(shipX + 24, shipY), true, true);
            ctx.LineTo(new Point(shipX - 18, shipY - 15), true, false);
            ctx.LineTo(new Point(shipX - 10, shipY), true, false);
            ctx.LineTo(new Point(shipX - 18, shipY + 15), true, false);
        }
        Color shipCol = env.IsImpactFlash
            ? (env.LastWaveWon ? Color.FromRgb(52, 211, 153) : Color.FromRgb(248, 113, 113))
            : Color.FromRgb(34, 211, 238);
        DrawRadialGlow(dc, new Point(shipX, shipY), 32, shipCol, env.IsImpactFlash ? 0.65 : 0.30);
        dc.DrawGeometry(new SolidColorBrush(shipCol), RoyaleLootPen, hull);

        if (res == null || res.IsSilence)
        {
            var silTxt = new FormattedText("🔇 CRUISE SILENCE — 0 SynOps (CPU sleeping)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 18, new SolidColorBrush(Color.FromRgb(167, 139, 250)), dpi);
            dc.DrawText(silTxt, new Point((w - silTxt.Width) / 2, playTop + playH / 2 - 12));
            return;
        }

        // Approaching 4-door laser wall
        double wallX = w - 135 - env.WaveProgress * (w - 135 - (shipX + 46));
        double doorH = playH / 4.0;
        for (int d = 0; d < 4; d++)
        {
            double dy = playTop + d * doorH + 5;
            double dh = doorH - 10;
            bool isSafe = res.GameClass == d;
            bool isPred = res.PredictedK3 == d;

            if (env.IsImpactFlash && isSafe)
            {
                // Open safe gate!
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(65, 52, 211, 153)),
                    new Pen(EmeraldBrush, 3.0), new Rect(wallX, dy, 26, dh), 6, 6);
                dc.DrawText(new FormattedText("OPEN", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, EmeraldBrush, dpi),
                    new Point(wallX + 34, dy + dh / 2 - 7));
            }
            else
            {
                Color barCol = env.IsImpactFlash
                    ? Color.FromRgb(248, 113, 113)
                    : (isPred ? Color.FromRgb(251, 191, 36) : Color.FromRgb(71, 85, 105));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(env.IsImpactFlash ? (byte)110 : (byte)65, barCol.R, barCol.G, barCol.B)),
                    new Pen(new SolidColorBrush(barCol), isPred ? 2.5 : 1.3), new Rect(wallX, dy, 24, dh), 5, 5);
                dc.DrawText(new FormattedText($"D{d + 1}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi),
                    new Point(wallX + 32, dy + dh / 2 - 7));
            }

            if (isPred && !env.IsImpactFlash)
            {
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(80, 251, 191, 36)), 1.5) { DashStyle = DashStyles.Dash },
                    new Point(shipX + 26, shipY), new Point(wallX, dy + dh / 2));
            }
        }

        // Bottom status strip
        string status = env.IsImpactFlash
            ? (env.LastWaveWon
                ? $"✓ SAFE PASSAGE!  Door {res.GameClass + 1} opened — {env.ActionLabels[res.GameClass]}"
                : $"✗ LASER HIT!  Ship chose Door {res.PredictedK3 + 1}, open was Door {res.GameClass + 1} ({env.ActionLabels[res.GameClass]})")
            : "Watch the 3 beacon flashes (TOP/MID/BOT order + early/late) — ship aims for the safe door!";
        dc.DrawText(new FormattedText(status, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 12.2,
            env.IsImpactFlash ? (env.LastWaveWon ? EmeraldBrush : CoralBrush) : RoyaleHistTextBrush, dpi), new Point(22, h - 29));
    }

    private void RenderMeteor(DrawingContext dc, NeuroMeteorEnvironment env, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var res = env.LastResult;

        // Parallax starfield
        var starDim = new SolidColorBrush(Color.FromArgb(120, 203, 213, 225));
        var starBright = new SolidColorBrush(Color.FromArgb(200, 226, 232, 240));
        for (int s = 0; s < 36; s++)
        {
            double speed = 0.6 + (s % 4) * 0.55;
            double sx = w - ((env.ScrollOffset * speed + s * 173.1) % Math.Max(w, 1));
            double sy = 56 + ((s * 67.3) % Math.Max(h - 90, 40));
            double sr = (s % 3 == 0) ? 2.0 : 1.1;
            dc.DrawEllipse(s % 2 == 0 ? starBright : starDim, null, new Point(sx, sy), sr, sr);
        }

        // Top HUD
        dc.DrawRoundedRectangle(RoyaleHudBg, BorderPen, new Rect(12, 10, w - 24, 36), 8, 8);
        string accTxt = env.LastEvalK3 > 0 ? $"{env.LastEvalK3 * 100:F1}%" : $"{env.Core.RollingAccuracyK3 * 100:F1}%";
        string k1Txt = env.LastEvalK1 > 0 ? $"{env.LastEvalK1 * 100:F1}%" : $"{env.Core.RollingAccuracyK1 * 100:F1}%";
        string shufTxt = env.LastEvalShuffle > 0 ? $"{env.LastEvalShuffle * 100:F1}%" : "—";
        string hud = $"☄ NeuroMeteor  |  K=3 ACC: {accTxt}  |  K=1: {k1Txt}  |  SHUFFLE: {shufTxt}  |  DODGED: {env.TotalWins}/{env.TotalRounds}  |  SILENCE: {env.Core.LastSilenceSynOps} SynOps";
        dc.DrawText(new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11.2, CyanGlow, dpi), new Point(22, 20));

        // 4 free-space 2D safe shelter pockets (no rigid horizontal lines!)
        double playTop = 98;
        double playBottom = h - 40;
        double playH = Math.Max(140, playBottom - playTop);
        for (int z = 0; z < 4; z++)
        {
            var sz = NeuroMeteorEnvironment.GetSafeZone(z);
            double zx = sz.X * w;
            double zy = playTop + sz.Y * playH;
            bool isSafe = res != null && !res.IsSilence && res.GameClass == z;
            bool isPred = res != null && !res.IsSilence && res.PredictedK3 == z;

            Color ringCol = env.IsImpactFlash
                ? (isSafe ? Color.FromRgb(52, 211, 153) : isPred ? Color.FromRgb(248, 113, 113) : Color.FromRgb(71, 85, 105))
                : (isPred ? Color.FromRgb(251, 191, 36) : Color.FromRgb(51, 65, 85));

            dc.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(env.IsImpactFlash && isSafe ? (byte)55 : (byte)20, ringCol.R, ringCol.G, ringCol.B)),
                new Pen(new SolidColorBrush(ringCol), (isPred || (env.IsImpactFlash && isSafe)) ? 2.2 : 1.0) { DashStyle = DashStyles.Dash },
                new Point(zx, zy), 28, 28);
            string zLbl = env.IsImpactFlash && isSafe ? $"SAFE {z + 1}" : $"Z{z + 1}";
            dc.DrawText(new FormattedText(zLbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.5,
                new SolidColorBrush(ringCol), dpi), new Point(zx - 15, zy + 31));
        }

        // 3 Radar Beacons at top (TOP / MID / BOT)
        float tNow = env.WaveProgress * env.Core.DurationSeconds;
        string[] bNames = { "TOP", "MID", "BOT" };
        Color[] bCols = { Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(244, 114, 182) };
        double bx0 = w * 0.5 - 132;
        for (int b = 0; b < 3; b++)
        {
            bool lit = false;
            if (res != null && !res.IsSilence)
            {
                foreach (var ev in res.Events)
                    if (ev.Source == b + 1 && MathF.Abs(tNow - ev.Timestamp) < 0.085f)
                        lit = true;
            }
            double bx = bx0 + b * 108;
            double by = 72;
            if (lit) DrawRadialGlow(dc, new Point(bx, by), 28, bCols[b], 0.72);
            dc.DrawEllipse(lit ? new SolidColorBrush(bCols[b]) : new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                new Pen(new SolidColorBrush(bCols[b]), 2.0), new Point(bx, by), lit ? 13 : 10, lit ? 13 : 10);
            dc.DrawText(new FormattedText(bNames[b], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, lit ? Brushes.White : RoyaleHistTextBrush, dpi),
                new Point(bx + 18, by - 7));
        }

        // Free-moving 2D starfighter
        double shipX = env.ShipX * w;
        double shipY = playTop + env.ShipY * playH;
        var flame = new StreamGeometry();
        using (var ctx = flame.Open())
        {
            double fl = 16 + (env.WaveFrame % 4) * 5;
            ctx.BeginFigure(new Point(shipX - 18, shipY - 7), true, true);
            ctx.LineTo(new Point(shipX - 18 - fl, shipY), true, false);
            ctx.LineTo(new Point(shipX - 18, shipY + 7), true, false);
        }
        dc.DrawGeometry(AmberBrush, null, flame);

        if (env.LaserActive && res != null && !res.IsSilence)
            dc.DrawLine(new Pen(CyanGlow, 2.8), new Point(shipX + 24, shipY), new Point(w - 20, shipY));

        var hull = new StreamGeometry();
        using (var ctx = hull.Open())
        {
            ctx.BeginFigure(new Point(shipX + 24, shipY), true, true);
            ctx.LineTo(new Point(shipX - 16, shipY - 15), true, false);
            ctx.LineTo(new Point(shipX - 8, shipY), true, false);
            ctx.LineTo(new Point(shipX - 16, shipY + 15), true, false);
        }
        Color shipCol = env.IsImpactFlash
            ? (env.LastWaveWon ? Color.FromRgb(52, 211, 153) : Color.FromRgb(248, 113, 113))
            : Color.FromRgb(34, 211, 238);
        DrawRadialGlow(dc, new Point(shipX, shipY), 32, shipCol, env.IsImpactFlash ? 0.72 : 0.32);
        dc.DrawGeometry(new SolidColorBrush(shipCol), RoyaleLootPen, hull);

        if (res == null || res.IsSilence)
        {
            var silTxt = new FormattedText("🔇 QUIET SECTOR — 0 SynOps (Next meteor shower incoming…)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 16.5, new SolidColorBrush(Color.FromRgb(167, 139, 250)), dpi);
            dc.DrawText(silTxt, new Point((w - silTxt.Width) / 2, playTop + playH / 2 - 11));
            return;
        }

        // Free-roaming diagonal spinning meteors with comet tails aligned to their actual velocity vector!
        foreach (var m in env.Meteors)
        {
            float t = env.WaveFrame - m.DelayFrames;
            if (t < 0f) continue;
            double mx = (m.StartX + m.VelX * t) * w;
            double my = playTop + (m.StartY + m.VelY * t) * playH;
            if (mx < -90 || mx > w + 90 || my < playTop - 90 || my > playBottom + 90) continue;

            // Direction unit vector opposite velocity for fiery tail
            double vx = m.VelX * w;
            double vy = m.VelY * playH;
            double len = Math.Max(Math.Sqrt(vx * vx + vy * vy), 1e-3);
            double ux = -vx / len;
            double uy = -vy / len;
            double px = -uy;
            double py = ux;
            double tailLen = m.Radius * 3.8;

            var tail = new StreamGeometry();
            using (var ctx = tail.Open())
            {
                ctx.BeginFigure(new Point(mx + px * (m.Radius * 0.75), my + py * (m.Radius * 0.75)), true, true);
                ctx.LineTo(new Point(mx + ux * tailLen, my + uy * tailLen), true, false);
                ctx.LineTo(new Point(mx - px * (m.Radius * 0.75), my - py * (m.Radius * 0.75)), true, false);
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(145, 249, 115, 22)), null, tail);
            DrawRadialGlow(dc, new Point(mx, my), m.Radius * 1.45, Color.FromRgb(239, 68, 68), 0.52);

            double rot = m.InitialAngle + t * m.SpinSpeed;
            var rock = new StreamGeometry();
            using (var ctx = rock.Open())
            {
                for (int v = 0; v < 7; v++)
                {
                    double a = rot + v * (Math.PI * 2.0 / 7.0);
                    double rad = m.Radius * ((v % 2 == 0) ? 1.05 : 0.72);
                    var pt = new Point(mx + Math.Cos(a) * rad, my + Math.Sin(a) * rad);
                    if (v == 0) ctx.BeginFigure(pt, true, true);
                    else ctx.LineTo(pt, true, false);
                }
            }
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(120, 53, 15)), new Pen(AmberBrush, 1.5), rock);
        }

        string status = env.IsImpactFlash
            ? (env.LastWaveWon
                ? $"✓ DODGED!  Safe Zone {res.GameClass + 1} — {env.ActionLabels[res.GameClass]}"
                : $"✗ METEOR HIT!  Ship went to Zone {res.PredictedK3 + 1}, Safe was Zone {res.GameClass + 1}")
            : "Read the 3 radar flashes (TOP/MID/BOT) — fly into the clear safe pocket!";
        dc.DrawText(new FormattedText(status, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 12.2,
            env.IsImpactFlash ? (env.LastWaveWon ? EmeraldBrush : CoralBrush) : RoyaleHistTextBrush, dpi), new Point(22, h - 29));
    }

    private void RenderTemporalLander(DrawingContext dc, TemporalLanderEnvironment env, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.008);
        var res = env.LastResult;

        var skyRect = new Rect(offX, offY, size, size);
        var skyBrush = new LinearGradientBrush(Color.FromRgb(7, 11, 22), Color.FromRgb(17, 25, 44), 90);
        dc.DrawRoundedRectangle(skyBrush, BorderPen, skyRect, 12, 12);
        dc.PushClip(new RectangleGeometry(skyRect, 12, 12));

        // Deterministic starfield (matches classic NeuroLander)
        for (int i = 0; i < 42; i++)
        {
            double sx = offX + ((i * 197 + 41) % 997) / 997.0 * size;
            double sy = offY + ((i * 313 + 73) % 701) / 701.0 * (size * 0.72);
            byte alpha = (byte)(90 + (i * 37) % 140);
            double r = (i % 5 == 0) ? 1.6 : 1.0;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 226, 232, 240)), null, new Point(sx, sy), r, r);
        }

        // Procedural lunar terrain polygon (matches classic NeuroLander)
        var terrainGeo = new StreamGeometry();
        using (var ctx = terrainGeo.Open())
        {
            int count = env.TerrainHeights.Length;
            ctx.BeginFigure(new Point(offX, offY + size), true, true);
            for (int i = 0; i < count; i++)
            {
                double tx = offX + ((double)i / (count - 1)) * size;
                double ty = offY + env.TerrainHeights[i] * size;
                ctx.LineTo(new Point(tx, ty), true, false);
            }
            ctx.LineTo(new Point(offX + size, offY + size), true, false);
        }
        terrainGeo.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(30, 41, 59)), new Pen(new SolidColorBrush(Color.FromRgb(71, 85, 105)), 1.5), terrainGeo);

        // Illuminated Landing Pad with beacon lights
        double padLeft = offX + (env.PadX - TemporalLanderEnvironment.PadHalfWidth) * size;
        double padRight = offX + (env.PadX + TemporalLanderEnvironment.PadHalfWidth) * size;
        double padY = offY + TemporalLanderEnvironment.PadY * size;
        double padW = padRight - padLeft;

        Color padRgb = env.Crashed ? Color.FromRgb(248, 113, 113) : Color.FromRgb(52, 211, 153);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(35 + pulse * 35), padRgb.R, padRgb.G, padRgb.B)), null, new Rect(padLeft, padY - 14, padW, 14));
        dc.DrawRoundedRectangle(new SolidColorBrush(padRgb), new Pen(Brushes.White, 1.0), new Rect(padLeft, padY - 4, padW, 5), 2, 2);
        dc.DrawEllipse(AmberBrush, null, new Point(padLeft + 2, padY - 6), 3.5, 3.5);
        dc.DrawEllipse(AmberBrush, null, new Point(padRight - 2, padY - 6), 3.5, 3.5);

        // Trajectory trail
        for (int i = 1; i < env.Trail.Count; i++)
        {
            double alpha = (double)i / env.Trail.Count;
            var p1 = new Point(offX + env.Trail[i - 1].X * size, offY + env.Trail[i - 1].Y * size);
            var p2 = new Point(offX + env.Trail[i].X * size, offY + env.Trail[i].Y * size);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 150), 34, 211, 238)), 2.0), p1, p2);
        }

        double lx = offX + env.RocketX * size;
        double ly = offY + env.RocketY * size;
        double shipR = Math.Max(11, size * 0.024);

        // 5 lower-180° raycast sensors (exact same style as classic NeuroLander!)
        if (!env.Landed && !env.Crashed)
        {
            for (int r = 0; r < env.LastRayHits.Length; r++)
            {
                var (hx, hy, prox, hitPad) = env.LastRayHits[r];
                if (hx == 0f && hy == 0f) continue;
                var rayColor = hitPad
                    ? Color.FromArgb(200, 34, 211, 238)
                    : (prox > 0.55f
                        ? Color.FromArgb(180, 248, 113, 113)
                        : (prox > 0.15f ? Color.FromArgb(150, 251, 191, 36) : Color.FromArgb(75, 52, 211, 153)));
                var rayPen = new Pen(new SolidColorBrush(rayColor), (hitPad || prox > 0.15f) ? 1.5 : 1.0)
                {
                    DashStyle = DashStyles.Dash
                };
                var hitPt = new Point(offX + hx * size, offY + hy * size);
                dc.DrawLine(rayPen, new Point(lx, ly), hitPt);
                if (prox > 0f)
                    dc.DrawEllipse(new SolidColorBrush(rayColor), null, hitPt, hitPad ? 3.0 : 2.5, hitPad ? 3.0 : 2.5);
            }
        }

        // Rocket capsule with tilt, flame, RCS, and landing legs
        dc.PushTransform(new RotateTransform(env.RocketTiltDeg, lx, ly));
        if (env.MainFlame > 0.05f && !env.Landed && !env.Crashed)
        {
            double flameLen = shipR * (1.2 + env.MainFlame * 0.7 + pulse * 0.45);
            var flameGeo = new StreamGeometry();
            using (var fctx = flameGeo.Open())
            {
                fctx.BeginFigure(new Point(lx - shipR * 0.36, ly + shipR * 0.72), true, true);
                fctx.LineTo(new Point(lx, ly + shipR * 0.72 + flameLen), true, false);
                fctx.LineTo(new Point(lx + shipR * 0.36, ly + shipR * 0.72), true, false);
            }
            flameGeo.Freeze();
            dc.DrawGeometry(AmberBrush, new Pen(new SolidColorBrush(Color.FromRgb(249, 115, 22)), 1.2), flameGeo);
        }
        if (env.SideThrusterDir > 0.1f && !env.Landed && !env.Crashed)
            dc.DrawEllipse(CyanGlow, null, new Point(lx + shipR * 0.95, ly - shipR * 0.25), 5.0, 2.5);
        if (env.SideThrusterDir < -0.1f && !env.Landed && !env.Crashed)
            dc.DrawEllipse(CyanGlow, null, new Point(lx - shipR * 0.95, ly - shipR * 0.25), 5.0, 2.5);

        var legPen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 2.0);
        dc.DrawLine(legPen, new Point(lx - shipR * 0.55, ly + shipR * 0.45), new Point(lx - shipR * 0.95, ly + shipR * 1.0));
        dc.DrawLine(legPen, new Point(lx + shipR * 0.55, ly + shipR * 0.45), new Point(lx + shipR * 0.95, ly + shipR * 1.0));

        Brush bodyBrush = env.Crashed ? CoralBrush : (env.Landed ? EmeraldBrush : CyanGlow);
        dc.DrawRoundedRectangle(bodyBrush, new Pen(Brushes.White, 1.5),
            new Rect(lx - shipR * 0.58, ly - shipR * 0.72, shipR * 1.16, shipR * 1.32), 4, 4);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(15, 23, 42)), new Pen(Brushes.White, 1.0),
            new Point(lx, ly - shipR * 0.22), shipR * 0.30, shipR * 0.26);
        dc.Pop();

        if (env.Crashed)
        {
            DrawRadialGlow(dc, new Point(lx, ly), shipR * 3.0, Color.FromRgb(239, 68, 68), 0.75);
            DrawRadialGlow(dc, new Point(lx, ly), shipR * 1.6, Color.FromRgb(251, 191, 36), 0.85);
        }
        else if (env.Landed)
        {
            DrawRadialGlow(dc, new Point(lx, padY - 2), shipR * 2.6, Color.FromRgb(52, 211, 153), 0.55);
        }

        // Top Telemetry HUD (matches classic NeuroLander + Temporal KPIs)
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 46), 7, 7);
        string accTxt = env.LastEvalK3 > 0 ? $"{env.LastEvalK3 * 100:F1}%" : $"{env.Core.RollingAccuracyK3 * 100:F1}%";
        string shufTxt = env.LastEvalShuffle > 0 ? $"{env.LastEvalShuffle * 100:F1}%" : "—";
        string telemetry = $"🛬 LANDED: {env.TotalWins}/{env.TotalRounds}   |   Vy: {env.Vy:+0.00;-0.00}  Vx: {env.Vx:+0.00;-0.00}   |   K=3: {accTxt}  SHUF: {shufTxt}   |   {env.LastOutcomeSummary}";
        var ftHud = new FormattedText(telemetry, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.6, env.Crashed ? CoralBrush : EmeraldBrush, dpi);
        dc.DrawText(ftHud, new Point(offX + (size - ftHud.Width) / 2, offY + 13));

        double fuelW = Math.Min(160, size * 0.25);
        double fuelX = offX + (size - fuelW) / 2;
        dc.DrawRoundedRectangle(WallBrush, null, new Rect(fuelX, offY + 34, fuelW, 7), 3, 3);
        dc.DrawRoundedRectangle(env.Fuel > 0.25f ? CyanGlow : CoralBrush, null, new Rect(fuelX, offY + 34, fuelW * Math.Clamp(env.Fuel, 0, 1), 7), 3, 3);
        var ftFuel = new FormattedText($"FUEL {env.Fuel * 100:F0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 8.5, Brushes.White, dpi);
        dc.DrawText(ftFuel, new Point(fuelX - ftFuel.Width - 8, offY + 32));

        // 3 small telemetry pulse beacons (ALT / DRIFT / VEL) directly below HUD
        float tNow = Math.Clamp(env.WaveFrame / (float)TemporalLanderEnvironment.DecisionFrame, 0f, 1f) * env.Core.DurationSeconds;
        string[] bNames = { "ALT", "DRIFT", "VEL" };
        Color[] bCols = { Color.FromRgb(52, 211, 153), Color.FromRgb(251, 191, 36), Color.FromRgb(244, 114, 182) };
        double bx0 = offX + size * 0.5 - 102;
        for (int b = 0; b < 3; b++)
        {
            bool lit = false;
            if (res != null && !res.IsSilence)
                foreach (var ev in res.Events)
                    if (ev.Source == b + 1 && MathF.Abs(tNow - ev.Timestamp) < 0.085f)
                        lit = true;
            double bx = bx0 + b * 88;
            double by = offY + 70;
            if (lit) DrawRadialGlow(dc, new Point(bx, by), 20, bCols[b], 0.7);
            dc.DrawEllipse(lit ? new SolidColorBrush(bCols[b]) : new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                new Pen(new SolidColorBrush(bCols[b]), 1.6), new Point(bx, by), lit ? 9 : 7, lit ? 9 : 7);
            dc.DrawText(new FormattedText(bNames[b], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.0, lit ? Brushes.White : RoyaleHistTextBrush, dpi),
                new Point(bx + 12, by - 6));
        }

        if (env.IsSilenceWave)
        {
            var silTxt = new FormattedText("🔇 QUIET FREE-FALL — 0 SynOps", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 14, new SolidColorBrush(Color.FromRgb(167, 139, 250)), dpi);
            dc.DrawText(silTxt, new Point(offX + (size - silTxt.Width) / 2, offY + size * 0.44));
        }

        dc.Pop();
    }
}
