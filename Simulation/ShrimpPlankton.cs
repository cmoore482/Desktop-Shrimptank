using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Daphnia (water fleas) live out in open water: a quick hop with each stroke of their big antennae,
/// then a slow sink, drifting about the tank. They never settle on the floor.
/// </summary>
public sealed partial class Shrimp
{
    private double _hopTimer, _hopLeft, _pkTargetX = double.NaN, _pkTargetY;

    /// <summary>Takes over the whole update for plankton; returns false only while it is fleeing.</summary>
    private bool UpdatePlankton(double dt, TankSimulation tank)
    {
        if (State == ShrimpState.Flee) return false;
        var rng = tank.Rng;
        IsPerched = false; _food = null; _hideAt = null; _cucumberSpot = null;
        State = ShrimpState.Swim;
        double top = tank.WaterTop + 18, bottom = tank.FloorY(Depth) - 8;
        if (double.IsNaN(_pkTargetX) || Math.Abs(X - _pkTargetX) < 2 || rng.NextDouble() < dt * 0.05)
        {
            _pkTargetY = top + rng.NextDouble() * Math.Max(1, bottom - top);
            _pkTargetX = tank.ClampX(X + (rng.NextDouble() - 0.5) * 160, _pkTargetY, Edge);
        }
        // Hop rhythm: stroke, glide, sink. Hops more often when below where it wants to be.
        _hopTimer -= dt;
        if (_hopTimer <= 0)
        {
            _hopLeft = 0.15;
            _hopTimer = (Y > _pkTargetY ? 0.45 : 0.9) + rng.NextDouble() * 0.4;
        }
        double vy = 6;                                       // slow sink
        if (_hopLeft > 0) { _hopLeft -= dt; vy = -30; }      // the jerk upwards
        double dx = _pkTargetX - X;
        double vx = Math.Sign(dx) * Math.Min(Math.Abs(dx), 7) * (_hopLeft > 0 ? 2.5 : 1);
        if (Math.Abs(dx) > 1) Facing = dx > 0 ? 1 : -1;
        X = tank.ClampX(X + vx * dt, Y, Edge);
        Y = Math.Clamp(Y + vy * dt, top, bottom);
        return true;
    }
}
