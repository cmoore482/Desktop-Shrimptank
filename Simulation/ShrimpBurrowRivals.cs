using Desktop_Shrimptank.Services;
namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Crawdads hold burrows. Anything else that comes down a held burrow gets chased back out.
/// When two crawdads are both down in the chamber they square up face to face for a short spar,
/// which the resident wins 7 times in 10. The loser then walks back out on its own.
/// </summary>
public sealed partial class Shrimp
{
    /// <summary>Leaving a burrow because it was chased or beaten.</summary>
    private bool _evicted;
    /// <summary>Chased out (an intruder): scurries out fast and bolts. Spar losers just walk out.</summary>
    private bool _hurry;
    /// <summary>After being chased out, stay away from burrows for a while.</summary>
    private double _burrowBan;
    private double _sparTimer;
    private Shrimp? _sparWith;
    private bool _sparRoller;
    private double _sparHomeX;

    /// <summary>True while two crawdads are squaring off (claws up, shoving).</summary>
    public bool IsSparring => _sparTimer > 0;

    private void ClaimBurrowIfFree(Burrow b)
    {
        if (Type.Territorial && !HoldsBurrow(b.Resident, b)) b.Resident = this;
    }

    private static bool HoldsBurrow(Shrimp? s, Burrow b) => s is not null && s.InBurrow && s._burrow == b && !s._evicted;

    /// <summary>Returns true when this frame was used up by chasing or sparring.</summary>
    private bool UpdateBurrowRivals(double dt, TankSimulation tank, Burrow b)
    {
        if (_sparTimer > 0)
        {
            _sparTimer -= dt;
            var other = _sparWith;
            if (other is null || !other.InBurrow) { _sparTimer = 0; _sparWith = null; return false; }
            // Face to face the whole time: claws snapping and pushing in and out together.
            Facing = other._sparHomeX > _sparHomeX ? 1 : -1;
            Frame = (int)(_sparTimer * 10) % 2;
            X = _sparHomeX + Facing * (Math.Sin(_sparTimer * 18) + 1) * 1.5;
            if (_sparTimer <= 0 && _sparRoller) ResolveSpar(tank, b);
            return true;
        }
        if (_evicted) return false;   // just get out

        var resident = b.Resident;
        if (resident == this || !HoldsBurrow(resident, b)) { ClaimBurrowIfFree(b); return false; }

        // Someone else holds this burrow.
        if (Type.Territorial)
        {
            // Only once both are down in the chamber together.
            if (_inChamber && resident!._inChamber && resident._sparTimer <= 0) StartSpar(resident, tank, b);
        }
        else
        {
            double dx = resident!.X - X, dy = resident.Y - Y;
            if (dx * dx + dy * dy < 40 * 40)
            {
                // The crawdad spots the intruder and lunges; the intruder turns tail.
                resident.LungeAt(X, b);
                Evict(b, hurry: true);
                return true;
            }
        }
        return false;
    }

    private void StartSpar(Shrimp resident, TankSimulation tank, Burrow b)
    {
        double t = 1.8 + tank.Rng.NextDouble() * 0.4;   // about 2 seconds
        // Square up: side by side in the middle of the chamber, facing each other.
        double mid = Math.Clamp((X + resident.X) / 2, b.ChamberSpan.Left, b.ChamberSpan.Right);
        int side = X <= resident.X ? -1 : 1;
        double gap = Math.Max(7, ArtWidth * 0.4);
        _sparHomeX = mid + side * gap;
        resident._sparHomeX = mid - side * gap;
        X = _sparHomeX; resident.X = resident._sparHomeX;
        Facing = -side; resident.Facing = side;
        Y = resident.Y = b.Path[^1].Y;

        _digSide = resident._digSide = 0;
        _sparTimer = resident._sparTimer = t;
        _sparWith = resident;
        resident._sparWith = this;
        _sparRoller = true;           // one of the two decides the result
        resident._sparRoller = false;
    }

    private void ResolveSpar(TankSimulation tank, Burrow b)
    {
        var challenger = this;
        var resident = _sparWith;
        _sparWith = null;
        if (resident is null) return;
        resident._sparWith = null;
        resident._sparTimer = 0;
        bool residentWins = tank.Rng.NextDouble() < 0.7;
        var winner = residentWins ? resident : challenger;
        var loser = residentWins ? challenger : resident;
        b.Resident = winner;
        winner._timer = Math.Max(winner._timer, 10);   // the winner settles in
        loser.Evict(b, hurry: false);
    }

    /// <summary>The resident darts a few pixels towards whoever came in.</summary>
    private void LungeAt(double x, Burrow b)
    {
        Facing = x > X ? 1 : -1;
        if (_inChamber) _targetX = Math.Clamp(x, b.ChamberSpan.Left, b.ChamberSpan.Right);
    }

    /// <summary>Turn round and head back up the tunnel and out of the mound.</summary>
    private void Evict(Burrow b, bool hurry)
    {
        _evicted = true;
        _digSide = 0;
        _hurry = hurry;
        _burrowBan = hurry ? 25 : 40;
        _sparTimer = 0;
        _sparWith = null;
        if (_inChamber)
        {
            _inChamber = false;
            _pathIndex = b.Path.Count - 1;
        }
        else if (_pathDir > 0)
        {
            _pathIndex = Math.Max(0, _pathIndex - 1);   // back to the point it just passed
        }
        _pathDir = -1;
    }
}
