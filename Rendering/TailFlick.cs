using Desktop_Shrimptank.Simulation;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// The escape move: a startled shrimp snaps its tail down and forward under its body, which shoots it backwards.
/// The tail end of the sprite curls round a point in the middle of the body, more the further back it is,
/// then straightens again.
/// </summary>
public static class TailFlick
{
    public const double Duration = 0.24;
    private const double Snap = 0.06;                 // seconds to curl in; the rest is uncurling
    private const double SmearTime = 0.14;            // the trail of afterimages behind the first burst
    private const double MaxCurl = 140 * Math.PI / 180;

    public static bool Wants(Shrimp s) =>
        s.State == ShrimpState.Flee && s.FleeTime < Duration && !s.Type.IsSnail && !s.Type.IsCrab && !s.Type.RunsWhenScared
        && !s.Type.Territorial
        && SpriteLibrary.GetLoop(s.Type.Id, "swim") is null;   // critters with their own swim loop (scuds) use that instead

    public static void Draw(Shrimp s, PixelSprite sprite, PixelBuffer buf)
    {
        double t = s.FleeTime;
        // Smear: faded copies of just the tail where it was a moment ago, tracing the arc it whips through.
        if (t < SmearTime)
        {
            double fade = 1 - t / SmearTime;
            for (int k = 3; k >= 1; k--)
                DrawPose(s, sprite, buf, Math.Max(0, t - k * 0.02), 0.5 * fade / k, tailOnly: true);
        }
        DrawPose(s, sprite, buf, t, 1, tailOnly: false);
    }

    private static void DrawPose(Shrimp s, PixelSprite sprite, PixelBuffer buf, double t, double alpha, bool tailOnly)
    {
        double offsetX = 0;
        double curl = t < Snap ? t / Snap : 1 - (t - Snap) / (Duration - Snap);
        curl = MaxCurl * Math.Clamp(curl, 0, 1);
        int w = sprite.Width, h = sprite.Height;
        bool flip = s.DrawFacing < 0;
        double left = Math.Round(s.X + offsetX) - w / 2, top = Math.Round(s.Y) - h + 1;
        // The joint between head and tail. Tail-draggers (bamboo shrimp) say where their tail starts; the long tail
        // curls a bit less so it doesn't sweep through the fans.
        bool longTail = !double.IsNaN(s.Type.TailBendFrom);
        double px = longTail ? w / 2.0 + s.Type.TailBendFrom : w * 0.55, py = h * 0.62;
        if (longTail) curl *= 0.55;
        double reach = px * (longTail ? 0.85 : 0.55);  // the curl builds up over this many pixels behind the joint
        double tuck = 1 - 0.25 * curl / MaxCurl;       // the tail folds in on itself as it curls, so it looks shorter
        var done = new HashSet<int>();                 // each screen pixel is painted once per pass, so see-through art (ghost shrimp) stays see-through
        for (int pass = 0; pass < 2; pass++, done.Clear())   // tail first, then the front over it (the tail tucks underneath)
        for (int sy = 0; sy < h; sy++)
        for (int sxi = 0; sxi < w; sxi++)
        {
            bool isTail = sxi + 0.5 < px;
            if (isTail != (pass == 0)) continue;
            if (tailOnly && !isTail) continue;
            uint c = sprite.Pixels[sy * w + sxi];
            if ((c >> 24) == 0) continue;
            for (int q = 0; q < 9; q++)
            {
                double sx = sxi + (1 + 2 * (q % 3)) / 6.0, syy = sy + (1 + 2 * (q / 3)) / 6.0;
                double rx = sx, ry = syy;
                if (isTail)
                {
                    double a = -curl * Math.Min(1, (px - sx) / reach);   // negative: the tail swings down
                    double dx = (sx - px) * tuck, dy = syy - py, ca = Math.Cos(a), sa = Math.Sin(a);
                    rx = px + dx * ca - dy * sa;
                    ry = py + dx * sa + dy * ca;
                }
                double ox = flip ? w - rx : rx;
                int X = (int)Math.Floor(left + ox), Y = (int)Math.Floor(top + ry);
                if (alpha < 1 && q != 4) continue;                          // one sample per pixel for the faint copies
                if (!done.Add(Y * 4096 + X)) continue;
                buf.BlendAlpha(X, Y, c & 0xFFFFFF, alpha * ((c >> 24) / 255.0));
            }
        }
    }
}
