using System;

namespace TaskBoard;

// The outline around the HUD marker of the aircraft you are with, measured from the middle to its sides.
internal static class OutlineShape
{
    // From the game's own pictures, as shares of their width. An aircraft is an even-sided triangle around the middle
    // of its picture, and one you have selected a box that fills it. Both are drawn with a thin line.
    private const float Triangle = 28.9f / 128f, Box = 0.5f, Line = 5f / 128f;

    // All in pixels: where the line begins and ends, `gap` outside a marker `size` wide.
    internal static (float inner, float outer) Of(float size, bool selected, float gap)
    {
        float inner = size * (selected ? Box : Triangle) + gap;
        return (inner, inner + Math.Max(1f, size * Line));
    }

    // How much of its height is left of the outline around others on the same mission, and at least how many times the gap.
    private const float Tip = 0.1f, LeastTip = 2f;

    // Where its line is cut off, above the middle. Its height is three times what its sides are from the middle, or two for a box.
    internal static float Cut(float outer, bool selected, float gap)
    {
        float top = selected ? outer : 2f * outer, height = selected ? 2f * outer : 3f * outer;
        return top - Math.Max(height * Tip, LeastTip * gap);
    }

    // How far above the middle of any marker something clear of it begins.
    internal static float Above(float size, float gap) => size * Box + gap;

    // The short line above an enemy that somebody else has targeted.
    internal static (float width, float height) Tick(float screenHeight) => (Gap(screenHeight), 8f * Gap(screenHeight));

    // With a missile on its way the two lines are further apart, for the rung between them to be seen.
    internal static float ShotApart(float gap) => 2f * gap;

    // How far up a missile is: at the top until it is `top` seconds from its hit, and at the bottom when it hits.
    internal static float ShotAt(float seconds, float top, float height, float gap) => Math.Min(1f, Math.Max(0f, seconds / top)) * (height - gap);
    // What the top stands for with no weapon of your own that can reach.
    internal const float ShotSeconds = 20f;

    // Null while it gets no closer, such as after a miss. One that was only just fired may still have to turn or gain speed.
    internal static float? SecondsToHit(float distance, float closing, float age) => closing > 1f ? distance / closing : age < 5f ? float.PositiveInfinity : null;

    // How long one fired now would take: gaining speed evenly until its motor stops, then holding it. `closing` is how fast
    // the target comes towards you. Null when it never gets there.
    // shortcut: leaves out that it slows down once the motor stops, so long shots take longer; fly the game's drag if that shows.
    internal static float? FlightTime(float distance, float closing, float launch, float top, float burn)
    {
        float boosted = ((launch + top) / 2f + closing) * burn;
        if (distance > boosted) return top + closing > 1f ? burn + (distance - boosted) / (top + closing) : null;
        float gain = (top - launch) / burn, speed = launch + closing;
        if (gain < 0.01f) return distance / speed;
        return ((float)Math.Sqrt(speed * speed + 2f * gain * distance) - speed) / gain;
    }

    // Two pixels, which only grow where pixels are much smaller.
    internal static float Gap(float screenHeight) => Math.Max(2f, (float)Math.Round(1.5f * screenHeight / 1080f));
}
