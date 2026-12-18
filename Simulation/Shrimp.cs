using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

public enum ShrimpState
{
    Wander,   // walking along the floor or along a platform
    Graze,    // standing still, picking at the ground (filter feeders: fanning the water)
    Rest,     // doing nothing for a while
    Swim,     // swimming to a point in the water or up onto a platform
    Sink,     // drifting back down until it lands on something
    SeekFood, // walking to food on the floor
    Eat,      // eating a food pellet
    Flee,     // darting backwards after being startled
    GoHide,   // heading for a hut door or burrow
    Hidden,   // inside a hut (not drawn)
    Burrowing,// down a burrow, visible through the soil
    EatCucumber, // clinging to the cucumber slice, nibbling
    ClimbWall,   // snails: crawling up or down the side glass
    Ceiling,     // snails: gliding upside down along the underside of the water surface
    Buried,      // trumpet snails: dug into the substrate
    ClimbDecor,  // filter feeders: walking up the side of a log, rock or hut
}

/// <summary>
/// One critter and its little brain. It is a simple state machine: each state runs for a while,
/// then <see cref="ChooseNext"/> picks the next one using the type's personality numbers.
/// Position (X, Y) is the middle of the critter's feet, in tank pixels.
/// </summary>
public sealed partial class Shrimp
{
    public ShrimpInstance Instance { get; }
    public ShrimpType Type { get; private set; }

    public double X { get; private set; }
    public double Y { get; private set; }
    /// <summary>0 = against the back glass, 1 = against the front glass. Used for floor height and draw order.</summary>
    public double Depth { get; private set; }
    /// <summary>+1 facing right, -1 facing left.</summary>
    public int Facing { get; private set; } = 1;
    public ShrimpState State { get; private set; } = ShrimpState.Rest;
    /// <summary>Which sprite frame to draw: 0 standing, 1 walking / fans closed.</summary>
    public int Frame { get; private set; }
    /// <summary>True while it is standing on a log, rock, hut or other platform.</summary>
    public bool IsPerched { get; private set; }
    public bool IsHidden => State == ShrimpState.Hidden;
    public bool InBurrow => State == ShrimpState.Burrowing;
    public bool IsOnFloor => !IsPerched && State is not (ShrimpState.Swim or ShrimpState.Sink or ShrimpState.Flee or ShrimpState.Hidden
        or ShrimpState.Burrowing or ShrimpState.EatCucumber or ShrimpState.ClimbWall or ShrimpState.Ceiling or ShrimpState.ClimbDecor) && !_hovering;

    /// <summary>How close to the side glass a critter's middle may get (about half a sprite).</summary>
    private double Edge => Type.IsSnail ? Math.Max(9, SpriteLibrary.GetFrame(Type.Id, 0).Width / 2 - 2) : Math.Max(24, ArtWidth / 2 - 2);
    /// <summary>How long the critter really is: its art's width, unless the type says otherwise.</summary>
    private double ArtWidth => double.IsNaN(Type.BodyWidth) ? SpriteLibrary.GetFrame(Type.Id, 0).Width : Type.BodyWidth;

    private double _timer;
    private double _runTime;     // crabs running away: walk much faster until this runs out
    private double _animTimer;
    private double _foodCheckTimer;
    private double _targetX, _targetY;
    private double _vx, _vy;
    private double _targetDepth;
    private bool _swimToPerch;
    private (int X, int Y)? _hideAt;
    private FoodPellet? _food;
    /// <summary>Where along a big food (leaf, wafer) it's eating, from the food's middle.</summary>
    private double _foodDX;

    // Burrow trip: walk the path down (+1) to the chamber, potter about, then walk back up (-1).
    private Burrow? _burrow;
    private int _pathIndex, _pathDir;
    private bool _inChamber;
    /// <summary>A crawdad digging its chamber out: which end (-1 / 1, 0 = not digging), and how many more scoops.</summary>
    private int _digSide, _digScoops;
    private double _digTimer;
    /// <summary>A filter feeder holding its place in open water inside the wave maker's current.</summary>
    private bool _hovering;
    /// <summary>Swimming to a spot in the current to hold on there.</summary>
    private bool _holdInCurrent;
    private bool _climbStick;      // crab walking to the cucumber skewer, about to climb it
    private double _dropThrough;   // seconds left falling past ledges after hopping off one on purpose

    public Shrimp(ShrimpInstance instance, TankSimulation tank)
    {
        Instance = instance;
        Type = ShrimpCatalog.Get(instance.TypeId);
        var rng = tank.Rng;
        Depth = _targetDepth = rng.NextDouble();
        Y = tank.WaterTop + 20 + rng.NextDouble() * 30;
        X = tank.ClampX(Edge + rng.NextDouble() * (tank.Width - 2 * Edge), Y, Edge);
        Facing = rng.Next(2) == 0 ? -1 : 1;
        Begin(ShrimpState.Sink, tank); // new critters drift down into place
    }

    /// <summary>Called when the tank is resized or decor moves, so nobody ends up inside a rock.</summary>
    public void OnTankChanged(TankSimulation tank)
    {
        Type = ShrimpCatalog.Get(Instance.TypeId);
        if (_burrow is not null && tank.BurrowRemap.TryGetValue(_burrow, out var same))
        {
            _burrow = same;   // its burrow wasn't touched: stay put
            return;
        }
        ResetExtras();
        _holdInCurrent = false;
        if (_hovering && !(Type.FilterFeeder && tank.HasCurrent)) { _hovering = false; Begin(ShrimpState.Sink, tank); }
        X = tank.ClampX(X, Y, Edge);
        _food = null;
        _hideAt = null;
        _swimToPerch = false;
        if (InBurrow || _burrow is not null)
        {
            if (_burrow?.Resident == this) _burrow.Resident = null;
            _burrow = null;
            _sparTimer = 0; _sparWith = null; _evicted = false;
            Depth = _targetDepth = 1;
            Y = tank.FloorY(Depth);
            Begin(ShrimpState.Rest, tank);
            return;
        }
        if (IsPerched && tank.IsStandSpot((int)X, (int)Y)) return; // still standing on something
        IsPerched = false;
        if (Y < tank.FloorY(Depth) - 1) Begin(ShrimpState.Sink, tank);
        else { Y = tank.FloorY(Depth); if (State is ShrimpState.Hidden or ShrimpState.GoHide) Begin(ShrimpState.Rest, tank); }
    }

    public void Startle(double fromX)
    {
        if (IsHidden || InBurrow) return;
        if (Type.IsSnail) { Retract(); return; } // snails just pull into their shells
        bool runs = Type.IsCrab || Type.Boatman || Type.RunsWhenScared;     // no tail to flick: they turn and run (or row) away instead
        // Tail flick: shoot backwards, away from whatever it is facing.
        Facing = runs ? (fromX >= X ? -1 : 1) : (fromX >= X ? 1 : -1);
        _rideOn = null; _riding = false;
        if ((Type.IsCrab || Type.RunsWhenScared) && (IsOnFloor || IsPerched))
        {
            // Crabs (and isopods) just turn and scuttle off along the ground, fast, for a little way.
            _food = null; _hideAt = null; _cucumberSpot = null; _climbStick = false;
            _runTime = 1.2 + Random.Shared.NextDouble() * 0.6;
            _targetX = X + Facing * (35 + Random.Shared.NextDouble() * 25);
            State = ShrimpState.Wander;
            _timer = 4;
            return;
        }
        IsPerched = false;
        _food = null;
        _hideAt = null;
        _burrow = null;
        _cucumberSpot = null;
        _climbStick = false;
        _hovering = _holdInCurrent = false;
        double power = Type.CanSwim ? 1 : 0.5; // crawdads scuttle back instead
        _vx = (runs ? Facing : -Facing) * (70 + Random.Shared.NextDouble() * 40) * power;
        _vy = Type.CanSwim && !Type.IsCrab ? -20 - Random.Shared.NextDouble() * (Type.Boatman ? 10 : 20) : 0;
        State = ShrimpState.Flee;
        _timer = 0.5;
        _fleeStart = AnimClock;
    }

    private double _fleeStart = -99;
    /// <summary>Seconds since it was last startled (drives the tail-flip animation).</summary>
    public double FleeTime => AnimClock - _fleeStart;

    /// <summary>Runs all the time; picks the frame of multi-frame animations (walk, filter, idle loops).</summary>
    public double AnimClock { get; private set; }

    public void Update(double dt, TankSimulation tank)
    {
        AnimClock += dt;
        UpdateBehaviour(dt, tank);
        UpdateTilt(dt, tank);
    }

    private void UpdateBehaviour(double dt, TankSimulation tank)
    {
        _timer -= dt;
        _animTimer += dt;
        if (_runTime > 0) _runTime -= dt;
        if (_burrowBan > 0) _burrowBan -= dt;
        if (Type.IsSnail && UpdateSnailFirst(dt, tank)) return;
        if (Type.Plankton && UpdatePlankton(dt, tank)) return;
        if (Type.Boatman && UpdateBoatman(dt, tank)) return;
        if (UpdateRiding(dt, tank)) return;

        // Every so often, check whether there is food worth going to.
        _foodCheckTimer -= dt;
        if (_foodCheckTimer <= 0)
        {
            _foodCheckTimer = 1;
            bool busy = State is ShrimpState.SeekFood or ShrimpState.Eat or ShrimpState.EatCucumber or ShrimpState.Flee
                or ShrimpState.Hidden or ShrimpState.Burrowing or ShrimpState.ClimbWall or ShrimpState.Ceiling or ShrimpState.Buried or ShrimpState.ClimbDecor;
            if (!busy && tank.Rng.NextDouble() < Type.Appetite * 0.6)
            {
                // Cucumber is the favourite: most critters head straight for it.
                if (tank.Cucumber is not null && tank.Rng.NextDouble() < 0.7 && TryGoToCucumber(tank)) { }
                else if (HasLandedFood(tank))
                {
                    if (IsOnFloor) Begin(ShrimpState.SeekFood, tank);
                    else if (State != ShrimpState.Sink) { IsPerched = false; Begin(ShrimpState.Sink, tank); }
                }
            }
        }

        switch (State)
        {
            case ShrimpState.Wander:
                Animate(Type.IsSnail ? 0.4 : 0.16);
                if (_climbStick && WalkTowards(_targetX, Type.WalkSpeed, dt, tank))
                {
                    // At the foot of the skewer: climb straight up it to the underside of the slice.
                    _climbStick = false;
                    if (tank.Cucumber is { } cu && _cucumberSpot is { } spot)
                    {
                        _targetX = cu.X + spot.Dx;
                        _targetY = cu.SliceY + spot.Dy;
                        Begin(ShrimpState.Swim, tank);
                    }
                    else { _cucumberSpot = null; ChooseNext(tank); }
                    break;
                }
                if (WalkTowards(_targetX, Type.WalkSpeed * (_runTime > 0 ? 4 : 1), dt, tank) || _timer <= 0)
                {
                    if (_climbStick) { _climbStick = false; _cucumberSpot = null; }   // gave up on the skewer
                    if (Type.IsSnail && SnailArrived(tank)) break;
                    ChooseNext(tank);
                }
                break;

            case ShrimpState.Graze:
                // Filter feeders slowly open and close their fans; grazers pick quickly.
                Animate(Type.FilterFeeder ? 0.7 : 0.4);
                if (_timer <= 0) ChooseNext(tank);
                break;

            case ShrimpState.Rest:
                Frame = 0;
                if (_timer <= 0) ChooseNext(tank);
                break;

            case ShrimpState.Swim:
                Animate(Type.IsSnail ? 0.4 : 0.09); // legs paddle fast; snails glide
                if (MoveTowards(_targetX, _targetY, Type.IsSnail || Type.IsCrab ? Type.WalkSpeed : Type.WalkSpeed * 2.2, dt, tank))
                {
                    if (_cucumberSpot is not null) { BeginCucumber(tank); break; }
                    if (_hideAt is not null) { Begin(ShrimpState.Hidden, tank); break; }
                    if (_swimToPerch && tank.IsStandSpot((int)Math.Round(X), (int)Math.Round(Y)))
                    {
                        IsPerched = true;
                        Y = Math.Round(Y);
                        Begin(tank.Rng.NextDouble() < 0.6 ? ShrimpState.Graze : ShrimpState.Rest, tank);
                    }
                    else if (_holdInCurrent)
                    {
                        _hovering = true;
                        Facing = -tank.CurrentDir;             // face into the flow, fans open
                        Begin(ShrimpState.Graze, tank);
                    }
                    else Begin(ShrimpState.Sink, tank);
                    _swimToPerch = false;
                    _holdInCurrent = false;
                }
                else if (_timer <= 0) { _swimToPerch = false; _holdInCurrent = false; _hideAt = null; _cucumberSpot = null; Begin(ShrimpState.Sink, tank); }
                break;

            case ShrimpState.Sink:
            case ShrimpState.Flee:
                UpdateFalling(dt, tank);
                break;

            case ShrimpState.SeekFood:
            {
                Animate(0.12);
                if (_food is null || _food.Amount <= 0)
                {
                    _food = tank.NearestLandedFood(X, Type);
                    // Big foods (leaf, wafer): pick a spot along it, so everyone doesn't pile up in the middle.
                    _foodDX = _food is null ? 0 : (tank.Rng.NextDouble() * 2 - 1) * Math.Max(0, _food.HalfWidth - 3);
                }
                if (_food is null) { ChooseNext(tank); break; }
                // Line up with the pellet: same depth in the tank, mouth right over it.
                _targetDepth = FoodDepth(tank);
                Depth += Math.Clamp(_targetDepth - Depth, -0.6 * dt, 0.6 * dt);
                double spot = _food.X + _foodDX;
                double side = X < spot ? -1 : 1;
                bool atX = WalkTowards(spot + side * MouthOffset, Type.WalkSpeed * 1.6, dt, tank);
                if (!IsPerched) Y = tank.FloorY(Depth);
                if (atX && Math.Abs(Depth - _targetDepth) < 0.04)
                {
                    Facing = X < spot ? 1 : -1;
                    Begin(ShrimpState.Eat, tank);
                }
                break;
            }

            case ShrimpState.Eat:
                Animate(Type.IsSnail ? 0.5 : 0.2);
                if (_food is null || _food.Amount <= 0 || _timer <= 0) { _food = null; Begin(ShrimpState.Graze, tank); break; }
                {
                    double rate = Type.IsSnail ? 0.05 : 0.12;
                    rate *= _food.Kind switch
                    {
                        FoodKind.Bloodworm => Type.Territorial || Type.IsCrab ? 2.5 : 1.3,
                        FoodKind.AlgaeWafer => Type.IsSnail ? 3 : 1,
                        FoodKind.AlmondLeaf => 0.03,                 // grazing the film on it, not eating the leaf
                        _ => 1,
                    };
                    _food.Amount -= rate * dt;
                    if (tank.Rng.NextDouble() < dt * 1.5) tank.AddCrumb(_food.X + _foodDX, _food.Y - 2);
                }
                break;

            case ShrimpState.EatCucumber:
                UpdateCucumber(dt, tank);
                break;

            case ShrimpState.ClimbWall:
                UpdateWall(dt, tank);
                break;

            case ShrimpState.Ceiling:
                UpdateCeiling(dt, tank);
                break;

            case ShrimpState.Buried:
                UpdateBuried(dt, tank);
                break;

            case ShrimpState.ClimbDecor:
                UpdateClimb(dt, tank);
                break;

            case ShrimpState.GoHide:
                Animate(0.16);
                if (_burrow is not null)
                {
                    if (WalkTowards(_burrow.Path[0].X, Type.WalkSpeed, dt, tank) || _timer <= 0) EnterBurrow(tank);
                    break;
                }
                if (_hideAt is not { } door) { ChooseNext(tank); break; }
                if (WalkTowards(door.X, Type.WalkSpeed, dt, tank)) Begin(ShrimpState.Hidden, tank);
                break;

            case ShrimpState.Burrowing:
                UpdateBurrow(dt, tank);
                break;

            case ShrimpState.Hidden:
                if (_timer <= 0)
                {
                    // Come back out of the doorway.
                    State = ShrimpState.Rest;
                    _hideAt = null;
                    IsPerched = Y < tank.FloorY(Depth) - 1 && tank.IsStandSpot((int)X, (int)Y);
                    if (!IsPerched && Y < tank.FloorY(Depth) - 1) Begin(ShrimpState.Sink, tank);
                    else ChooseNext(tank);
                }
                break;
        }
    }

    private void EnterBurrow(TankSimulation tank)
    {
        if (_burrow is null) { ChooseNext(tank); return; }
        // In through the mound's door: it pops out at the top of the tunnel under the walkable soil.
        State = ShrimpState.Burrowing;
        X = _burrow.Path[0].X;
        Y = _burrow.Path[0].Y;
        _pathIndex = 1;
        _pathDir = 1;
        _inChamber = false;
        _digSide = 0;
        _evicted = false;
        ClaimBurrowIfFree(_burrow);
    }

    private void UpdateBurrow(double dt, TankSimulation tank)
    {
        var b = _burrow!;
        if (UpdateBurrowRivals(dt, tank, b)) return;
        if (_inChamber)
        {
            if (b.Resident != this) _digSide = 0;
            Animate(_digSide != 0 && Math.Abs(_targetX - X) <= 0.5 ? 0.12 : _timer > 0 && Math.Abs(_targetX - X) > 1 ? 0.18 : 0.6);
            if (Math.Abs(_targetX - X) > 0.5)
            {
                Facing = _targetX > X ? 1 : -1;
                X += Math.Sign(_targetX - X) * Math.Min(Math.Abs(_targetX - X), Type.WalkSpeed * 0.6 * dt);
            }
            else if (_digSide != 0)
            {
                // At the end wall: scrape it back a pixel at a time, kicking soil up behind.
                Facing = _digSide;
                _timer = Math.Max(_timer, 2);
                _digTimer -= dt;
                if (tank.Rng.NextDouble() < dt * 3) tank.AddDigDust(X + _digSide * 8, Y);
                if (_digTimer <= 0)
                {
                    // Claws in, then a whole chunk of soil comes away at once.
                    _digTimer = 1.4 + tank.Rng.NextDouble() * 1.2;
                    int got = b.DigChunk(_digSide, 4 + tank.Rng.Next(4), tank);
                    for (int i = 0; i < got * 3; i++) tank.AddDigDust(X + _digSide * (8 + tank.Rng.NextDouble() * got), Y);
                    if (got > 0 && --_digScoops > 0)
                        _targetX = _digSide < 0 ? b.ChamberSpan.Left : b.ChamberSpan.Right;
                    else
                        _digSide = 0;
                }
            }
            else if (tank.Rng.NextDouble() < dt * 0.3)
            {
                int side = tank.Rng.Next(2) * 2 - 1;
                if (!b.CanWiden(side)) side = -side;
                if (Type.Territorial && b.Resident == this && b.CanWiden(side) && tank.Rng.NextDouble() < 0.2)
                {
                    // The resident shapes its own chamber: off to one end to dig it out a bit.
                    _digSide = side;
                    _digScoops = 1 + tank.Rng.Next(3);
                    _digTimer = 1.0;
                    _targetX = side < 0 ? b.ChamberSpan.Left : b.ChamberSpan.Right;
                }
                else
                    _targetX = b.ChamberSpan.Left + tank.Rng.NextDouble() * (b.ChamberSpan.Right - b.ChamberSpan.Left);
            }
            if (_timer <= 0)
            {
                _inChamber = false;
                _pathDir = -1;
                _pathIndex = b.Path.Count - 1;
            }
            return;
        }

        Animate(0.16);
        var (tx, ty) = b.Path[_pathIndex];
        if (MoveTowards(tx, ty, Type.WalkSpeed * (_evicted && _hurry ? 2.2 : 0.8), dt, tank))
        {
            _pathIndex += _pathDir;
            if (_pathIndex >= b.Path.Count)
            {
                _inChamber = true;
                _timer = Type.Territorial ? 30 + tank.Rng.NextDouble() * 60 : 8 + tank.Rng.NextDouble() * 20;
                _targetX = X;
            }
            else if (_pathIndex < 0)
            {
                // Back out of the mound's door onto the soil.
                X = b.Decor.BaseX;
                _burrow = null;
                if (b.Resident == this) b.Resident = null;
                Depth = _targetDepth = 0.2;
                Y = tank.FloorY(Depth);
                bool chasedOut = _evicted && _hurry;
                _evicted = _hurry = false;
                ChooseNext(tank);
                if (chasedOut) Startle(X - Facing * 10);   // bolts away from the mound
            }
        }
    }

    /// <summary>Sinking or fleeing: drift with gravity until landing on a platform or the floor.</summary>
    private void UpdateFalling(double dt, TankSimulation tank)
    {
        if (State == ShrimpState.Flee)
        {
            Frame = 1;
            if (_timer <= 0) State = ShrimpState.Sink;
        }
        else
        {
            Animate(0.5);
            _vy = Math.Min(_vy + 30 * dt, Type.IsSnail ? 6 : Type.CanSwim ? 9 : 30); // shrimp drift, snails float down slowly, crawdads drop
        }
        _vx *= Math.Pow(0.08, dt);
        _dropThrough -= dt;
        double oldY = Y;
        X += (_vx + tank.CurrentVX(X, Y - 6) * 0.6) * dt;   // drifting critters get carried by the wave maker
        Y += _vy * dt;
        { double cx = tank.ClampX(X, Y, Edge); if (cx != X) { X = cx; _vx = -_vx * 0.3; } }
        Y = Math.Max(Y, tank.WaterTop + 22);

        if (_vy > 0)
        {
            // Did we pass through the top of a platform this frame?
            int x = (int)Math.Round(X);
            for (int y = (int)Math.Floor(oldY); y <= (int)Math.Ceiling(Y); y++)
            {
                if (_dropThrough <= 0 && y < tank.FloorY(Depth) - 1 && tank.IsStandSpot(x, y))
                {
                    Y = y;
                    IsPerched = true;
                    _vx = _vy = 0;
                    ChooseNext(tank);
                    return;
                }
            }
        }
        if (Y >= tank.FloorY(Depth))
        {
            Y = tank.FloorY(Depth);
            _vx = _vy = 0;
            IsPerched = false;
            ChooseNext(tank);
        }
    }

    private double FoodDepth(TankSimulation tank)
    {
        if (_food is null) return Depth;
        double range = tank.Height - 3 - (tank.SubstrateTop + 3);
        return Math.Clamp((_food.FloorY - (tank.SubstrateTop + 3)) / range, 0, 1);
    }

    private void Animate(double frameTime)
    {
        if (_animTimer >= frameTime)
        {
            _animTimer = 0;
            Frame ^= 1;
        }
    }

    /// <summary>Straight-line swimming. Returns true on arrival.</summary>
    private bool MoveTowards(double tx, double ty, double speed, double dt, TankSimulation tank)
    {
        double dx = tx - X, dy = ty - Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (Math.Abs(dx) > 1) Facing = dx > 0 ? 1 : -1;
        if (dist < 1.5) { X = tx; Y = ty; return true; }
        double step = Math.Min(dist, speed * dt);
        X += dx / dist * step;
        Y += dy / dist * step;
        return false;
    }

    /// <summary>Walks along the floor or along the platform it is on. Returns true when it has arrived.</summary>
    private bool WalkTowards(double targetX, double speed, double dt, TankSimulation tank)
    {
        double dx = targetX - X;
        if (Math.Abs(dx) < 1) return true;
        Facing = dx > 0 ? 1 : -1;
        X += Math.Sign(dx) * Math.Min(Math.Abs(dx), speed * dt);
        X = tank.ClampX(X, Y, Edge);

        if (IsPerched)
        {
            // Follow the top of the platform up and down small bumps; walk off the edge and drop.
            if (tank.StandSpotNear((int)Math.Round(X), Y, 3) is int y) Y = y;
            else
            {
                IsPerched = false;
                Begin(ShrimpState.Sink, tank);
                return true;
            }
        }
        else
        {
            Depth += Math.Clamp(_targetDepth - Depth, -0.2 * dt, 0.2 * dt);
            Y = tank.FloorY(Depth);
        }
        return false;
    }

    /// <summary>Big filter feeders (bamboo shrimp) only fan from a ledge; on the floor they just stand about.</summary>
    private bool LedgeFeeder => Type.FilterFeeder && Type.FanDX > 0;

    private void Begin(ShrimpState state, TankSimulation tank)
    {
        if (state == ShrimpState.Graze && LedgeFeeder && !IsPerched) state = ShrimpState.Rest;
        if (state != ShrimpState.Wander && _climbStick) { _climbStick = false; if (state != ShrimpState.Swim) _cucumberSpot = null; }
        State = state;
        if (state is not (ShrimpState.Graze or ShrimpState.Rest)) _hovering = false;
        var rng = tank.Rng;
        switch (state)
        {
            case ShrimpState.Graze: _timer = Type.FilterFeeder ? 10 + rng.NextDouble() * 20 : 3 + rng.NextDouble() * 6; break;
            case ShrimpState.Rest: _timer = 3 + rng.NextDouble() * 9 * (1.2 - Type.Activity); break;
            case ShrimpState.Wander: _timer = 12; break;
            case ShrimpState.Swim: _timer = 10; break;
            case ShrimpState.Eat: _timer = 10 + rng.NextDouble() * 10; break;
            case ShrimpState.GoHide: _timer = 20; break;
            case ShrimpState.Hidden:
                _timer = 6 + rng.NextDouble() * (Type.Territorial ? 30 : 15);
                if (_hideAt is { } door) { X = door.X; if (door.Y < tank.SubstrateTop + 2) Y = door.Y; }
                break;
            case ShrimpState.Sink: _vy = Math.Max(_vy, 0); break;
        }
    }

    /// <summary>The "brain": picks what to do next using the type's personality.</summary>
    private void ChooseNext(TankSimulation tank)
    {
        var rng = tank.Rng;
        if (Type.IsSnail) { ChooseNextSnail(tank); return; }

        // Filter feeders live in the wave maker's current while it's on; without one they wander like everyone else.
        if (_hovering && !(Type.FilterFeeder && tank.HasCurrent)) { _hovering = false; Begin(ShrimpState.Sink, tank); return; }
        if (Type.FilterFeeder && Type.CanSwim && tank.HasCurrent) { ChooseNextInCurrent(tank); return; }

        if (IsOnFloor && HasLandedFood(tank) && rng.NextDouble() < Type.Appetite)
        {
            Begin(ShrimpState.SeekFood, tank);
            return;
        }

        // Filter feeders want to be up high; if one is on the floor it heads for a perch.
        if (Type.FilterFeeder && !IsPerched && (LedgeFeeder || rng.NextDouble() < Type.PerchChance) && TryClimbToPerch(tank)) return;

        // Triops dig themselves partway into the gravel for a little while.
        if (Type.Burrower && IsOnFloor && !IsPerched && rng.NextDouble() < 0.07)
        {
            State = ShrimpState.Buried;
            _timer = 4 + rng.NextDouble() * 6;
            return;
        }

        // Sometimes pop into a hut or burrow.
        // Crawdads live in burrows when there are any: they head back to one most of the time.
        double hide = Type.Territorial && tank.Burrows.Count > 0 && _burrowBan <= 0 ? 0.75 : Type.HideChance;
        if (rng.NextDouble() < hide && TryGoHide(tank)) return;

        double rest = 1.1 - Type.Activity;
        double graze = Type.FilterFeeder && IsPerched ? 2.5 : 0.9;
        double move = Type.Activity * 1.6 * (LedgeFeeder ? 0.35 : 1);   // bamboo shrimp mostly stay put
        double roll = rng.NextDouble() * (rest + graze + move);

        if (roll < rest) { Begin(ShrimpState.Rest, tank); return; }
        if (roll < rest + graze) { Begin(ShrimpState.Graze, tank); return; }

        // Moving. On a platform, sometimes hop off instead of walking about.
        if (IsPerched && !LedgeFeeder && rng.NextDouble() < (Type.FilterFeeder ? 0.1 : 0.45))
        {
            IsPerched = false;
            _vx = (rng.NextDouble() - 0.5) * 20;
            Begin(ShrimpState.Sink, tank);
            return;
        }

        if (!IsPerched && rng.NextDouble() < 0.12 && TryRide(tank)) return;   // hop onto a bamboo shrimp's back
        if (!IsPerched && Type.CanSwim && !Type.FilterFeeder && rng.NextDouble() < Type.PerchChance * 0.4 && TrySwimToPerch(tank)) return;

        if (!IsPerched && Type.CanSwim && !Type.FilterFeeder && rng.NextDouble() < Type.SwimChance)
        {
            _targetY = tank.WaterTop + 24 + rng.NextDouble() * (tank.SubstrateTop - tank.WaterTop - 30);
            _targetX = tank.ClampX(Edge + rng.NextDouble() * (tank.Width - 2 * Edge), _targetY, Edge);
            Begin(ShrimpState.Swim, tank);
            return;
        }

        if (Type.Territorial && rng.NextDouble() < 0.4)
        {
            // Crawdads like to march at whoever is nearest.
            var target = tank.Shrimp.Where(s => s != this && s.IsOnFloor).OrderBy(s => Math.Abs(s.X - X)).FirstOrDefault();
            if (target is not null) { _targetX = target.X; Begin(ShrimpState.Wander, tank); return; }
        }

        _targetX = tank.ClampX(X + (rng.NextDouble() - 0.5) * tank.Width * (IsPerched ? 0.3 : 0.8), Y, Edge);
        if (!IsPerched) _targetDepth = Math.Clamp(Depth + (rng.NextDouble() - 0.5) * 0.5, 0, 1);
        Begin(ShrimpState.Wander, tank);
    }

    /// <summary>
    /// Filter feeder with a wave maker running: stay put fanning while the flow reaches it, otherwise move to the
    /// ledge with the most flow, or hold on in open water inside the jet if no decor sits in it.
    /// </summary>
    /// <summary>A ledge feeder out for a stroll instead of fanning: until this time, and not again before the cooldown.</summary>
    private double _roamUntil, _roamCooldown;

    private void ChooseNextInCurrent(TankSimulation tank)
    {
        var rng = tank.Rng;
        _hovering = false;
        // How well the fans would sit in the jet standing at (x, y) facing upstream.
        double FanFlow(double x, double y) => tank.CurrentShape(x - tank.CurrentDir * Type.FanDX, y + Type.FanDY);
        var ledge = tank.BestClimbSpot(this, Edge);
        double best = ledge is { } l ? FanFlow(l.X, l.Y) : 0;
        double here = FanFlow(X, Y);

        // Now and then it gets restless: it leaves the current for a while and strolls about the tank.
        if (tank.Time >= _roamUntil && tank.Time > _roamCooldown && rng.NextDouble() < 0.04)
        {
            _roamUntil = tank.Time + 20 + rng.NextDouble() * 25;
            _roamCooldown = _roamUntil + 180;
        }
        if (tank.Time < _roamUntil)
        {
            if (IsPerched)
            {
                IsPerched = false;
                _vx = (rng.Next(2) * 2 - 1) * 20;
                _dropThrough = 0.8;
                Begin(ShrimpState.Sink, tank);
                return;
            }
            if (rng.NextDouble() < 0.3) { Begin(ShrimpState.Rest, tank); return; }
            _targetX = tank.ClampX(Edge + rng.NextDouble() * (tank.Width - 2 * Edge), Y, Edge);
            Begin(ShrimpState.Wander, tank);
            return;
        }

        if (IsPerched)
        {
            // Stay on this ledge when the fans are in the flow, or when no other ledge is clearly better.
            if (here > 0.4 || here >= best - 0.1)
            {
                Facing = -tank.CurrentDir;
                Begin(rng.NextDouble() < 0.12 ? ShrimpState.Rest : ShrimpState.Graze, tank);
                return;
            }
            // Wrong ledge: hop down and head for a better one. It drops past this ledge (otherwise it would land
            // straight back on it and hop again forever).
            IsPerched = false;
            _vx = ledge is { } to ? Math.Sign(to.X - X) * 25 : 0;
            _dropThrough = 0.8;
            Begin(ShrimpState.Sink, tank);
            return;
        }
        // On the floor: climb the ledge that puts the fans best in the flow.
        double floorX = tank.ClampX(tank.PumpX + tank.CurrentDir * (30 + Type.FanDX), Y, Edge);
        if (ledge is not null && best >= FanFlow(floorX, Y) && TryClimbToPerch(tank)) return;
        // Nothing better to climb: stand on the floor as close to the pump as it can and fan there.
        if (Math.Abs(floorX - X) > 6) { _targetX = floorX; Begin(ShrimpState.Wander, tank); return; }
        Facing = -tank.CurrentDir;
        Begin(ShrimpState.Graze, tank);
    }

    private bool TrySwimToPerch(TankSimulation tank)
    {
        if (!Type.CanSwim || tank.RandomPerch(Edge) is not { } spot) return false;
        IsPerched = false;
        _swimToPerch = true;
        _targetX = spot.X;
        _targetY = spot.Y;
        Begin(ShrimpState.Swim, tank);
        return true;
    }

    private bool TryGoHide(TankSimulation tank)
    {
        // Burrows are reached on foot from the floor.
        if (IsOnFloor && tank.Burrows.Count > 0 && _burrowBan <= 0 && tank.Rng.NextDouble() < (Type.Territorial ? 0.98 : 0.5))
        {
            // A crawdad goes home to the burrow it holds, else to one nobody holds, else any (and spars for it).
            _burrow = Type.Territorial
                ? tank.Burrows.FirstOrDefault(b => b.Resident == this)
                  ?? tank.Burrows.Where(b => !HoldsBurrow(b.Resident, b)).OrderBy(b => Math.Abs(b.Decor.BaseX - X)).FirstOrDefault()
                  ?? tank.Burrows[tank.Rng.Next(tank.Burrows.Count)]
                : tank.Burrows[tank.Rng.Next(tank.Burrows.Count)];
            _hideAt = null;
            Begin(ShrimpState.GoHide, tank);
            return true;
        }

        var options = tank.Hideouts.Select(h => h.Entrance!.Value)
            .Where(e => Math.Abs(tank.ClampX(e.X, e.Y, Edge) - e.X) < 1)
            .ToList();
        if (options.Count == 0) return false;
        var door = options[tank.Rng.Next(options.Count)];
        _burrow = null;
        bool doorOnFloor = door.Y >= tank.SubstrateTop + 2;
        _hideAt = door;
        if (doorOnFloor && IsOnFloor)
        {
            Begin(ShrimpState.GoHide, tank);
            return true;
        }
        if (!Type.CanSwim || Type.FilterFeeder) { _hideAt = null; return false; }   // filter feeders don't swim up to huts
        IsPerched = false;
        _targetX = door.X;
        _targetY = door.Y;
        Begin(ShrimpState.Swim, tank);
        return true;
    }
}
