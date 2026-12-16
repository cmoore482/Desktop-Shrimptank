namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Filter feeders don't swim up to their perches: they walk to the nearest log, rock or hut and climb
/// up its side, following its outline, then walk across the top to their spot. They never climb the glass.
/// </summary>
public sealed partial class Shrimp
{
    private readonly List<(double X, double Y)> _climbPath = new();
    private int _climbIndex;
    private (int X, int Y) _climbSpot;

    /// <summary>Walk over and climb to a ledge. False if there is nowhere to climb.</summary>
    private bool TryClimbToPerch(TankSimulation tank)
    {
        if (tank.BestClimbSpot(this, Edge) is not { } spot) return false;
        if (!IsOnFloor) return false;
        BuildClimbPath(tank, spot);
        if (_climbPath.Count == 0) return false;
        _climbSpot = spot;
        _climbIndex = 0;
        _food = null;
        _hideAt = null;
        State = ShrimpState.ClimbDecor;
        _timer = 60;
        return true;
    }

    /// <summary>
    /// Floor point beside the decor, then up its side row by row (feet against the outermost solid pixel on
    /// the side it walks up), then across the top to the spot.
    /// </summary>
    private void BuildClimbPath(TankSimulation tank, (int X, int Y) spot)
    {
        _climbPath.Clear();
        int side = X <= spot.X ? -1 : 1;          // which side of the decor it walks up
        int floor = (int)Math.Round(Y);
        int lastX = int.MinValue;
        for (int y = floor; y >= spot.Y; y--)
        {
            // Start under the spot and move outwards (towards the side it climbs) to the edge of the solid,
            // so the path stays on this piece of decor and whatever it sits on, not some other rock further out.
            int x = spot.X, hit = int.MinValue;
            for (int k = 0; k < 25 && !tank.IsSolid(x, y); k++) x += side;     // under an overhang: find the wall
            if (tank.IsSolid(x, y))
            {
                for (int k = 0; k < 120 && tank.IsSolid(x + side, y); k++) x += side;
                hit = x;
            }
            if (hit == int.MinValue) continue;   // nothing solid in this row near the spot
            int feet = hit + side;              // stand just outside it
            if (_climbPath.Count == 0) _climbPath.Add((feet, Math.Min(floor, y + 1)));  // walk to the foot of it
            if (Math.Abs(feet - lastX) >= 1 || (floor - y) % 2 == 0) _climbPath.Add((feet, y));
            lastX = feet;
        }
        if (_climbPath.Count == 0) return;
        // Over the lip and across the top.
        var top = _climbPath[^1];
        _climbPath.Add((top.X - side * 2, spot.Y));
        _climbPath.Add((spot.X, spot.Y));
    }

    private void UpdateClimb(double dt, TankSimulation tank)
    {
        Animate(0.16);
        if (_climbIndex >= _climbPath.Count || _timer <= 0) { FinishClimb(tank); return; }
        var (tx, ty) = _climbPath[_climbIndex];
        // Floor walking at normal speed, climbing a little slower.
        double speed = _climbIndex == 0 ? Type.WalkSpeed : Type.WalkSpeed * 0.7;
        if (MoveTowards(tx, ty, speed, dt, tank)) _climbIndex++;
    }

    private void FinishClimb(TankSimulation tank)
    {
        _climbPath.Clear();
        X = _climbSpot.X;
        Y = _climbSpot.Y;
        if (tank.IsStandSpot(_climbSpot.X, _climbSpot.Y))
        {
            IsPerched = true;
            if (tank.HasCurrent && Type.FilterFeeder) Facing = -tank.CurrentDir;   // fans into the flow
            Begin(ShrimpState.Graze, tank);
        }
        else Begin(ShrimpState.Sink, tank);
    }

    /// <summary>Lean along the side being climbed: like the burrow, the path is the terrain.</summary>
    private double ClimbTilt()
    {
        if (_climbIndex <= 0 || _climbIndex >= _climbPath.Count) return 0;
        var from = _climbPath[_climbIndex - 1];
        var to = _climbPath[_climbIndex];
        double dx = to.X - from.X, dy = to.Y - from.Y;
        if (Math.Abs(dx) + Math.Abs(dy) < 0.5) return Tilt;
        // Facing set by the walk towards the decor; going up the side gives -90 (or 90 mirrored).
        return Math.Clamp(Facing * Math.Atan2(dy, Math.Max(Math.Abs(dx), 0.001)) * 180 / Math.PI, -90, 90);
    }
}
