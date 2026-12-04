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
    }

    public void BindEnvironment(IGameEnvironment env)
    {
        _env = env;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 10 || h <= 10) return;

        dc.DrawRoundedRectangle(ArenaBg, BorderPen, new Rect(0, 0, w, h), 10, 10);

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
            case SurvivalEnvironment survival:
                RenderSurvival(dc, survival, w, h);
                break;
            case EcosystemEnvironment eco:
                RenderEcosystem(dc, eco, w, h);
                break;
            case ConquestEnvironment conquest:
                RenderConquest(dc, conquest, w, h);
                break;
            case TowerEnvironment tower:
                RenderTower(dc, tower, w, h);
                break;
            case ArenaEnvironment arena:
                RenderArena(dc, arena, w, h);
                break;
            case BattleRoyaleEnvironment royale:
                RenderBattleRoyale(dc, royale, w, h);
                break;
            case InfiltratorEnvironment infiltrator:
                RenderInfiltrator(dc, infiltrator, w, h);
                break;
        }
    }

    private void RenderPong(DrawingContext dc, PongEnvironment pong, double w, double h)
    {
        dc.DrawLine(CenterLinePen, new Point(w / 2, 12), new Point(w / 2, h - 12));

        double paddleW = 12;
        double paddleH = pong.PaddleHeight * h;

        // Left paddle (Human / Sparring Bot)
        double leftY = pong.LeftPaddleY * h - paddleH / 2;
        dc.DrawRoundedRectangle(EmeraldBrush, null, new Rect(w * 0.04, leftY, paddleW, paddleH), 4, 4);

        // Right paddle (103KNN AI)
        double rightY = pong.RightPaddleY * h - paddleH / 2;
        dc.DrawRoundedRectangle(CyanGlow, null, new Rect(w * 0.96 - paddleW, rightY, paddleW, paddleH), 4, 4);

        // Estimated impact reticle when ball is approaching AI
        if (pong.BallVx > 0)
        {
            double estY = pong.EstimateImpactY() * h;
            dc.DrawEllipse(null, SensorPen, new Point(w * 0.94, estY), 6, 6);
        }

        // Ball
        double bx = pong.BallX * w;
        double by = pong.BallY * h;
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
        double cellW = size / snake.GridWidth;
        double cellH = size / snake.GridHeight;

        // Grid
        for (int i = 0; i <= snake.GridWidth; i++)
            dc.DrawLine(GridPen, new Point(offX + i * cellW, offY), new Point(offX + i * cellW, offY + size));
        for (int j = 0; j <= snake.GridHeight; j++)
            dc.DrawLine(GridPen, new Point(offX, offY + j * cellH), new Point(offX + size, offY + j * cellH));

        // Food
        var fx = offX + (snake.Food.X + 0.5) * cellW;
        var fy = offY + (snake.Food.Y + 0.5) * cellH;
        dc.DrawEllipse(CoralBrush, null, new Point(fx, fy), cellW * 0.36, cellH * 0.36);

        // Snake body
        for (int i = snake.Body.Count - 1; i >= 0; i--)
        {
            var seg = snake.Body[i];
            var rect = new Rect(offX + seg.X * cellW + 1.5, offY + seg.Y * cellH + 1.5, cellW - 3, cellH - 3);
            dc.DrawRoundedRectangle(i == 0 ? CyanGlow : EmeraldBrush, null, rect, 4, 4);
        }

        // Draw 3 obstacle sensor rays from head
        if (snake.Body.Count > 0)
        {
            var head = snake.Body[0];
            var state = snake.GetState();
            double hx = offX + (head.X + 0.5) * cellW;
            double hy = offY + (head.Y + 0.5) * cellH;
            int[] dirs = { snake.Direction, (snake.Direction + 3) % 4, (snake.Direction + 1) % 4 };
            int[] dx = { 0, 1, 0, -1 };
            int[] dy = { -1, 0, 1, 0 };

            for (int r = 0; r < 3; r++)
            {
                double distCells = state[r] * snake.GridWidth;
                double ex = hx + dx[dirs[r]] * distCells * cellW * 0.5;
                double ey = hy + dy[dirs[r]] * distCells * cellH * 0.5;
                dc.DrawLine(SensorPen, new Point(hx, hy), new Point(ex, ey));
            }
        }
    }

    private void RenderMaze(DrawingContext dc, MazeEnvironment maze, double w, double h)
    {
        double size = Math.Min(w, h) - 24;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double cellW = size / maze.Width;
        double cellH = size / maze.Height;

        for (int x = 0; x < maze.Width; x++)
        {
            for (int y = 0; y < maze.Height; y++)
            {
                if (maze.Walls[x, y])
                {
                    dc.DrawRectangle(WallBrush, null, new Rect(offX + x * cellW, offY + y * cellH, cellW + 0.5, cellH + 0.5));
                }
            }
        }

        // Exit beacon
        dc.DrawRoundedRectangle(EmeraldBrush, null,
            new Rect(offX + maze.ExitX * cellW + 3, offY + maze.ExitY * cellH + 3, cellW - 6, cellH - 6), 4, 4);

        // Agent
        double ax = offX + (maze.AgentX + 0.5) * cellW;
        double ay = offY + (maze.AgentY + 0.5) * cellH;
        dc.DrawEllipse(CyanGlow, null, new Point(ax, ay), cellW * 0.34, cellH * 0.34);

        // Direction indicator
        int[] dx = { 0, 1, 0, -1 };
        int[] dy = { -1, 0, 1, 0 };
        dc.DrawLine(SensorPen, new Point(ax, ay),
            new Point(ax + dx[maze.AgentDir] * cellW * 0.55, ay + dy[maze.AgentDir] * cellH * 0.55));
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
            var outerPen = new Pen(new SolidColorBrush(Color.FromRgb(51, 65, 85)), roadPx + 6)
            {
                LineJoin = PenLineJoin.Round
            };
            var roadPen = new Pen(new SolidColorBrush(Color.FromRgb(22, 30, 46)), roadPx)
            {
                LineJoin = PenLineJoin.Round
            };
            dc.DrawGeometry(null, outerPen, trackGeo);
            dc.DrawGeometry(null, roadPen, trackGeo);
            dc.DrawGeometry(null, CenterLinePen, trackGeo);

            // Start/Finish marker
            var s0 = racer.Waypoints[0];
            var s1 = racer.Waypoints[1];
            double ang = Math.Atan2(s1.Y - s0.Y, s1.X - s0.X) + Math.PI / 2;
            double sx = offX + s0.X * size;
            double sy = offY + s0.Y * size;
            double halfRoad = roadPx * 0.48;
            dc.DrawLine(new Pen(EmeraldBrush, 3.0),
                new Point(sx - Math.Cos(ang) * halfRoad, sy - Math.Sin(ang) * halfRoad),
                new Point(sx + Math.Cos(ang) * halfRoad, sy + Math.Sin(ang) * halfRoad));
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

        // 5 Ray prediction sensors on AI car (shown only when ShowPredictionDetails is enabled)
        if (ShowPredictionDetails)
        {
            double cx = offX + racer.CarX * size;
            double cy = offY + racer.CarY * size;
            float[] rayAngles = { -60f, -30f, 0f, 30f, 60f };
            for (int i = 0; i < 5; i++)
            {
                double rad = racer.CarAngle + rayAngles[i] * (Math.PI / 180.0);
                double dist = racer.LastRayDistances[i] * size;
                double ex = cx + Math.Cos(rad) * dist;
                double ey = cy + Math.Sin(rad) * dist;
                dc.DrawLine(SensorPen, new Point(cx, cy), new Point(ex, ey));
                dc.DrawEllipse(AmberBrush, null, new Point(ex, ey), 2.8, 2.8);
            }
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Render all 3 competing cars with distinct colors & status badges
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

            dc.PushTransform(new RotateTransform(car.Angle * 180.0 / Math.PI, rx, ry));
            dc.DrawRoundedRectangle(bodyBrush, new Pen(Brushes.White, car.IsAiAgent ? 1.4 : 0.8),
                new Rect(rx - 10, ry - 6, 20, 12), 3, 3);
            dc.DrawRectangle(Brushes.White, null, new Rect(rx - 7, ry - 1.2, 12, 2.4));
            dc.DrawRectangle(Brushes.White, null, new Rect(rx + 6, ry - 4.2, 3, 2.2));
            dc.DrawRectangle(Brushes.White, null, new Rect(rx + 6, ry + 2.0, 3, 2.2));
            dc.Pop();

            string badge = car.IsEliminated ? "OUT" : (car.FinishedLap ? "GOAL" : $"{car.Position}");
            Brush badgeBrush = car.IsEliminated ? CoralBrush : (car.FinishedLap ? EmeraldBrush : Brushes.White);
            var badgeFt = new FormattedText(badge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.0, badgeBrush, dpi);
            dc.DrawText(badgeFt, new Point(rx - badgeFt.Width / 2, ry - 19));
        }

        // Render Collision Sparks
        foreach (var sp in racer.Sparks)
        {
            double sx = offX + sp.X * size;
            double sy = offY + sp.Y * size;
            double sr = 4.0 + (10 - sp.TicksLeft) * 0.8;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(sp.TicksLeft * 25), 251, 191, 36)),
                new Pen(Brushes.White, 1.0), new Point(sx, sy), sr, sr);
        }

        // Race HUD Banner
        var hudBg = new SolidColorBrush(Color.FromArgb(205, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 26), 6, 6);
        string lapStr = racer.LastLapSteps > 0 ? $"{racer.LastLapSteps}s" : "--";
        string bestLapStr = racer.BestLapSteps > 0 ? $"{racer.BestLapSteps}s" : "--";
        static string CarTag(RacerCar c) => c.IsEliminated ? "OUT" : (c.FinishedLap ? "GOAL" : $"{c.TrackProgress * 100:F0}%");
        string standings = racer.Cars.Count >= 3
            ? $"CYAN: {CarTag(racer.Cars[0])}  RED: {CarTag(racer.Cars[1])}  AMBER: {CarTag(racer.Cars[2])}"
            : $"LAP: {racer.LapsCompleted}";
        string raceHud = $"POS: {racer.AiPosition}/3   |   {standings}   |   LAST: {lapStr}   |   BEST: {bestLapStr}";
        var hudFt = new FormattedText(raceHud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi);
        dc.DrawText(hudFt, new Point(offX + 20, offY + 13));

        // Championship Ranking Panel (placed in the empty left margin outside the track when space allows)
        if (racer.Cars.Count >= 3)
        {
            var ranked = new List<RacerCar>(racer.Cars);
            ranked.Sort((a, b) => b.TotalPoints.CompareTo(a.TotalPoints));

            double panelW = 190;
            double panelH = 74;
            double panelX = offX >= panelW + 18 ? offX - panelW - 10 : offX + 10;
            double panelY = offX >= panelW + 18 ? offY + 8 : offY + 40;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(205, 10, 16, 28)), BorderPen,
                new Rect(panelX, panelY, panelW, panelH), 6, 6);

            var titleFt = new FormattedText("🏆 CHAMPIONSHIP RANKING", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.5, AmberBrush, dpi);
            dc.DrawText(titleFt, new Point(panelX + 8, panelY + 5));

            for (int r = 0; r < ranked.Count; r++)
            {
                var c = ranked[r];
                double rowY = panelY + 22 + r * 16;
                Brush dotBrush = c.Id switch { 0 => CyanGlow, 1 => CoralBrush, _ => AmberBrush };
                dc.DrawEllipse(dotBrush, null, new Point(panelX + 14, rowY + 6), 4, 4);

                string rowTxt = $"{r + 1}°  {c.Name,-14}  {c.TotalPoints,3} pts";
                var rowFt = new FormattedText(rowTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.5, Brushes.White, dpi);
                dc.DrawText(rowFt, new Point(panelX + 24, rowY));
            }
        }
    }

    private void RenderSurvival(DrawingContext dc, SurvivalEnvironment surv, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.006);

        // 1. Dusty alien desert terrain with radial lighting + subtle tactical grid
        var floorRect = new Rect(offX, offY, size, size);
        var desertBrush = new RadialGradientBrush(
            Color.FromRgb(92, 76, 58),
            Color.FromRgb(34, 27, 21));
        dc.DrawRoundedRectangle(desertBrush, new Pen(new SolidColorBrush(Color.FromRgb(180, 68, 24)), 2.0), floorRect, 8, 8);

        // Subtle rocky ground speckles
        var rockSpeck = new SolidColorBrush(Color.FromArgb(45, 20, 14, 10));
        for (int i = 0; i < 18; i++)
        {
            double rx = offX + ((i * 73 + 19) % 94 + 3) / 100.0 * size;
            double ry = offY + ((i * 47 + 31) % 92 + 4) / 100.0 * size;
            dc.DrawEllipse(rockSpeck, null, new Point(rx, ry), 4 + (i % 4) * 2.5, 3 + (i % 3) * 2.0);
        }

        // Red-orange perimeter danger vignette
        var dangerFrame = new RadialGradientBrush(
            Color.FromArgb(0, 220, 38, 38),
            Color.FromArgb((byte)(surv.Health < 45 ? 115 : 55), 220, 38, 38))
        {
            RadiusX = 0.72,
            RadiusY = 0.72
        };
        dc.DrawRoundedRectangle(dangerFrame, null, floorRect, 8, 8);

        // 2. Energy Dome Shelter (Safe Zone)
        double sx = offX + surv.ShelterX * size;
        double sy = offY + surv.ShelterY * size;
        double sr = surv.ShelterRadius * size;
        var domeBrush = new RadialGradientBrush(
            Color.FromArgb((byte)(65 + pulse * 25), 16, 185, 129),
            Color.FromArgb(12, 16, 185, 129));
        dc.DrawEllipse(domeBrush, null, new Point(sx, sy), sr, sr);
        dc.DrawEllipse(null, new Pen(EmeraldBrush, 1.8) { DashStyle = DashStyles.Dash }, new Point(sx, sy), sr, sr);
        dc.DrawEllipse(CyanGlow, new Pen(Brushes.White, 1.2), new Point(sx, sy), 6, 6);
        var shelterTag = new FormattedText("SAFE ZONE", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HudFont, 8.5, EmeraldBrush, dpi);
        dc.DrawText(shelterTag, new Point(sx - shelterTag.Width / 2, sy + sr * 0.56));

        // 3. Rock / Ruin Cover Obstacles with ground shadows
        var shadowBrush = new SolidColorBrush(Color.FromArgb(140, 10, 8, 6));
        var rockBrush = new LinearGradientBrush(
            Color.FromRgb(74, 61, 49),
            Color.FromRgb(38, 30, 24), 50);
        var rockEdge = new Pen(new SolidColorBrush(Color.FromRgb(118, 98, 78)), 1.3);
        foreach (var o in surv.Obstacles)
        {
            var r = new Rect(offX + o.X * size, offY + o.Y * size, o.W * size, o.H * size);
            dc.DrawRoundedRectangle(shadowBrush, null, new Rect(r.X + 5, r.Y + 6, r.Width, r.Height), 7, 7);
            dc.DrawRoundedRectangle(rockBrush, rockEdge, r, 7, 7);
        }

        // 4. Stylized Resources
        foreach (var r in surv.Resources)
        {
            double rx = offX + r.X * size;
            double ry = offY + r.Y * size;
            double glowR = 9 + pulse * 2.5;

            if (r.Kind == ResourceKind.Food)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(55, 52, 211, 153)), null, new Point(rx, ry), glowR, glowR);
                dc.DrawRoundedRectangle(EmeraldBrush, new Pen(Brushes.White, 1), new Rect(rx - 6, ry - 6, 12, 12), 3, 3);
                dc.DrawLine(new Pen(Brushes.White, 2), new Point(rx - 3.5, ry), new Point(rx + 3.5, ry));
                dc.DrawLine(new Pen(Brushes.White, 2), new Point(rx, ry - 3.5), new Point(rx, ry + 3.5));
            }
            else if (r.Kind == ResourceKind.Energy)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(65, 251, 191, 36)), null, new Point(rx, ry), glowR, glowR);
                dc.DrawEllipse(AmberBrush, new Pen(Brushes.White, 1), new Point(rx, ry), 6, 6);
            }
            else
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(65, 34, 211, 238)), null, new Point(rx, ry), glowR, glowR);
                dc.PushTransform(new RotateTransform(45, rx, ry));
                dc.DrawRoundedRectangle(CyanGlow, new Pen(Brushes.White, 1), new Rect(rx - 5, ry - 5, 10, 10), 2, 2);
                dc.Pop();
            }
        }

        // 5. Arachnid Alien Enemies (segmented carapace + 6 jointed legs + ground shadow)
        var violetBrush = new SolidColorBrush(Color.FromRgb(167, 139, 250));
        var chitinBrown = new SolidColorBrush(Color.FromRgb(138, 92, 62));
        var chitinRed = new SolidColorBrush(Color.FromRgb(185, 62, 52));
        foreach (var e in surv.Enemies)
        {
            double ex = offX + e.X * size;
            double ey = offY + e.Y * size;
            var shellBrush = e.Behavior switch
            {
                EnemyBehavior.Aggressive => chitinRed,
                EnemyBehavior.Fleeing => violetBrush,
                _ => chitinBrown
            };
            var accentBrush = e.Behavior switch
            {
                EnemyBehavior.Aggressive => CoralBrush,
                EnemyBehavior.Fleeing => violetBrush,
                _ => AmberBrush
            };

            // Ground shadow
            dc.DrawEllipse(shadowBrush, null, new Point(ex + 3, ey + 4), 10, 8);

            double ang = Math.Atan2(e.Vy, e.Vx) * 180.0 / Math.PI;
            dc.PushTransform(new RotateTransform(ang, ex, ey));
            var legPen = new Pen(new SolidColorBrush(Color.FromRgb(42, 28, 20)), 2.0);
            // 6 articulated arachnid legs
            for (int side = -1; side <= 1; side += 2)
            {
                dc.DrawLine(legPen, new Point(ex - 2, ey + side * 3), new Point(ex - 9, ey + side * 11));
                dc.DrawLine(legPen, new Point(ex + 1, ey + side * 3), new Point(ex + 2, ey + side * 12));
                dc.DrawLine(legPen, new Point(ex + 4, ey + side * 3), new Point(ex + 10, ey + side * 10));
            }
            // Abdomen + thorax carapace
            dc.DrawEllipse(shellBrush, new Pen(Brushes.Black, 1.1), new Point(ex - 3, ey), 6.5, 5.2);
            dc.DrawEllipse(accentBrush, new Pen(Brushes.Black, 1.0), new Point(ex + 4, ey), 4.2, 3.6);
            // Glowing eyes
            dc.DrawEllipse(Brushes.Yellow, null, new Point(ex + 6.5, ey - 1.5), 1.3, 1.3);
            dc.DrawEllipse(Brushes.Yellow, null, new Point(ex + 6.5, ey + 1.5), 1.3, 1.3);
            dc.Pop();

            // Mini HP bar
            double hpRatio = Math.Clamp(e.Hp / 30.0, 0.0, 1.0);
            dc.DrawRectangle(Brushes.Black, null, new Rect(ex - 9, ey - 14, 18, 2.8));
            dc.DrawRectangle(accentBrush, null, new Rect(ex - 9, ey - 14, 18 * hpRatio, 2.8));
        }

        // 6. Combat Effects: explosions, smoke & floating damage numbers
        foreach (var fx in surv.Effects)
        {
            double fxX = offX + fx.X * size;
            double fxY = offY + fx.Y * size;
            if (fx.IsExplosion)
            {
                double r = (20 - fx.Ttl) * 1.4;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(fx.Ttl * 10), 251, 146, 60)), null, new Point(fxX, fxY), r, r);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(fx.Ttl * 8), 30, 25, 22)), null, new Point(fxX + 4, fxY - 4), r * 0.7, r * 0.7);
            }
            else if (!string.IsNullOrEmpty(fx.Text))
            {
                var dmgFt = new FormattedText(fx.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    HudFont, 12, Brushes.White, dpi);
                dc.DrawText(dmgFt, new Point(fxX - 6, fxY - 24 + fx.Ttl * 0.6));
            }
        }

        // 7. Plasma Beam Attack
        if (surv.LastShotLine is { } shot)
        {
            var p1 = new Point(offX + shot.X1 * size, offY + shot.Y1 * size);
            var p2 = new Point(offX + shot.X2 * size, offY + shot.Y2 * size);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(130, 56, 189, 248)), 8.0), p1, p2);
            dc.DrawLine(new Pen(Brushes.White, 2.5), p1, p2);
            dc.DrawEllipse(CyanGlow, null, p2, 7, 7);
        }

        // 8. Player Exo-Suit Mech / Cyber-Ranger + Companion Drone
        double px = offX + surv.PlayerX * size;
        double py = offY + surv.PlayerY * size;
        double pAngDeg = surv.PlayerAngle * 180.0 / Math.PI;

        // Ground shadow & subtle energy aura
        dc.DrawEllipse(shadowBrush, null, new Point(px + 3, py + 5), 11, 9);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(40, 34, 211, 238)), null, new Point(px, py), 18, 18);

        dc.PushTransform(new RotateTransform(pAngDeg, px, py));

        // Subtle forward plasma sight cone
        var coneBrush = new SolidColorBrush(Color.FromArgb(35, 34, 211, 238));
        var coneGeo = new StreamGeometry();
        using (var ctx = coneGeo.Open())
        {
            ctx.BeginFigure(new Point(px + 10, py + 3), true, true);
            ctx.LineTo(new Point(px + 34, py - 8), true, false);
            ctx.LineTo(new Point(px + 34, py + 12), true, false);
        }
        coneGeo.Freeze();
        dc.DrawGeometry(coneBrush, null, coneGeo);

        // Backpack reactor core (back)
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(30, 41, 59)), new Pen(CyanGlow, 1.0),
            new Rect(px - 10, py - 5, 5, 10), 1.5, 1.5);
        dc.DrawEllipse(CyanGlow, null, new Point(px - 7.5, py), 1.8, 1.8);

        // Armored shoulder pauldrons & torso
        var armorBrush = new SolidColorBrush(Color.FromRgb(38, 52, 74));
        var armorPen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 1.2);
        dc.DrawRoundedRectangle(armorBrush, armorPen, new Rect(px - 5, py - 9, 10, 6), 2, 2); // Left shoulder
        dc.DrawRoundedRectangle(armorBrush, armorPen, new Rect(px - 5, py + 3, 10, 6), 2, 2);  // Right shoulder
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(20, 30, 48)), armorPen, new Point(px, py), 6.5, 6.5);

        // Plasma Rifle / Energy Blade extended on right arm
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 23, 42)), new Pen(CyanGlow, 1.1),
            new Rect(px + 2, py + 2.5, 13, 3.8), 1, 1);
        dc.DrawEllipse(Brushes.White, null, new Point(px + 15, py + 4.4), 1.8, 1.8);

        // Helmet + glowing cyan visor
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(51, 65, 85)), new Pen(Brushes.Black, 1.0), new Point(px + 1, py), 4.6, 4.6);
        dc.DrawRoundedRectangle(CyanGlow, null, new Rect(px + 2.5, py - 2.6, 2.8, 5.2), 1, 1);

        dc.Pop();

        // Companion drone orbiting
        double dAng = Environment.TickCount64 * 0.004;
        dc.DrawEllipse(CyanGlow, new Pen(Brushes.White, 1.0),
            new Point(px + Math.Cos(dAng) * 18, py + Math.Sin(dAng) * 18), 3.8, 3.8);

        // 9. Riftbreaker-style Corner HUD (Top-right Timer, Bottom-left Bars, Bottom-right Mini-Radar)
        // Top-right timer
        int mins = surv.StepCount / 60;
        int secs = surv.StepCount % 60;
        var timerFt = new FormattedText($"{mins:D2}:{secs:D2}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HudFont, 16, Brushes.White, dpi);
        dc.DrawText(timerFt, new Point(offX + size - timerFt.Width - 14, offY + 10));

        // Bottom-left tactical bars
        var hudBg = new SolidColorBrush(Color.FromArgb(200, 14, 12, 10));
        var amberBorder = new Pen(new SolidColorBrush(Color.FromRgb(217, 119, 6)), 1.3);
        dc.DrawRoundedRectangle(hudBg, amberBorder, new Rect(offX + 10, offY + size - 54, 175, 44), 5, 5);
        dc.DrawRectangle(WallBrush, null, new Rect(offX + 18, offY + size - 44, 110, 8));
        dc.DrawRectangle(surv.Health > 35 ? EmeraldBrush : CoralBrush, null,
            new Rect(offX + 18, offY + size - 44, 110 * Math.Clamp(surv.Health / 100.0, 0, 1), 8));
        dc.DrawRectangle(WallBrush, null, new Rect(offX + 18, offY + size - 30, 110, 7));
        dc.DrawRectangle(AmberBrush, null,
            new Rect(offX + 18, offY + size - 30, 110 * Math.Clamp(surv.Energy / 100.0, 0, 1), 7));
        var ammoFt = new FormattedText($"{surv.Ammo}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HudFont, 16, Brushes.White, dpi);
        dc.DrawText(ammoFt, new Point(offX + 142, offY + size - 44));

        // Bottom-right Mini-Radar
        double radarSize = 68;
        double rx0 = offX + size - radarSize - 10;
        double ry0 = offY + size - radarSize - 10;
        dc.DrawRectangle(hudBg, amberBorder, new Rect(rx0, ry0, radarSize, radarSize));
        dc.DrawEllipse(EmeraldBrush, null, new Point(rx0 + surv.ShelterX * radarSize, ry0 + surv.ShelterY * radarSize), 2.5, 2.5);
        foreach (var e in surv.Enemies)
            dc.DrawEllipse(CoralBrush, null, new Point(rx0 + e.X * radarSize, ry0 + e.Y * radarSize), 1.8, 1.8);
        dc.DrawEllipse(CyanGlow, null, new Point(rx0 + surv.PlayerX * radarSize, ry0 + surv.PlayerY * radarSize), 2.5, 2.5);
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

        // 2. Organic Plant & Meat Pellets
        foreach (var p in eco.Pellets)
        {
            double px = offX + p.X * size;
            double py = offY + p.Y * size;
            if (p.Kind == PelletKind.Plant)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(35 + pulse * 20), 52, 211, 153)), null,
                    new Point(px, py), 8.5, 8.5);
                // Multi-lobed organic algae cluster
                dc.DrawEllipse(EmeraldBrush, null, new Point(px - 1.6, py - 1.2), 2.5, 2.5);
                dc.DrawEllipse(EmeraldBrush, null, new Point(px + 1.8, py - 0.8), 2.3, 2.3);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(167, 243, 208)), null, new Point(px, py + 1.4), 2.2, 2.2);
            }
            else
            {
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
            DrawBibite(dc, bx, by, b.Angle, primary, core, b.Energy / EcosystemEnvironment.MaxEnergy,
                isPredator: b.Species == BibiteSpecies.Predator, isFocal: false, timeSec: timeSec);
        }

        // 4. Focal 103KNN Bibite
        double fx = offX + eco.PlayerX * size;
        double fy = offY + eco.PlayerY * size;
        DrawBibite(dc, fx, fy, eco.PlayerAngle, Color.FromRgb(34, 211, 238), Color.FromRgb(224, 242, 254),
            eco.Energy / EcosystemEnvironment.MaxEnergy, isPredator: false, isFocal: true, timeSec: timeSec);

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

        var statsFt = new FormattedText($"GEN {eco.Generation}   |   OFFSPRING {eco.OffspringCount}   |   POP {eco.Bibites.Count + 1}   |   TIME {eco.StepCount}",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi);
        dc.DrawText(statsFt, new Point(curX, barY - 2));
    }

    private static void DrawBibite(DrawingContext dc, double x, double y, float angleRad,
        Color primary, Color core, float energyRatio, bool isPredator, bool isFocal, double timeSec)
    {
        double deg = angleRad * 180.0 / Math.PI;
        double rx = isFocal ? 11.5 : (isPredator ? 10.5 : 8.5);
        double ry = isFocal ? 7.2 : (isPredator ? 6.5 : 5.5);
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

    private void RenderConquest(DrawingContext dc, ConquestEnvironment conq, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double padX = 24, padTop = 48, padBottom = 18;
        double availW = Math.Max(60, w - padX * 2);
        double availH = Math.Max(60, h - padTop - padBottom);

        // Flat-top hex geometry sizing
        double hexR = Math.Min(availW / (conq.Cols * 1.5 + 0.5), availH / ((conq.Rows + 0.5) * Math.Sqrt(3)));
        double hexH = hexR * Math.Sqrt(3);
        double boardW = (conq.Cols * 1.5 + 0.5) * hexR;
        double boardH = (conq.Rows + 0.5) * hexH;
        double startX = (w - boardW) / 2 + hexR;
        double startY = padTop + (availH - boardH) / 2 + hexH * 0.5;

        // Ocean backdrop
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(12, 34, 56), Color.FromRgb(6, 18, 34), 90),
            BorderPen, new Rect(8, 8, w - 16, h - 16), 10, 10);

        for (int r = 0; r < conq.Rows; r++)
        {
            for (int c = 0; c < conq.Cols; c++)
            {
                var tile = conq.Grid[c, r];
                double cx = startX + c * hexR * 1.5;
                double cy = startY + r * hexH + (c % 2 == 1 ? hexH * 0.5 : 0);
                double elev = tile.Terrain switch
                {
                    HexTerrain.Mountain => 7.0,
                    HexTerrain.Grass => 3.5,
                    HexTerrain.Sand => 2.0,
                    _ => 0.0
                };

                // 2.5D vertical cliff extrusion
                if (elev > 0)
                {
                    var cliffGeo = BuildHexGeometry(cx, cy, hexR * 0.96);
                    dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(58, 52, 46)), null, cliffGeo);
                }

                double topY = cy - elev;
                var topGeo = BuildHexGeometry(cx, topY, hexR * 0.96);

                Color baseCol = tile.Terrain switch
                {
                    HexTerrain.Water => Color.FromRgb(26, 78, 118),
                    HexTerrain.Sand => Color.FromRgb(194, 168, 120),
                    HexTerrain.Grass => Color.FromRgb(74, 148, 68),
                    HexTerrain.Mountain => Color.FromRgb(145, 152, 160),
                    _ => Colors.Gray
                };

                if (tile.Owner == FactionOwner.Blue)
                {
                    baseCol = Color.FromRgb(
                        (byte)(baseCol.R * 0.35 + 35),
                        (byte)(baseCol.G * 0.45 + 115),
                        (byte)(baseCol.B * 0.35 + 165));
                }
                else if (tile.Owner == FactionOwner.Red)
                {
                    baseCol = Color.FromRgb(
                        (byte)(baseCol.R * 0.35 + 165),
                        (byte)(baseCol.G * 0.35 + 42),
                        (byte)(baseCol.B * 0.35 + 32));
                }

                Pen hexBorder = tile.Owner switch
                {
                    FactionOwner.Blue => new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.7),
                    FactionOwner.Red => new Pen(new SolidColorBrush(Color.FromRgb(248, 113, 113)), 1.7),
                    _ => new Pen(new SolidColorBrush(Color.FromArgb(90, 15, 23, 42)), 0.9)
                };

                dc.DrawGeometry(new SolidColorBrush(baseCol), hexBorder, topGeo);

                // Buildings on tile
                if (tile.Building == HexBuilding.Capital)
                {
                    var capBrush = tile.Owner == FactionOwner.Blue ? CyanGlow : CoralBrush;
                    dc.DrawRoundedRectangle(capBrush, new Pen(Brushes.White, 1.3),
                        new Rect(cx - hexR * 0.32, topY - hexR * 0.32, hexR * 0.64, hexR * 0.64), 3, 3);
                    dc.DrawEllipse(Brushes.White, null, new Point(cx, topY), hexR * 0.14, hexR * 0.14);
                }
                else if (tile.Building == HexBuilding.Mine)
                {
                    dc.DrawEllipse(AmberBrush, new Pen(Brushes.Black, 1.0), new Point(cx, topY), hexR * 0.24, hexR * 0.24);
                }
                else if (tile.Building == HexBuilding.Fortress)
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(51, 65, 85)), new Pen(Brushes.White, 1.0),
                        new Rect(cx - hexR * 0.24, topY - hexR * 0.24, hexR * 0.48, hexR * 0.48));
                }
            }
        }

        // Top Strategy HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(14, 12, w - 28, 28), 6, 6);
        double bluePct = conq.ClaimableTiles > 0 ? conq.BlueTiles * 100.0 / conq.ClaimableTiles : 0;
        double redPct = conq.ClaimableTiles > 0 ? conq.RedTiles * 100.0 / conq.ClaimableTiles : 0;
        string hud = $"GOLD {conq.BlueGold} (+{conq.BlueIncome})   |   BLUE (103KNN) {conq.BlueTiles}/{conq.ClaimableTiles} ({bluePct:F0}%)   |   RED {conq.RedTiles} ({redPct:F0}%)   |   TURN {conq.StepCount}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11, Brushes.White, dpi);
        dc.DrawText(ft, new Point(26, 19));

        // Bottom-left Mini-Map
        double mmW = 78, mmH = 58;
        double mx0 = 16, my0 = h - mmH - 16;
        dc.DrawRectangle(hudBg, BorderPen, new Rect(mx0, my0, mmW, mmH));
        double cellW = (mmW - 6) / conq.Cols;
        double cellH = (mmH - 6) / conq.Rows;
        for (int c = 0; c < conq.Cols; c++)
        {
            for (int r = 0; r < conq.Rows; r++)
            {
                var t = conq.Grid[c, r];
                Brush b = t.Owner switch
                {
                    FactionOwner.Blue => CyanGlow,
                    FactionOwner.Red => CoralBrush,
                    _ => t.Terrain == HexTerrain.Water ? new SolidColorBrush(Color.FromRgb(20, 50, 80)) : WallBrush
                };
                dc.DrawRectangle(b, null, new Rect(mx0 + 3 + c * cellW, my0 + 3 + r * cellH, cellW - 0.5, cellH - 0.5));
            }
        }
    }

    private static StreamGeometry BuildHexGeometry(double cx, double cy, double r)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < 6; i++)
            {
                double ang = Math.PI / 3.0 * i;
                var pt = new Point(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang));
                if (i == 0) ctx.BeginFigure(pt, true, true);
                else ctx.LineTo(pt, true, true);
            }
        }
        geo.Freeze();
        return geo;
    }

    private void RenderTower(DrawingContext dc, TowerEnvironment td, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.005);

        // 1. Twilight cosmic island terrain with violet nebula glow
        var bgBrush = new RadialGradientBrush
        {
            GradientStops = new GradientStopCollection
            {
                new(Color.FromRgb(28, 36, 72), 0.0),
                new(Color.FromRgb(18, 20, 52), 0.65),
                new(Color.FromRgb(10, 6, 26), 1.0)
            }
        };
        dc.DrawRoundedRectangle(bgBrush, new Pen(new SolidColorBrush(Color.FromRgb(109, 40, 217)), 1.8),
            new Rect(offX, offY, size, size), 12, 12);

        // Ambient cosmic rocks / floating island accents
        var islandBrush = new SolidColorBrush(Color.FromArgb(80, 49, 46, 129));
        for (int i = 0; i < 10; i++)
        {
            double ix = offX + ((i * 83 + 17) % 90 + 5) / 100.0 * size;
            double iy = offY + ((i * 61 + 13) % 88 + 6) / 100.0 * size;
            dc.DrawEllipse(islandBrush, null, new Point(ix, iy), 14 + (i % 3) * 6, 9 + (i % 2) * 5);
        }

        // 2. Multi-lane stone roads with glowing rune edges
        var laneOuterPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 124, 58, 237)), 28) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var laneMidPen = new Pen(new SolidColorBrush(Color.FromRgb(84, 102, 148)), 20) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var laneInnerPen = new Pen(new SolidColorBrush(Color.FromArgb(80, 191, 219, 254)), 10) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        foreach (var lane in td.Lanes)
        {
            if (lane.Count < 2) continue;
            var pathGeo = new StreamGeometry();
            using (var ctx = pathGeo.Open())
            {
                ctx.BeginFigure(new Point(offX + lane[0].X * size, offY + lane[0].Y * size), false, false);
                for (int i = 1; i < lane.Count; i++)
                    ctx.LineTo(new Point(offX + lane[i].X * size, offY + lane[i].Y * size), true, true);
            }
            pathGeo.Freeze();

            dc.DrawGeometry(null, laneOuterPen, pathGeo);
            dc.DrawGeometry(null, laneMidPen, pathGeo);
            dc.DrawGeometry(null, laneInnerPen, pathGeo);

            // Spawn portal at each lane entry
            var sp = lane[0];
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(145, 220, 38, 38)), new Pen(CoralBrush, 2),
                new Point(offX + sp.X * size, offY + sp.Y * size), 12, 12);
        }

        // 3-Turret Citadel Castle at convergence end
        if (td.Lanes.Count > 0 && td.Lanes[0].Count > 0)
        {
            var end = td.Lanes[0][^1];
            double cx = offX + end.X * size;
            double cy = offY + end.Y * size;
            var castleBrush = new SolidColorBrush(Color.FromRgb(30, 64, 175));
            dc.DrawRoundedRectangle(castleBrush, new Pen(Brushes.White, 1.5), new Rect(cx - 16, cy - 12, 32, 24), 4, 4);
            dc.DrawRectangle(CyanGlow, new Pen(Brushes.White, 1), new Rect(cx - 14, cy - 18, 8, 10));
            dc.DrawRectangle(CyanGlow, new Pen(Brushes.White, 1), new Rect(cx + 6, cy - 18, 8, 10));
            dc.DrawRectangle(AmberBrush, new Pen(Brushes.White, 1), new Rect(cx - 5, cy - 22, 10, 14));
        }

        // 3. Build Slots & 5 Detailed Tower Types (with L1-L5 mastery glow)
        var teslaBrush = new SolidColorBrush(Color.FromRgb(192, 132, 252));
        var sniperBrush = new SolidColorBrush(Color.FromRgb(244, 63, 94));
        foreach (var s in td.Slots)
        {
            double sx = offX + s.X * size;
            double sy = offY + s.Y * size;

            if (s.Kind == TowerKind.None)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 15, 23, 42)),
                    new Pen(new SolidColorBrush(Color.FromArgb(160, 148, 163, 184)), 1.4) { DashStyle = DashStyles.Dash },
                    new Point(sx, sy), 12, 12);
                continue;
            }

            if (s.Level >= 4)
            {
                // Master-tier golden halo for L4/L5 towers
                dc.DrawEllipse(null, new Pen(AmberBrush, 1.5), new Point(sx, sy), 17, 17);
            }

            if (s.Kind == TowerKind.Arcane)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(45, 52, 211, 153)), null, new Point(sx, sy), 17, 17);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(20, 48, 42)), new Pen(EmeraldBrush, 1.8),
                    new Rect(sx - 10, sy - 10, 20, 20), 6, 6);
                dc.DrawEllipse(EmeraldBrush, new Pen(Brushes.White, 1.2), new Point(sx, sy - 2 - pulse * 2), 4.5 + s.Level * 0.6, 4.5 + s.Level * 0.6);
            }
            else if (s.Kind == TowerKind.Cannon)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(45, 251, 191, 36)), null, new Point(sx, sy), 17, 17);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(64, 38, 18)), new Pen(AmberBrush, 1.8),
                    new Rect(sx - 11, sy - 11, 22, 22), 5, 5);
                dc.PushTransform(new RotateTransform(s.AimAngle * 180.0 / Math.PI, sx, sy));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(30, 41, 59)), new Pen(AmberBrush, 1.2),
                    new Rect(sx, sy - 3.2, 14, 6.4), 2, 2);
                dc.Pop();
                dc.DrawEllipse(AmberBrush, new Pen(Brushes.Black, 1), new Point(sx, sy), 5.5, 5.5);
            }
            else if (s.Kind == TowerKind.Tesla)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 192, 132, 252)), null, new Point(sx, sy), 17, 17);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(46, 16, 101)), new Pen(teslaBrush, 1.8), new Point(sx, sy), 11, 11);
                dc.DrawEllipse(Brushes.White, new Pen(teslaBrush, 1.5), new Point(sx, sy), 4.5, 4.5);
            }
            else if (s.Kind == TowerKind.Sniper)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(60, 16, 32)), new Pen(sniperBrush, 1.8),
                    new Rect(sx - 10, sy - 10, 20, 20), 4, 4);
                dc.PushTransform(new RotateTransform(s.AimAngle * 180.0 / Math.PI, sx, sy));
                dc.DrawLine(new Pen(sniperBrush, 2.5), new Point(sx, sy), new Point(sx + 16, sy));
                dc.Pop();
                dc.DrawEllipse(sniperBrush, null, new Point(sx, sy), 4.5, 4.5);
            }
            else
            {
                double slowR = 19 + pulse * 4;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(30, 34, 211, 238)), new Pen(new SolidColorBrush(Color.FromArgb(90, 34, 211, 238)), 1.0),
                    new Point(sx, sy), slowR, slowR);
                dc.PushTransform(new RotateTransform(45, sx, sy));
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(14, 58, 92)), new Pen(CyanGlow, 1.8),
                    new Rect(sx - 8.5, sy - 8.5, 17, 17), 3, 3);
                dc.Pop();
                dc.DrawEllipse(Brushes.White, null, new Point(sx, sy), 3.2, 3.2);
            }

            // L1-L5 star pips
            for (int l = 0; l < s.Level; l++)
                dc.DrawEllipse(s.Level >= 4 ? CyanGlow : AmberBrush, null,
                    new Point(sx - (s.Level - 1) * 2.5 + l * 5, sy + 13), 1.9, 1.9);
        }

        // 4. Projectiles & Explosions (including Tesla Chain Lightning & Sniper Laser)
        foreach (var p in td.Projectiles)
        {
            var p1 = new Point(offX + p.X1 * size, offY + p.Y1 * size);
            var p2 = new Point(offX + p.X2 * size, offY + p.Y2 * size);
            var pCol = p.Kind switch
            {
                TowerKind.Arcane => EmeraldBrush,
                TowerKind.Cannon => AmberBrush,
                TowerKind.Tesla => teslaBrush,
                TowerKind.Sniper => sniperBrush,
                _ => CyanGlow
            };
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), p.Kind == TowerKind.Sniper ? 3.5 : 4.5), p1, p2);
            dc.DrawLine(new Pen(pCol, p.Kind == TowerKind.Tesla ? 2.8 : 2.0), p1, p2);
            if (p.Kind == TowerKind.Cannon)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(130, 251, 146, 60)), null, p2, 18, 18);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(160, 254, 240, 138)), null, p2, 9, 9);
            }
        }

        // 5. Distinct Enemy Archetypes (Swarm, Golem, Boss)
        var bossBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        var golemBrush = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        foreach (var e in td.Enemies)
        {
            double ex = offX + e.X * size;
            double ey = offY + e.Y * size;
            if (e.SlowTimer > 0)
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(80, 34, 211, 238)), null, new Point(ex, ey), 13, 13);

            double r = e.Kind switch
            {
                TowerEnemyKind.Boss => 13,
                TowerEnemyKind.Golem => 9.5,
                _ => 6.2
            };
            var eBrush = e.Kind switch
            {
                TowerEnemyKind.Boss => bossBrush,
                TowerEnemyKind.Golem => golemBrush,
                _ => CoralBrush
            };

            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, new Point(ex + 2, ey + 3), r, r * 0.8);
            dc.DrawEllipse(eBrush, new Pen(e.Kind == TowerEnemyKind.Boss ? Brushes.White : Brushes.Black, 1.3), new Point(ex, ey), r, r);
            dc.DrawEllipse(Brushes.Yellow, null, new Point(ex + r * 0.3, ey - 1.5), 1.4, 1.4);

            double hpRatio = Math.Clamp(e.Hp / e.MaxHp, 0.0, 1.0);
            double barW = r * 2.4;
            dc.DrawRectangle(Brushes.Black, null, new Rect(ex - barW / 2, ey - r - 6, barW, 3.2));
            dc.DrawRectangle(EmeraldBrush, null, new Rect(ex - barW / 2, ey - r - 6, barW * hpRatio, 3.2));
        }

        // 6. Floating Damage & Gold Popups
        foreach (var pop in td.Popups)
        {
            var ftPop = new FormattedText(pop.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, pop.IsGold ? 11 : 10, pop.IsGold ? AmberBrush : Brushes.White, dpi);
            dc.DrawText(ftPop, new Point(offX + pop.X * size - ftPop.Width / 2, offY + pop.Y * size));
        }

        // 7. Top-left Fantasy HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 14, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 10, size - 20, 30), 6, 6);
        string hud = $"♥ {td.Lives}/10   |   🪙 {td.Gold}   |   WAVE {td.Wave}   |   KILLS {td.Kills}   |   BEST WAVE {td.BestWave}";
        var ft = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 11, Brushes.White, dpi);
        dc.DrawText(ft, new Point(offX + 22, offY + 18));
    }

    private void RenderArena(DrawingContext dc, ArenaEnvironment arena, double w, double h)
    {
        double size = Math.Min(w, h) - 20;
        double offX = (w - size) / 2;
        double offY = (h - size) / 2;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double pulse = 0.5 + 0.5 * Math.Sin(Environment.TickCount64 * 0.006);

        // 1. Circular Cyber-Colosseum Arena
        var bgBrush = new RadialGradientBrush(Color.FromRgb(22, 34, 58), Color.FromRgb(8, 12, 24));
        dc.DrawRoundedRectangle(bgBrush, BorderPen, new Rect(offX, offY, size, size), 12, 12);

        double cx = offX + size * 0.5;
        double cy = offY + size * 0.5;
        double arenaR = size * 0.44;
        var floorBrush = new RadialGradientBrush(Color.FromRgb(42, 32, 28), Color.FromRgb(24, 18, 22));
        dc.DrawEllipse(floorBrush, new Pen(AmberBrush, 2.2), new Point(cx, cy), arenaR, arenaR);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(60, 56, 189, 248)), 1.4), new Point(cx, cy), arenaR * 0.55, arenaR * 0.55);

        // 2. Flying Projectiles
        foreach (var p in arena.Projectiles)
        {
            double px = offX + p.X * size;
            double py = offY + p.Y * size;
            var pCol = p.FromPlayer ? CyanGlow : CoralBrush;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, p.FromPlayer ? (byte)34 : (byte)248, p.FromPlayer ? (byte)211 : (byte)113, p.FromPlayer ? (byte)238 : (byte)113)),
                null, new Point(px, py), 9, 9);
            dc.DrawEllipse(pCol, new Pen(Brushes.White, 1.0), new Point(px, py), 4.5, 4.5);
        }

        // 3. Draw Moving Champions (103KNN Player vs Rival)
        DrawColosseumChampion(dc, arena.PlayerCreature, offX + arena.PlayerCreature.X * size, offY + arena.PlayerCreature.Y * size, isPlayer: true, pulse, dpi);
        DrawColosseumChampion(dc, arena.EnemyCreature, offX + arena.EnemyCreature.X * size, offY + arena.EnemyCreature.Y * size, isPlayer: false, pulse, dpi);

        // 4. Nova Shockwaves & Floating Damage / Level-Up Text
        foreach (var fx in arena.Effects)
        {
            double fxX = offX + fx.X * size;
            double fxY = offY + fx.Y * size;
            if (fx.IsNova)
            {
                double r = (12 - fx.Ttl) * size * 0.025;
                dc.DrawEllipse(null, new Pen(CyanGlow, 3.0), new Point(fxX, fxY), r, r);
            }
            var ftFx = new FormattedText(fx.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 11.5, fx.IsHeal ? EmeraldBrush : AmberBrush, dpi);
            dc.DrawText(ftFx, new Point(fxX - ftFx.Width / 2, fxY));
        }

        // 5. Top Tournament HUD
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(offX + 10, offY + 8, size - 20, 48), 7, 7);
        string tourneyTxt = $"🏆 TORNEO #{arena.TournamentNumber} ({arena.MatchRound}/4)   |   VICTORIAS: {arena.BattlesWon}   |   {arena.LastTurnSummary}";
        var ftTop = new FormattedText(tourneyTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10, AmberBrush, dpi);
        dc.DrawText(ftTop, new Point(cx - ftTop.Width / 2, offY + 12));

        DrawCreatureHud(dc, arena.PlayerCreature, offX + 20, offY + 28, 145, isLeft: true, dpi);
        DrawCreatureHud(dc, arena.EnemyCreature, offX + size - 165, offY + 28, 145, isLeft: false, dpi);

        // 6. Bottom RPG Skill Bar & Level/XP Legend
        var barRect = new Rect(offX + 10, offY + size - 46, size - 20, 38);
        dc.DrawRoundedRectangle(hudBg, BorderPen, barRect, 7, 7);
        string skillsTxt = $"Q: Disparo (Nv.{arena.PlayerCreature.SkillLevels[0]})   |   W: Nova (Nv.{arena.PlayerCreature.SkillLevels[1]})   |   E: Escudo (Nv.{arena.PlayerCreature.SkillLevels[2]})   |   R: Curar (Nv.{arena.PlayerCreature.SkillLevels[3]})   |   XP: {arena.PlayerCreature.Xp}/100";
        var ftSkills = new FormattedText(skillsTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.8, Brushes.White, dpi);
        dc.DrawText(ftSkills, new Point(cx - ftSkills.Width / 2, barRect.Y + 11));
    }

    private static void DrawColosseumChampion(DrawingContext dc, BattleCreature c, double x, double y, bool isPlayer, double pulse, double dpi)
    {
        var mainBrush = isPlayer ? CyanGlow : CoralBrush;
        double r = 10 + c.EvolutionStage * 2.0;

        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, new Point(x + 2, y + 4), r, r * 0.8);

        if (c.ShieldTimer > 0)
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 56, 189, 248)), new Pen(CyanGlow, 2.0), new Point(x, y), r + 7, r + 7);

        // Orbiting mastery orbs for Evolution Stage 2 & 3
        for (int o = 0; o < c.EvolutionStage; o++)
        {
            double ang = Environment.TickCount64 * 0.004 + o * (Math.PI * 2 / c.EvolutionStage);
            dc.DrawEllipse(AmberBrush, null, new Point(x + Math.Cos(ang) * (r + 5), y + Math.Sin(ang) * (r + 5)), 2.5, 2.5);
        }

        dc.PushTransform(new RotateTransform(c.Angle * 180.0 / Math.PI, x, y));
        dc.DrawEllipse(mainBrush, new Pen(Brushes.White, 1.6), new Point(x, y), r, r);
        dc.DrawLine(new Pen(Brushes.White, 2.5), new Point(x + r * 0.4, y), new Point(x + r + 7, y));
        dc.Pop();

        var lbl = new FormattedText($"Lv.{c.Level}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9, Brushes.White, dpi);
        dc.DrawText(lbl, new Point(x - lbl.Width / 2, y + r + 3));
    }

    private static void DrawCreatureHud(DrawingContext dc, BattleCreature c, double x, double y, double barW, bool isLeft, double dpi)
    {
        var nameFt = new FormattedText($"{c.Name} (Lv.{c.Level} ★{c.EvolutionStage} {c.Element})",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 9.5, Brushes.White, dpi);
        dc.DrawText(nameFt, new Point(isLeft ? x : x + barW - nameFt.Width, y));

        dc.DrawRoundedRectangle(WallBrush, null, new Rect(x, y + 14, barW, 7), 2, 2);
        dc.DrawRoundedRectangle(c.Hp / c.MaxHp > 0.35 ? EmeraldBrush : CoralBrush, null,
            new Rect(x, y + 14, barW * Math.Clamp(c.Hp / c.MaxHp, 0, 1), 7), 2, 2);

        dc.DrawRoundedRectangle(WallBrush, null, new Rect(x, y + 23, barW, 5), 2, 2);
        dc.DrawRoundedRectangle(CyanGlow, null,
            new Rect(x, y + 23, barW * Math.Clamp(c.Energy / c.MaxEnergy, 0, 1), 5), 2, 2);
    }

    private void RenderBattleRoyale(DrawingContext dc, BattleRoyaleEnvironment br, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Split view: Left = Arena (62%), Right = 30-Brain Laboratory Grid (38%)
        double labW = Math.Max(220, w * 0.38);
        double arenaAreaW = w - labW - 14;
        double size = Math.Min(arenaAreaW - 12, h - 48);
        double offX = (arenaAreaW - size) / 2;
        double offY = 40 + ((h - 46) - size) / 2;

        // Top HUD bar
        var hudBg = new SolidColorBrush(Color.FromArgb(215, 10, 16, 28));
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(8, 8, w - 16, 26), 6, 6);
        string hud = $"🤖 MATCH #{br.MatchNumber}   |   ALIVE: {br.AliveCount}/30   |   LOOT: {br.Loots.Count}   |   ZONE: {br.ZoneRadius * 100:F0}%   |   WINNER: {br.LastWinner}";
        var hudFt = new FormattedText(hud, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10.5, Brushes.White, dpi);
        dc.DrawText(hudFt, new Point(18, 14));

        // 1. Arena Floor + Shrinking Storm Ring
        var arenaRect = new Rect(offX, offY, size, size);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(48, 14, 18)), BorderPen, arenaRect, 10, 10);

        double cx = offX + size * 0.5;
        double cy = offY + size * 0.5;
        double zr = br.ZoneRadius * size;
        dc.PushClip(new RectangleGeometry(arenaRect, 10, 10));
        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(18, 30, 52), Color.FromRgb(10, 18, 34)),
            new Pen(CyanGlow, 2.0), new Point(cx, cy), zr, zr);

        // 2. Loot Pickups
        foreach (var l in br.Loots)
        {
            double lx = offX + l.X * size;
            double ly = offY + l.Y * size;
            var lBrush = l.Kind switch
            {
                RoyaleLootKind.Weapon => AmberBrush,
                RoyaleLootKind.Shield => CyanGlow,
                _ => EmeraldBrush
            };
            dc.DrawEllipse(lBrush, new Pen(Brushes.White, 0.8), new Point(lx, ly), 3.6, 3.6);
        }

        // 3. Projectiles
        foreach (var p in br.Projectiles)
        {
            dc.DrawEllipse(AmberBrush, null, new Point(offX + p.X * size, offY + p.Y * size), 2.5, 2.5);
        }

        // 4. 30 Autonomous 103KNN Robots
        foreach (var b in br.Bots)
        {
            if (!b.Alive) continue;
            double bx = offX + b.X * size;
            double by = offY + b.Y * size;

            var botBrush = b.WeaponTier >= 3 ? AmberBrush : (b.Shield > 10 ? CyanGlow : EmeraldBrush);
            dc.PushTransform(new RotateTransform(b.Angle * 180.0 / Math.PI, bx, by));
            dc.DrawEllipse(botBrush, new Pen(Brushes.Black, 1.0), new Point(bx, by), 5.5, 5.5);
            dc.DrawLine(new Pen(Brushes.White, 1.5), new Point(bx + 3, by), new Point(bx + 8.5, by));
            dc.Pop();

            dc.DrawRectangle(Brushes.Black, null, new Rect(bx - 6, by - 9, 12, 2));
            dc.DrawRectangle(EmeraldBrush, null, new Rect(bx - 6, by - 9, 12 * Math.Clamp(b.Hp / b.MaxHp, 0, 1), 2));
        }
        dc.Pop();

        // 5. Right Panel: Finished Round Ranking & Overall Champions
        double labX = arenaAreaW + 6;
        double labY = 40;
        double labH = h - 48;
        dc.DrawRoundedRectangle(hudBg, BorderPen, new Rect(labX, labY, labW, labH), 8, 8);

        string rankTitle = br.LastRankedMatch > 0
            ? $"🏆 RANKING GLOBAL ({br.LastRankedMatch} RONDAS)"
            : "🏆 RANKING GLOBAL (0 RONDAS)";
        var labTitle = new FormattedText(rankTitle, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HudFont, 10, AmberBrush, dpi);
        dc.DrawText(labTitle, new Point(labX + 10, labY + 8));

        if (br.LastRoundRanking.Count == 0)
        {
            var waitFt = new FormattedText("El ranking acumulado aparecerá\nal terminar la primera ronda.",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, HudFont, 10,
                new SolidColorBrush(Color.FromRgb(148, 163, 184)), dpi);
            dc.DrawText(waitFt, new Point(labX + 12, labY + 38));
            return;
        }

        int showCount = Math.Min(12, br.LastRoundRanking.Count);
        double rowH = Math.Min(22, (labH - 110) / showCount);
        for (int i = 0; i < showCount; i++)
        {
            var entry = br.LastRoundRanking[i];
            double y = labY + 30 + i * rowH;
            var rowRect = new Rect(labX + 8, y, labW - 16, rowH - 2);

            var rowBg = entry.Rank == 1
                ? new SolidColorBrush(Color.FromArgb(80, 251, 191, 36))
                : new SolidColorBrush(Color.FromRgb(18, 28, 46));
            dc.DrawRoundedRectangle(rowBg, null, rowRect, 3, 3);

            var rankBrush = entry.Rank switch
            {
                1 => AmberBrush,
                2 => CyanGlow,
                3 => EmeraldBrush,
                _ => Brushes.White
            };
            string medal = entry.Rank switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => $"#{entry.Rank}" };
            string rowTxt = $"{medal,-3} {entry.Tag}  Pts:{entry.TotalScore}  W:{entry.TotalWins}  K:{entry.TotalKills}  Ø#{entry.AvgRank:F1}";
            var rowFt = new FormattedText(rowTxt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 8.8, rankBrush, dpi);
            dc.DrawText(rowFt, new Point(rowRect.X + 6, rowRect.Y + 2));
        }

        // Overall History Log at bottom of Ranking Panel
        double histY = labY + 36 + showCount * rowH;
        var histTitle = new FormattedText("📜 HISTORIAL DE CAMPEONES", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HudFont, 9.5, CyanGlow, dpi);
        dc.DrawText(histTitle, new Point(labX + 10, histY));
        for (int i = 0; i < Math.Min(4, br.SurvivorLog.Count); i++)
        {
            var hFt = new FormattedText(br.SurvivorLog[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                HudFont, 8.5, new SolidColorBrush(Color.FromRgb(203, 213, 225)), dpi);
            dc.DrawText(hFt, new Point(labX + 10, histY + 16 + i * 14));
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

        // 2. Sweeping Red Vision Cones (raycasted against pillars so they never pass through obstacles)
        foreach (var c in inf.Cameras)
            DrawVisionCone(dc, inf.Pillars, offX, offY, size, c.X, c.Y, c.CurrentAngle, 0.46, c.Range);

        foreach (var g in inf.Guards)
            DrawVisionCone(dc, inf.Pillars, offX, offY, size, g.X, g.Y, g.Angle, 0.46, g.Range);

        // 3. 2.5D Metallic Cover Pillars
        var shadowBrush = new SolidColorBrush(Color.FromArgb(145, 0, 0, 0));
        var pillarBrush = new LinearGradientBrush(Color.FromRgb(56, 70, 96), Color.FromRgb(26, 34, 50), 45);
        foreach (var p in inf.Pillars)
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
        foreach (var c in inf.Cameras)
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

        foreach (var g in inf.Guards)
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
            string memStatus = inf.MemoryGuardTrace > 0.18f
                ? $"MEM: GUARD TRACE {inf.MemoryGuardTrace * 100:F0}%"
                : (inf.MemoryThreatFlux > 0.60f ? "MEM: CONE APPROACHING ▲" : (inf.MemoryThreatFlux < 0.40f ? "MEM: CONE RECEDING ▼" : $"STEPS: {inf.StepCount}"));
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
}
