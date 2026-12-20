using System.Drawing;

namespace JumpAssist;

internal sealed class BlockDetector
{
    public Point? PlayerPoint { get; set; }
    public int EdgeThreshold { get; set; } = 38;

    public DetectionResult Detect(Bitmap frame)
    {
        var candidates = FindTopSurfaceCandidates(frame);
        var target = ChooseTarget(frame, candidates);
        var player = PlayerPoint ?? FindPlayer(frame);
        var distance = 0.0;

        if (target.HasValue && player.HasValue)
        {
            distance = Math.Sqrt(
                Math.Pow(target.Value.X - player.Value.X, 2) +
                Math.Pow(target.Value.Y - player.Value.Y, 2));
        }

        return new DetectionResult(player, target, distance, candidates);
    }

    private Point? FindPlayer(Bitmap frame)
    {
        int yStart = (int)(frame.Height * 0.48);
        int yEnd = (int)(frame.Height * 0.92);
        long sx = 0, sy = 0;
        int count = 0;
        var average = GetAverageColor(frame);

        for (int y = yStart; y < yEnd; y += 2)
        {
            for (int x = 20; x < frame.Width - 20; x += 2)
            {
                Color c = frame.GetPixel(x, y);
                int brightness = (c.R + c.G + c.B) / 3;
                int colorDistance = Math.Abs(c.R - average.R) + Math.Abs(c.G - average.G) + Math.Abs(c.B - average.B);

                if (brightness > 150 && colorDistance < 90)
                {
                    sx += x;
                    sy += y;
                    count++;
                }
            }
        }

        if (count < 20)
            return null;

        return new Point((int)(sx / count), (int)(sy / count));
    }

    private static Color GetAverageColor(Bitmap frame)
    {
        long r = 0, g = 0, b = 0;
        int count = 0;
        int stepX = Math.Max(1, frame.Width / 40);
        int stepY = Math.Max(1, frame.Height / 40);

        for (int y = 0; y < frame.Height; y += stepY)
        {
            for (int x = 0; x < frame.Width; x += stepX)
            {
                var c = frame.GetPixel(x, y);
                r += c.R;
                g += c.G;
                b += c.B;
                count++;
            }
        }

        return count == 0 ? Color.Gray : Color.FromArgb(
            (int)(r / count), (int)(g / count), (int)(b / count));
    }

    private List<Point> FindTopSurfaceCandidates(Bitmap frame)
    {
        var candidates = new List<Point>();
        int yStart = (int)(frame.Height * 0.18);
        int yEnd = (int)(frame.Height * 0.75);
        int step = Math.Max(2, frame.Width / 360);

        var edgeRows = new Dictionary<int, int>();

        for (int y = yStart + step; y < yEnd - step; y += step)
        {
            int edges = 0;
            int sumX = 0;

            for (int x = step; x < frame.Width - step; x += step)
            {
                var left = frame.GetPixel(x - step, y);
                var right = frame.GetPixel(x + step, y);
                var up = frame.GetPixel(x, y - step);
                var down = frame.GetPixel(x, y + step);

                int gx = ColorDistance(left, right);
                int gy = ColorDistance(up, down);
                int edge = Math.Max(gx, gy);

                if (edge >= EdgeThreshold)
                {
                    edges++;
                    sumX += x;
                }
            }

            if (edges >= 4)
                edgeRows[y] = sumX;
        }

        if (edgeRows.Count == 0)
            return candidates;

        foreach (var row in edgeRows)
        {
            bool strongerThanNeighbors = true;
            int window = Math.Max(step * 2, 8);
            foreach (var other in edgeRows)
            {
                if (Math.Abs(other.Key - row.Key) <= window && other.Key != row.Key)
                {
                    if (other.Value > row.Value)
                    {
                        strongerThanNeighbors = false;
                        break;
                    }
                }
            }

            if (strongerThanNeighbors)
            {
                int x = row.Value / Math.Max(1, CountEdgesInRow(frame, row.Key));
                if (x > 0)
                    candidates.Add(new Point(x, row.Key));
            }
        }

        return candidates
            .DistinctBy(p => (p.X / 24, p.Y / 24))
            .Take(12)
            .ToList();
    }

    private int CountEdgesInRow(Bitmap frame, int y)
    {
        int step = Math.Max(2, frame.Width / 360);
        int count = 0;
        for (int x = step; x < frame.Width - step; x += step)
        {
            var left = frame.GetPixel(x - step, y);
            var right = frame.GetPixel(x + step, y);
            var up = frame.GetPixel(x, y - step);
            var down = frame.GetPixel(x, y + step);
            if (Math.Max(ColorDistance(left, right), ColorDistance(up, down)) >= EdgeThreshold)
                count++;
        }
        return count;
    }

    private Point? ChooseTarget(Bitmap frame, List<Point> candidates)
    {
        if (candidates.Count == 0)
            return null;

        Point? player = PlayerPoint ?? FindPlayer(frame);
        if (!player.HasValue)
        {
            var byHeight = candidates
                .Where(p => p.Y < frame.Height * 0.72)
                .OrderBy(p => p.Y)
                .ToList();
            return byHeight.FirstOrDefault(new Point(frame.Width / 2, frame.Height / 2));
        }

        Point p = player.Value;
        return candidates
            .Where(c => Math.Abs(c.Y - p.Y) < frame.Height * 0.55)
            .Where(c => c.X != p.X || c.Y != p.Y)
            .OrderBy(c =>
            {
                double dx = c.X - p.X;
                double dy = c.Y - p.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                bool towardRight = c.X > p.X;
                return dist + (towardRight ? 0 : frame.Width * 0.12);
            })
            .FirstOrDefault();
    }

    private static int ColorDistance(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }
}

internal readonly record struct DetectionResult(
    Point? Player,
    Point? Target,
    double Distance,
    IReadOnlyList<Point> Candidates);