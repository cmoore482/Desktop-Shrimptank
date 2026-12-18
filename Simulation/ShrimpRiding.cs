using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Small shrimp (and scuds) sometimes hop onto a bamboo shrimp's back while it sits fanning, rest or pick at it
/// for a while, and slide off when it moves.
/// </summary>
public sealed partial class Shrimp
{
    private Shrimp? _rideOn;
    private int _rideCol;          // which column of the host's art it sits over (art coordinates, facing right)
    private bool _riding;          // false while still swimming over to it
    private double _rideTime;

    /// <summary>The critter it is sitting on, if any (drawn after its host so it sits on top).</summary>
    public Shrimp? RidingOn => _riding ? _rideOn : null;

    private bool CanRide => (Type.Genus is ShrimpGenus.Neocaridina or ShrimpGenus.Caridina || Type.Id == "scud")
                            && Type.CanSwim && !Type.FilterFeeder;

    /// <summary>A host that's sitting still is a good seat.</summary>
    private static bool HostStill(Shrimp h) => h.State is ShrimpState.Graze or ShrimpState.Rest && !h.IsHidden && h.Tilt is > -10 and < 10;

    /// <summary>Where a rider sitting over column `col` of the host's art has its feet.</summary>
    private static (double X, double Y)? Seat(Shrimp host, int col)
    {
        var art = SpriteLibrary.GetFrame(host.Type.Id, 0);
        int w = art.Width, h = art.Height;
        int top = -1;
        for (int y = 0; y < h; y++) if ((art.Pixels[y * w + col] >> 24) != 0) { top = y; break; }
        if (top < 0) return null;
        double left = Math.Round(host.X) - w / 2, artTop = Math.Round(host.Y) - h + 1;
        int sx = host.DrawFacing < 0 ? w - 1 - col : col;
        return (left + sx, artTop + top - 1);
    }

    private bool TryRide(TankSimulation tank)
    {
        if (!CanRide) return false;
        var hosts = tank.Shrimp.Where(h => h != this && h.Type.FilterFeeder && h.Type.FanDX > 0 && HostStill(h)
                                           && !tank.Shrimp.Any(o => o._rideOn == h)).ToList();
        if (hosts.Count == 0) return false;
        var host = hosts[tank.Rng.Next(hosts.Count)];
        var art = SpriteLibrary.GetFrame(host.Type.Id, 0);
        // Sit on the body, not the fans or tail tip: the middle stretch of the art behind the fans.
        int lo = (int)(art.Width * 0.30), hi = (int)(art.Width * 0.62);
        _rideCol = lo + tank.Rng.Next(Math.Max(1, hi - lo));
        if (Seat(host, _rideCol) is not { } seat) return false;
        _rideOn = host; _riding = false;
        _targetX = seat.X; _targetY = seat.Y;
        IsPerched = false;
        Facing = seat.X >= X ? 1 : -1;
        Begin(ShrimpState.Swim, tank);
        _timer = 15;
        return true;
    }

    /// <summary>Runs while heading for or sitting on a host; returns true when it has taken over this frame.</summary>
    private bool UpdateRiding(double dt, TankSimulation tank)
    {
        if (_rideOn is not { } host) return false;
        bool hostOk = HostStill(host) && tank.Shrimp.Contains(host);
        if (!_riding)
        {
            if (State != ShrimpState.Swim || !hostOk) { _rideOn = null; return false; }
            if (Seat(host, _rideCol) is not { } s) { _rideOn = null; return false; }
            _targetX = s.X; _targetY = s.Y;                  // keep aiming at the seat
            if (Math.Abs(X - s.X) + Math.Abs(Y - s.Y) < 1.5)
            {
                _riding = true;
                _rideTime = 15 + tank.Rng.NextDouble() * 35;
                IsPerched = true;
                Facing = host.DrawFacing;
                Begin(tank.Rng.NextDouble() < 0.5 ? ShrimpState.Graze : ShrimpState.Rest, tank);
                X = s.X; Y = s.Y;
                return true;
            }
            return false;
        }
        _rideTime -= dt;
        if (State == ShrimpState.Flee) { _rideOn = null; _riding = false; return false; }
        if (!hostOk || _rideTime <= 0 || Seat(host, _rideCol) is not { } seat)
        {
            // The host moved off (or it got bored): slide off and drift down.
            _rideOn = null; _riding = false;
            IsPerched = false;
            _vx = (tank.Rng.NextDouble() - 0.5) * 20;
            _dropThrough = 0.6;
            Begin(ShrimpState.Sink, tank);
            return true;
        }
        X = seat.X; Y = seat.Y;
        if (tank.Rng.NextDouble() < dt / 6) Begin(State == ShrimpState.Graze ? ShrimpState.Rest : ShrimpState.Graze, tank);
        return true;
    }
}
