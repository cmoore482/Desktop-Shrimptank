using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Water boatmen breathe air they carry as a silver film. Every minute or so one swims up, hangs at the surface
/// for a few seconds topping up its air, then rows back down to the bottom or a plant.
/// </summary>
public sealed partial class Shrimp
{
    private int _airTrip;          // 0 nothing, 1 heading up, 2 at the surface
    private double _airTimer = 20 + Random.Shared.NextDouble() * 40;
    private double _airHold;

    /// <summary>True while a water boatman hangs at the surface refreshing its air.</summary>
    public bool AtSurface => _airTrip == 2;

    /// <summary>Handles the air trips; returns true when it has taken over this frame.</summary>
    private bool UpdateBoatman(double dt, TankSimulation tank)
    {
        switch (_airTrip)
        {
            case 0:
                _airTimer -= dt;
                if (_airTimer <= 0 && State is ShrimpState.Wander or ShrimpState.Graze or ShrimpState.Rest or ShrimpState.Sink or ShrimpState.Swim)
                {
                    _airTrip = 1;
                    IsPerched = false;
                    _swimToPerch = _holdInCurrent = _hovering = false;
                    _hideAt = null; _cucumberSpot = null; _food = null;
                    double ty = tank.WaterTop + SpriteLibrary.GetFrame(Type.Id, 0).Height - 4;
                    _targetY = ty;
                    _targetX = tank.ClampX(X + (tank.Rng.NextDouble() - 0.5) * 50, ty, Edge);
                    Facing = _targetX >= X ? 1 : -1;
                    Begin(ShrimpState.Swim, tank);
                    _timer = 25;
                }
                return false;
            case 1:
                if (State != ShrimpState.Swim) { _airTrip = 0; _airTimer = 8; return false; }   // startled or distracted on the way up
                if (Math.Abs(X - _targetX) + Math.Abs(Y - _targetY) < 1.5)
                {
                    _airTrip = 2;
                    _airHold = 2.5 + tank.Rng.NextDouble() * 3;
                    return true;
                }
                return false;
            case 2:
                _airHold -= dt;
                if (State == ShrimpState.Flee) { _airTrip = 0; _airTimer = 30; return false; }
                if (_airHold > 0) return true;                 // hangs there, tail up, legs still
                _airTrip = 0;
                _airTimer = 45 + tank.Rng.NextDouble() * 60;
                // Row back down, to the bottom somewhere below.
                _targetY = tank.FloorY(Depth);
                _targetX = tank.ClampX(X + (tank.Rng.NextDouble() - 0.5) * 80, _targetY, Edge);
                Facing = _targetX >= X ? 1 : -1;
                Begin(ShrimpState.Swim, tank);
                return true;
        }
        return false;
    }
}
