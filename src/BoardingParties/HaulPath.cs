using System;

namespace BoardingParties;

/// <summary>
/// How a grappled ship is hauled alongside, in the frame of the ship she holds (metres; x to starboard, z ahead,
/// yaw clockwise in degrees). Plain arithmetic without Unity types, so the bench in tests/ runs this same file.
/// She is first eased clear of the other hull, then swung parallel and drawn in: the path never crosses the hull.
/// </summary>
internal sealed class HaulPath
{
	public const double Gap = 2.5;           // water left between the hulls when fast alongside
	private const double MaxTurn = 4.0;      // deg/s
	private const double MaxShift = 3.0;     // m/s
	private const double EaseIn = 3.0;       // s to take up the slack

	private readonly double _lb, _wb, _lt, _wt, _goalZ;

	public double X, Z, Yaw, Time;

	public readonly int Side;                // +1 starboard, -1 port of the ship held

	public readonly double FinalYaw;         // 0, or +-180 when they lie head to stern

	public bool Done { get; private set; }

	public HaulPath(double boarderL, double boarderW, double targetL, double targetW, double x, double z, double yaw, int sideHint)
	{
		_lb = boarderL; _wb = boarderW; _lt = targetL; _wt = targetW;
		X = x; Z = z; Yaw = Wrap(yaw);
		// the side is where she lies now, not where she was when the order was given
		Side = Math.Abs(x) > 0.1 * targetW ? Math.Sign(x) : (sideHint != 0 ? Math.Sign(sideHint) : 1);
		FinalYaw = Math.Abs(Yaw) > 90.0 ? (Yaw >= 0 ? 180.0 : -180.0) : 0.0;
		_goalZ = Math.Max(-0.5 * targetL, Math.Min(0.5 * targetL, z));
	}

	/// <summary>The stretch of the held ship's side she takes up when alongside.</summary>
	public double FromZ => _goalZ - 0.5 * _lb;

	public double ToZ => _goalZ + 0.5 * _lb;

	/// <summary>Water between the two hulls abeam (negative: they overlap), or a large value when she is clear ahead or astern.</summary>
	public double Clearance
	{
		get
		{
			if (Math.Abs(Z) >= 0.5 * _lt + HalfZ(Yaw)) return 1e6;
			return Side * X - 0.5 * _wt - HalfX(Yaw);
		}
	}

	public void Step(double dt)
	{
		while (dt > 0.0 && !Done)
		{
			double h = Math.Min(dt, 0.05);
			dt -= h;
			Advance(h);
		}
	}

	private void Advance(double dt)
	{
		Time += dt;
		double ease = Math.Min(1.0, Time / EaseIn);
		double turn = MaxTurn * ease * dt, shift = MaxShift * ease * dt;
		bool parallel = Math.Abs(Yaw - FinalYaw) < 0.01;

		// sideways: far enough out for the widest attitude still to come, then in to the final gap
		double wantX = 0.5 * _wt + Peak() + (parallel ? Gap : 0.5);
		double outward = Toward(Side * X, wantX, shift);
		X = Side * outward;

		// swing her only when the new attitude fits beside the other hull
		double yaw = Toward(Yaw, FinalYaw, turn);
		bool abreast = Math.Abs(Z) < 0.5 * _lt + HalfZ(yaw);
		if (!abreast || outward >= 0.5 * _wt + HalfX(yaw)) Yaw = yaw;

		// slide along her side only when clear of it
		if (outward >= 0.5 * _wt + HalfX(Yaw)) Z = Toward(Z, _goalZ, shift);

		Done = parallel && Math.Abs(outward - wantX) < 0.05 && Math.Abs(Z - _goalZ) < 0.05;
	}

	private double Peak()
	{
		double peak = 0.0;
		for (int i = 0; i <= 12; i++) peak = Math.Max(peak, HalfX(Yaw + (FinalYaw - Yaw) * i / 12.0));
		return peak;
	}

	private double HalfX(double yaw)
	{
		double a = yaw * Math.PI / 180.0;
		return 0.5 * (_lb * Math.Abs(Math.Sin(a)) + _wb * Math.Abs(Math.Cos(a)));
	}

	private double HalfZ(double yaw)
	{
		double a = yaw * Math.PI / 180.0;
		return 0.5 * (_lb * Math.Abs(Math.Cos(a)) + _wb * Math.Abs(Math.Sin(a)));
	}

	private static double Toward(double from, double to, double step)
	{
		return Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
	}

	private static double Wrap(double a)
	{
		a %= 360.0;
		return a > 180.0 ? a - 360.0 : a <= -180.0 ? a + 360.0 : a;
	}
}

/// <summary>Lets the hooks go when the ship held keeps turning faster than any helm could turn her.</summary>
internal sealed class SpinGuard
{
	private double _last, _over;

	private bool _has;

	public bool Tripped(double heading, double dt, double maxDegPerSecond, double seconds)
	{
		if (dt <= 0.0) return false;
		double d = _has ? (heading - _last) % 360.0 : 0.0;
		if (d > 180.0) d -= 360.0; else if (d < -180.0) d += 360.0;
		_last = heading;
		_has = true;
		_over = Math.Abs(d) / dt > maxDegPerSecond ? _over + dt : Math.Max(0.0, _over - 2.0 * dt);
		return _over > seconds;
	}
}
