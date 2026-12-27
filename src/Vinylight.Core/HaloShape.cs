namespace Vinylight.Core;

/// <summary>A light with a tail that travels around the screen.</summary>
public static class HaloShape
{
    private const double Front = 0.035, Rest = 0.05;

    /// <summary>The strength at one place, from 0 to 1. All places are shares of the way around, clockwise from the top left.</summary>
    /// <param name="tail">How much of the way around the tail covers.</param>
    public static double At(double place, double head, double tail, bool clockwise)
    {
        double behind = clockwise ? head - place : place - head;
        behind -= Math.Floor(behind);
        double light = behind < tail ? Math.Pow(1 - behind / tail, 1.1) : 0;
        // A soft front, because a sharp one would jump from pixel to pixel.
        double ahead = 1 - behind;
        if (ahead < Front) light = Math.Max(light, Ease(1 - ahead / Front));
        return Rest + (1 - Rest) * light;
    }

    /// <summary>How far a point lies along the edge of the screen, clockwise from the top left. Points further in count for the nearest edge.</summary>
    /// <param name="x">0 at the left to 1 at the right.</param>
    /// <param name="y">0 at the top to 1 at the bottom.</param>
    /// <param name="aspect">Width divided by height.</param>
    public static double Along(double x, double y, double aspect)
    {
        double dx = 2 * x - 1, dy = 2 * y - 1, across = aspect / (2 * aspect + 2), down = 0.5 - across;
        if (Math.Abs(dy) >= Math.Abs(dx))
        {
            double t = dy == 0 ? 0.5 : (dx / Math.Abs(dy) + 1) / 2;
            return dy < 0 ? across * t : across + down + across * (1 - t);
        }
        double v = (dy / Math.Abs(dx) + 1) / 2;
        return dx > 0 ? across + down * v : 2 * across + down + down * (1 - v);
    }

    private static double Ease(double x) => x * x * (3 - 2 * x);
}
