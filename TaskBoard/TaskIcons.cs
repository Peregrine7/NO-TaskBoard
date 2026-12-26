using System;
using System.Collections.Generic;

namespace TaskBoard;

// The symbol for each task, drawn here. None of them looks like a unit: on this map an aircraft symbol has
// to mean that there is an aircraft.
internal static class TaskIcons
{
    internal const int Size = 64;
    private const float Width = 0.15f, Thin = 0.12f;

    // Points from -1 to 1, y up, joined by a line this wide. A single point is a dot.
    private readonly struct Stroke
    {
        internal readonly float Width;
        internal readonly float[] Points;

        internal Stroke(float width, params float[] points)
        {
            Width = width;
            Points = points;
        }
    }

    private static IEnumerable<Stroke> Strokes(FlightTask task)
    {
        switch (task)
        {
            // An arrow down onto the ground.
            case FlightTask.Strike:
                yield return new Stroke(Width, 0f, 0.85f, 0f, -0.4f);
                yield return new Stroke(Width, -0.45f, 0.05f, 0f, -0.42f, 0.45f, 0.05f);
                yield return new Stroke(Width, -0.75f, -0.8f, 0.75f, -0.8f);
                break;
            // The same onto waves.
            case FlightTask.AntiShip:
                yield return new Stroke(Width, 0f, 0.85f, 0f, -0.25f);
                yield return new Stroke(Width, -0.45f, 0.2f, 0f, -0.27f, 0.45f, 0.2f);
                yield return new Stroke(Width, -0.85f, -0.8f, -0.57f, -0.6f, -0.28f, -0.8f, 0f, -0.6f, 0.28f, -0.8f, 0.57f, -0.6f, 0.85f, -0.8f);
                break;
            // Radar waves, struck through.
            case FlightTask.Sead:
                yield return new Stroke(0.3f, -0.6f, -0.6f);
                yield return Arc(-0.6f, -0.6f, 0.65f, 0.65f, 0f, 90f);
                yield return Arc(-0.6f, -0.6f, 1.2f, 1.2f, 0f, 90f);
                yield return new Stroke(Width, -0.75f, 0.8f, 0.8f, -0.75f);
                break;
            // Several arrows for several drones.
            case FlightTask.DroneStrike:
                foreach (float x in new[] { -0.6f, 0f, 0.6f })
                {
                    yield return new Stroke(Thin, x, 0.75f, x, -0.3f);
                    yield return new Stroke(Thin, x - 0.22f, -0.05f, x, -0.32f, x + 0.22f, -0.05f);
                }
                yield return new Stroke(Width, -0.85f, -0.8f, 0.85f, -0.8f);
                break;
            // Closing in from both sides.
            case FlightTask.Intercept:
                yield return new Stroke(Width, -0.85f, 0.6f, -0.35f, 0f, -0.85f, -0.6f);
                yield return new Stroke(Width, 0.85f, 0.6f, 0.35f, 0f, 0.85f, -0.6f);
                yield return new Stroke(0.28f, 0f, 0f);
                break;
            // The racetrack that a patrol flies.
            case FlightTask.Cap:
                yield return Racetrack();
                break;
            case FlightTask.DroneCap:
                yield return Racetrack();
                foreach (float x in new[] { -0.4f, 0f, 0.4f }) yield return new Stroke(0.24f, x, 0f);
                break;
            // Radar waves going out to both sides.
            case FlightTask.Awacs:
                yield return new Stroke(0.32f, 0f, 0f);
                yield return Arc(0f, 0f, 0.45f, 0.45f, -50f, 50f);
                yield return Arc(0f, 0f, 0.45f, 0.45f, 130f, 230f);
                yield return Arc(0f, 0f, 0.85f, 0.85f, -50f, 50f);
                yield return Arc(0f, 0f, 0.85f, 0.85f, 130f, 230f);
                break;
            // A shield.
            case FlightTask.MissileDefence:
                yield return new Stroke(Width, 0f, 0.85f, 0.65f, 0.6f, 0.65f, 0f, 0.42f, -0.48f, 0f, -0.85f,
                    -0.42f, -0.48f, -0.65f, 0f, -0.65f, 0.6f, 0f, 0.85f);
                break;
            // An eye.
            case FlightTask.Recon:
                yield return Arc(0f, -0.65f, 1.07f, 1.07f, 37f, 143f);
                yield return Arc(0f, 0.65f, 1.07f, 1.07f, 217f, 323f);
                yield return new Stroke(0.42f, 0f, 0f);
                break;
            // A parachute and its load.
            case FlightTask.Transport:
                yield return Arc(0f, 0.15f, 0.75f, 0.65f, 0f, 180f);
                yield return new Stroke(Thin, -0.75f, 0.15f, 0.75f, 0.15f);
                yield return new Stroke(Thin, -0.75f, 0.15f, -0.2f, -0.45f);
                yield return new Stroke(Thin, 0.75f, 0.15f, 0.2f, -0.45f);
                yield return new Stroke(0.4f, -0.08f, -0.65f, 0.08f, -0.65f);
                break;
            // A cross in a ring, for the rescue of a pilot.
            case FlightTask.Csar:
                yield return Arc(0f, 0f, 0.82f, 0.82f, 0f, 360f);
                yield return new Stroke(0.22f, 0f, 0.4f, 0f, -0.4f);
                yield return new Stroke(0.22f, -0.4f, 0f, 0.4f, 0f);
                break;
            // Home.
            case FlightTask.Rtb:
                yield return new Stroke(Width, -0.8f, 0f, 0f, 0.75f, 0.8f, 0f);
                yield return new Stroke(Width, -0.52f, 0.2f, -0.52f, -0.75f, 0.52f, -0.75f, 0.52f, 0.2f);
                break;
            default:
                yield return new Stroke(Width, 0f, 0.7f, 0.7f, 0f, 0f, -0.7f, -0.7f, 0f, 0f, 0.7f);
                break;
        }
    }

    private static Stroke Arc(float x, float y, float width, float height, float from, float to) =>
        new(Width, ArcPoints(x, y, width, height, from, to));

    private static float[] ArcPoints(float x, float y, float width, float height, float from, float to)
    {
        const int steps = 16;
        var points = new float[(steps + 1) * 2];
        for (int i = 0; i <= steps; i++)
        {
            double angle = (from + (to - from) * i / steps) * Math.PI / 180.0;
            points[i * 2] = x + width * (float)Math.Cos(angle);
            points[i * 2 + 1] = y + height * (float)Math.Sin(angle);
        }
        return points;
    }

    private static Stroke Racetrack()
    {
        var points = new List<float>(ArcPoints(0.42f, 0f, 0.45f, 0.45f, -90f, 90f));
        points.AddRange(ArcPoints(-0.42f, 0f, 0.45f, 0.45f, 90f, 270f));
        points.Add(points[0]);
        points.Add(points[1]);
        return new Stroke(Width, points.ToArray());
    }

    // How solid each pixel is, from the bottom row up. Everything around the symbol is 0, so transparent.
    internal static byte[] Draw(FlightTask task)
    {
        var alpha = new byte[Size * Size];
        var strokes = new List<Stroke>(Strokes(task));
        const float pixel = 2f / Size;
        for (int row = 0; row < Size; row++)
            for (int column = 0; column < Size; column++)
            {
                float x = (column + 0.5f) * pixel - 1f, y = (row + 0.5f) * pixel - 1f, cover = 0f;
                foreach (Stroke stroke in strokes)
                    cover = Math.Max(cover, (stroke.Width / 2f - Distance(stroke.Points, x, y)) / pixel + 0.5f);
                alpha[row * Size + column] = (byte)(Math.Min(1f, cover) * 255f);
            }
        return alpha;
    }

    // A solid triangle pointing right, for what opens a menu beside it.
    internal static byte[] Triangle()
    {
        var alpha = new byte[Size * Size];
        const float pixel = 2f / Size, back = -0.5f, tip = 0.7f, half = 0.7f;
        float slope = half / (tip - back), length = Length(slope, 1f);
        for (int row = 0; row < Size; row++)
            for (int column = 0; column < Size; column++)
            {
                float x = (column + 0.5f) * pixel - 1f, y = Math.Abs((row + 0.5f) * pixel - 1f);
                float inside = Math.Min(x - back, ((tip - x) * slope - y) / length);
                alpha[row * Size + column] = (byte)(Math.Max(0f, Math.Min(1f, inside / pixel + 0.5f)) * 255f);
            }
        return alpha;
    }

    private static float Distance(float[] points, float x, float y)
    {
        float nearest = Length(x - points[0], y - points[1]);
        for (int i = 2; i < points.Length; i += 2)
        {
            float ax = points[i - 2], ay = points[i - 1], dx = points[i] - ax, dy = points[i + 1] - ay;
            float along = dx * dx + dy * dy;
            float t = along <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (y - ay) * dy) / along));
            nearest = Math.Min(nearest, Length(x - ax - t * dx, y - ay - t * dy));
        }
        return nearest;
    }

    private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
}
