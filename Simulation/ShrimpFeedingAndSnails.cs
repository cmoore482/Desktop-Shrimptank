using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

/// <summary>Cucumber feeding, and the extra behaviour snails have (wall climbing, retracting, burrowing).</summary>
public sealed partial class Shrimp
{
    /// <summary>How far in front of its middle a critter's mouth is, so it stands with its head over food.</summary>
    private double MouthOffset => Type.IsSnail ? Math.Max(6, SpriteLibrary.GetFrame(Type.Id, 0).Width / 2 - 4)
        : Type.IsCrab ? 0 : Math.Max(13, ArtWidth / 2 - 12);

    // ---------- Cucumber ----------

    /// <summary>Where on the cucumber slice this critter clings, relative to the slice centre.</summary>
    private (double Dx, double Dy)? _cucumberSpot;

    private static bool HasLandedFood(TankSimulation tank)
    {
        foreach (var f in tank.Food) if (f.Landed) return true;
        return false;
    }

    private bool TryGoToCucumber(TankSimulation tank)
    {
        var c = tank.Cucumber;
        if (c is null || (!Type.CanSwim && !Type.IsSnail && !Type.IsCrab)) return false;   // the crawdad can't reach it
        int clinging = 0;
        foreach (var s in tank.Shrimp) if (s._cucumberSpot is not null) clinging++;
        if (clinging >= 8) return false;

        var rng = tank.Rng;
        double r = c.Radius;
        double side = rng.Next(2) == 0 ? -1 : 1;
        double dx = side * (Type.IsSnail ? 2 + rng.NextDouble() * r : 4 + rng.NextDouble() * (r + 4));
        double dy = -r + 6 + rng.NextDouble() * (2 * r - 4);
        if (Type.IsCrab)
        {
            // Crabs don't swim: they walk to the skewer, climb up it and hang on under the slice.
            if (!IsOnFloor) return false;
            _cucumberSpot = (side * (1 + rng.NextDouble() * 2), r - 1);
            _climbStick = true;
            IsPerched = false;
            _food = null;
            _hideAt = null;
            _targetX = c.X;
            Begin(ShrimpState.Wander, tank);
            return true;
        }
        _cucumberSpot = (dx, dy);
        IsPerched = false;
        _food = null;
        _hideAt = null;
        _targetX = c.X + dx;
        _targetY = c.SliceY + dy;
        Begin(ShrimpState.Swim, tank);
        return true;
    }

    private void BeginCucumber(TankSimulation tank)
    {
        if (tank.Cucumber is null) { _cucumberSpot = null; Begin(ShrimpState.Sink, tank); return; }
        State = ShrimpState.EatCucumber;
        _timer = Type.IsSnail ? 30 + tank.Rng.NextDouble() * 50 : 15 + tank.Rng.NextDouble() * 25;
    }

    private void UpdateCucumber(double dt, TankSimulation tank)
    {
        var c = tank.Cucumber;
        if (c is null || _cucumberSpot is not { } spot || _timer <= 0)
        {
            _cucumberSpot = null;
            Begin(ShrimpState.Sink, tank);
            return;
        }
        // Hold on to the slice; it shrinks as it's eaten, so cling a bit closer.
        double reach = c.Radius + 6;
        X = c.X + Math.Clamp(spot.Dx, -reach, reach);
        Y = c.SliceY + Math.Clamp(spot.Dy, -c.Radius + 4, c.Radius + 2);
        Facing = X < c.X ? 1 : -1;
        Animate(Type.IsSnail ? 0.5 : 0.2);
        c.Amount -= (Type.IsSnail ? 0.0008 : 0.0015) * dt;
        if (tank.Rng.NextDouble() < dt * 0.8) tank.AddCrumb(c.X + (tank.Rng.NextDouble() - 0.5) * c.Radius, c.SliceY);
    }

    // ---------- Snails ----------

    private double _retract;
    private bool _toWall, _wallUp, _wallPause;
    private double _wallTop;

    /// <summary>-1 on the left glass, +1 on the right glass.</summary>
    public int WallSide { get; private set; }
    /// <summary>True while crawling up the glass (false = heading down).</summary>
    public bool WallUp => _wallUp;
    public bool IsOnWall => State == ShrimpState.ClimbWall;
    public bool IsOnCeiling => State == ShrimpState.Ceiling;
    private bool _goCeiling;
    /// <summary>How many pixels of a trumpet snail are under the substrate.</summary>
    public double BuryDepth { get; private set; }

    private void Retract()
    {
        _retract = 4 + Random.Shared.NextDouble() * 4;
        Frame = 0;
    }

    /// <summary>Runs before the normal update. Returns true if the snail is busy hiding in its shell.</summary>
    private bool UpdateSnailFirst(double dt, TankSimulation tank)
    {
        if (_retract <= 0 || State is ShrimpState.Swim or ShrimpState.Sink) return false;
        _retract -= dt;
        _timer += dt; // the pause doesn't use up its current activity
        Frame = 0;
        return true;
    }

    private void ChooseNextSnail(TankSimulation tank)
    {
        var rng = tank.Rng;
        _toWall = false;

        if (tank.Cucumber is not null && rng.NextDouble() < Type.Appetite * 0.5 && TryGoToCucumber(tank)) return;
        if (IsOnFloor && HasLandedFood(tank) && rng.NextDouble() < Type.Appetite) { Begin(ShrimpState.SeekFood, tank); return; }

        if (Type.Burrower && IsOnFloor && rng.NextDouble() < 0.12)
        {
            State = ShrimpState.Buried;
            _timer = 20 + rng.NextDouble() * 40;
            return;
        }

        if (IsOnFloor && rng.NextDouble() < Type.ClimbChance)
        {
            // Crawl to the nearer side glass, then up it.
            int y = (int)Y;
            double left = tank.RowLeft(y) + Edge, right = tank.RowRight(y) - Edge;
            WallSide = X - left < right - X ? -1 : 1;
            _targetX = WallSide < 0 ? left : right;
            _toWall = true;
            Begin(ShrimpState.Wander, tank);
            return;
        }

        double roll = rng.NextDouble();
        if (roll < 0.25) { Begin(ShrimpState.Rest, tank); return; }
        if (roll < 0.6) { Begin(ShrimpState.Graze, tank); return; }

        if (IsPerched && rng.NextDouble() < 0.25)
        {
            IsPerched = false;
            Begin(ShrimpState.Sink, tank); // drop off the rock
            return;
        }
        if (!IsPerched && rng.NextDouble() < Type.PerchChance * 0.3 && tank.RandomPerch(Edge) is { } spot)
        {
            _swimToPerch = true; // glides up the rock face
            _targetX = spot.X;
            _targetY = spot.Y;
            Begin(ShrimpState.Swim, tank);
            return;
        }

        _targetX = tank.ClampX(X + (rng.NextDouble() - 0.5) * (IsPerched ? 30 : 90), Y, Edge);
        if (!IsPerched) _targetDepth = Math.Clamp(Depth + (rng.NextDouble() - 0.5) * 0.4, 0, 1);
        Begin(ShrimpState.Wander, tank);
    }

    /// <summary>Called when a Wander ends. Returns true if it started something else instead.</summary>
    private bool SnailArrived(TankSimulation tank)
    {
        if (!_toWall) return false;
        _toWall = false;
        State = ShrimpState.ClimbWall;
        _wallUp = true;
        _wallPause = false;
        // Half the time they go all the way up and onto the "ceiling" (the underside of the water surface).
        _goCeiling = tank.Rng.NextDouble() < 0.5;
        _wallTop = _goCeiling ? CeilingY(tank) : tank.WaterTop + 10 + tank.Rng.NextDouble() * Math.Max(10, tank.SubstrateTop - tank.WaterTop - 40);
        Y = tank.FloorY(Depth) - 10;
        return true;
    }

    private void UpdateWall(double dt, TankSimulation tank)
    {
        double floorCentre = tank.FloorY(Depth) - 10;
        if (_wallPause)
        {
            Animate(0.8);
            if (_timer <= 0) { _wallPause = false; _wallUp = false; }
        }
        else
        {
            Animate(0.4);
            Y += (_wallUp ? -1 : 1) * Type.WalkSpeed * dt;
            if (tank.Rng.NextDouble() < dt * 0.03)
            {
                // Loses its grip and slowly drifts back down.
                _vx = -WallSide * 6;
                _goCeiling = false;
                Begin(ShrimpState.Sink, tank);
                return;
            }
            if (_wallUp && Y <= _wallTop && _goCeiling)
            {
                // Round the corner onto the ceiling and glide along it upside down.
                State = ShrimpState.Ceiling;
                Y = CeilingY(tank);
                Facing = -WallSide;
                _targetX = tank.ClampX(X - WallSide * (30 + tank.Rng.NextDouble() * tank.Width * 0.6), Y, Edge);
                _timer = 40;
                return;
            }
            if (_wallUp && Y <= _wallTop)
            {
                _wallPause = true;
                _timer = 5 + tank.Rng.NextDouble() * 15; // grazing algae off the glass
            }
            else if (!_wallUp && Y >= floorCentre)
            {
                Y = tank.FloorY(Depth);
                X = tank.ClampX(X + (WallSide < 0 ? Edge : -Edge), Y, Edge);
                ChooseNext(tank);
                return;
            }
        }
        // Feet against the glass; facing up or down the wall (the renderer turns the sprite sideways).
        int row = (int)Math.Clamp(Y, 0, tank.Height - 1);
        X = WallSide < 0 ? tank.RowLeft(row) + 1 : tank.RowRight(row) - 1;
        bool goingUp = _wallUp && !_wallPause;
        Facing = WallSide < 0 ? (goingUp || _wallPause ? -1 : 1) : (goingUp || _wallPause ? 1 : -1);
    }

    /// <summary>Centre height of a snail hanging under the water surface.</summary>
    private double CeilingY(TankSimulation tank) => tank.WaterTop + 2;

    private void UpdateCeiling(double dt, TankSimulation tank)
    {
        Animate(0.45);
        Y = CeilingY(tank);
        double dx = _targetX - X;
        if (tank.Rng.NextDouble() < dt * 0.02) { Begin(ShrimpState.Sink, tank); return; } // lets go mid-glide
        if (Math.Abs(dx) > 0.5 && _timer > 0)
        {
            Facing = dx > 0 ? 1 : -1;
            X += Math.Sign(dx) * Math.Min(Math.Abs(dx), Type.WalkSpeed * dt);
            return;
        }
        // Arrived: either let go and drift down (snails really do this), or crawl to the nearest glass and climb down.
        if (tank.Rng.NextDouble() < 0.5)
        {
            Begin(ShrimpState.Sink, tank);
            return;
        }
        int row = (int)Y;
        WallSide = X - tank.RowLeft(row) < tank.RowRight(row) - X ? -1 : 1;
        double wallX = WallSide < 0 ? tank.RowLeft(row) + Edge : tank.RowRight(row) - Edge;
        if (Math.Abs(wallX - X) > 1) { _targetX = wallX; _timer = 40; return; }
        Y = tank.WaterTop + 12;
        State = ShrimpState.ClimbWall;
        _wallUp = false;
        _wallPause = false;
        _goCeiling = false;
    }

    // ---------- Lining up with the ground ----------

    /// <summary>
    /// Rotation in degrees, clockwise, around the feet: 0 = upright on flat ground, 90 / -90 = on the left / right glass,
    /// 180 = upside down on the ceiling. Slopes, tunnels and swimming give angles in between.
    /// </summary>
    public double Tilt { get; private set; }

    /// <summary>On the ceiling the sprite is upside down, so it has to face the other way to look like it's going forwards.</summary>
    public int DrawFacing => State == ShrimpState.Ceiling ? -Facing : Facing;

    private double _lastX, _lastY;

    private void UpdateTilt(double dt, TankSimulation tank)
    {
        double target = 0;
        double mx = X - _lastX, my = Y - _lastY;
        _lastX = X; _lastY = Y;
        if (RidingOn is not null) { Tilt = 0; return; }
        switch (State)
        {
            case ShrimpState.ClimbWall: target = WallSide < 0 ? 90 : -90; break;
            case ShrimpState.Ceiling: target = 180; break;
            case ShrimpState.Burrowing:
                target = BurrowTilt();
                break;
            case ShrimpState.ClimbDecor:
                target = ClimbTilt();
                break;
            case ShrimpState.EatCucumber:
                // Hug the round slice: lean in towards its middle.
                if (tank.Cucumber is { } c)
                    target = Math.Clamp(Facing * Math.Atan2(c.SliceY - Y, Math.Max(Math.Abs(c.X - X), 0.001)) * 180 / Math.PI, -50, 50);
                break;
            case ShrimpState.Swim when Type.IsCrab:
                target = 0;                                     // climbing the skewer: stays upright
                break;
            case ShrimpState.Swim when AtSurface || Type.Plankton:
                target = 0;                                     // its surface pose is already drawn tail-up
                break;
            case ShrimpState.Swim or ShrimpState.Sink or ShrimpState.Flee when Type.Boatman:
                // Points nose-first wherever it is going, right up to near-vertical when it rises or dives.
                if (Math.Abs(mx) + Math.Abs(my) > 0.01)
                    target = Math.Clamp(Facing * Math.Atan2(my, Math.Max(Math.Abs(mx), 0.001)) * 180 / Math.PI, -75, 75);
                else target = Tilt;
                break;
            case ShrimpState.Swim:
                if (Math.Abs(mx) + Math.Abs(my) > 0.01)
                    target = Math.Clamp(Facing * Math.Atan2(my, Math.Max(Math.Abs(mx), 0.001)) * 180 / Math.PI, -35, 35);
                else target = Tilt;
                break;
            default:
                if (IsPerched || IsOnFloor) target = GroundSlope(tank);
                break;
        }
        double step = 240 * dt;
        Tilt += Math.Clamp(target - Tilt, -step, step);
    }

    /// <summary>
    /// Slope of whatever is under the feet, felt at the front and back of the body. Works on logs, rocks, hut roofs
    /// and the floor (which is flat, so 0). Steps too tall to be a slope are ignored.
    /// </summary>
    private double GroundSlope(TankSimulation tank)
    {
        if (!IsPerched) return 0;
        int x = (int)Math.Round(X);
        int half = Type.IsSnail ? 5 : Type.Territorial ? 9 : !double.IsNaN(Type.TailBendFrom) ? 17 : 8;
        int? yl = tank.StandSpotNear(x - half, Y, 6), yr = tank.StandSpotNear(x + half, Y, 6);
        // Hanging over an edge: feel from the middle instead, so it tips over the lip a little.
        // A jump bigger than the body is a step (a hut wall, the end of a log), not a slope: ignore that side.
        if (yl is int l && Math.Abs(l - Y) > half) yl = null;
        if (yr is int r && Math.Abs(r - Y) > half) yr = null;
        if (yl is null && yr is null) return 0;
        yl ??= (int)Math.Round(Y);
        yr ??= (int)Math.Round(Y);
        return Math.Clamp(Math.Atan2(yr.Value - yl.Value, 2 * half) * 180 / Math.PI, -55, 55);
    }

    /// <summary>
    /// Down a burrow the tunnel itself is the terrain: follow the line of the shaft and slope it is on,
    /// and sit level on the flat chamber floor.
    /// </summary>
    private double BurrowTilt()
    {
        if (_burrow is not { } b || _inChamber) return 0;
        int i = Math.Clamp(_pathIndex, 0, b.Path.Count - 1);
        // The section being walked runs from the previous path point to the next one.
        (double X, double Y) from = _pathIndex - _pathDir >= 0 && _pathIndex - _pathDir < b.Path.Count
            ? b.Path[_pathIndex - _pathDir]
            : (X, Y);
        var to = b.Path[i];
        double dx = to.X - from.X, dy = to.Y - from.Y;
        if (Math.Abs(dx) + Math.Abs(dy) < 0.5) { dx = to.X - X; dy = to.Y - Y; }
        if (Math.Abs(dx) + Math.Abs(dy) < 0.5) return Tilt;
        // Going down the slope head first (or backing up it) leans the nose the same way the tunnel runs.
        double a = Math.Atan2(dy, Math.Max(Math.Abs(dx), 0.001)) * 180 / Math.PI;
        // Straight shafts: stay at a steep scramble rather than flat sideways.
        return Math.Clamp(Facing * a, -80, 80);
    }

    private void UpdateBuried(double dt, TankSimulation tank)
    {
        int h = SpriteLibrary.GetFrame(Type.Id, 0).Height;
        Frame = 0;
        if (_timer > 0) BuryDepth = Math.Min(h - 3, BuryDepth + 2 * dt);   // dig in, leaving the shell tip showing
        else
        {
            BuryDepth -= 2 * dt;                                             // dig back out
            if (BuryDepth <= 0) { BuryDepth = 0; ChooseNext(tank); }
        }
    }

    /// <summary>Clears snail and cucumber activity when the tank is rebuilt.</summary>
    private void ResetExtras()
    {
        _cucumberSpot = null;
        _toWall = false;
        BuryDepth = 0;
        _climbPath.Clear();
        if (State is ShrimpState.ClimbWall or ShrimpState.Ceiling or ShrimpState.Buried or ShrimpState.EatCucumber or ShrimpState.ClimbDecor) State = ShrimpState.Sink;
    }
}
