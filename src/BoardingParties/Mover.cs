using System;

namespace BoardingParties;

/// <summary>A helicopter or a boat brought to a point of a moving ship and kept there: positions in metres relative to the ship's centre
/// (world axes), height over the sea. Speed and acceleration limited, so nothing jumps. No game types: shared with the bench.</summary>
internal sealed class Mover
{
	public double X, Z, Y;

	public double VX, VZ;

	public double Heading;

	/// <summary>m/s, m/s2</summary>
	public double MaxSpeed = 60, Accel = 2.5;

	/// <summary>a boat has no height and always points where it goes</summary>
	public bool Boat;

	public double Dist { get; private set; } = double.MaxValue;

	public double RelSpeed { get; private set; }

	public double Speed => Math.Sqrt(VX * VX + VZ * VZ);

	public Mover(double x, double y, double z, double vx, double vz, double heading)
	{
		X = x;
		Y = y;
		Z = z;
		VX = vx;
		VZ = vz;
		Heading = heading;
	}

	/// <summary>gx, gz: the point in the ship's own axes (starboard, ahead). high: height kept until close.</summary>
	public void Step(double dt, double shipVX, double shipVZ, double shipHeading, double gx, double gz, double goalY, double high)
	{
		if (dt <= 0)
		{
			return;
		}
		int n = Math.Min(2000, Math.Max(1, (int)Math.Ceiling(dt / 0.05)));
		double h = dt / n, a = shipHeading * Math.PI / 180.0;
		double wx = gx * Math.Cos(a) + gz * Math.Sin(a), wz = -gx * Math.Sin(a) + gz * Math.Cos(a);
		for (int i = 0; i < n; i++)
		{
			One(h, shipVX, shipVZ, shipHeading, wx, wz, goalY, high);
		}
	}

	private void One(double h, double svx, double svz, double shipHeading, double wx, double wz, double goalY, double high)
	{
		double dx = wx - X, dz = wz - Z, d = Math.Sqrt(dx * dx + dz * dz);
		double v = Math.Min(MaxSpeed, Math.Min(Math.Sqrt(1.1 * Accel * d), 0.7 * d));
		double tx = svx + (d > 1e-6 ? dx / d * v : 0), tz = svz + (d > 1e-6 ? dz / d * v : 0);
		double ts = Math.Sqrt(tx * tx + tz * tz);
		if (ts > MaxSpeed)
		{
			tx *= MaxSpeed / ts;
			tz *= MaxSpeed / ts;
		}
		double ax = tx - VX, az = tz - VZ, am = Math.Sqrt(ax * ax + az * az), lim = Accel * h;
		if (am > lim)
		{
			ax *= lim / am;
			az *= lim / am;
		}
		VX += ax;
		VZ += az;
		X += (VX - svx) * h;
		Z += (VZ - svz) * h;
		Dist = Math.Sqrt((wx - X) * (wx - X) + (wz - Z) * (wz - Z));
		RelSpeed = Math.Sqrt((VX - svx) * (VX - svx) + (VZ - svz) * (VZ - svz));
		if (Boat)
		{
			Y = 0;
		}
		else
		{
			double dy = (Dist < 25 ? goalY : Math.Max(goalY, high)) - Y;
			double vy = Math.Max(-5, Math.Min(8, dy * 0.5));
			Y += vy * h;
		}
		double want = Speed > (Boat ? 1.5 : 8) && Dist > (Boat ? 8 : 60) ? Math.Atan2(VX, VZ) * 180.0 / Math.PI : shipHeading;
		double turn = Wrap(want - Heading), rate = (Boat ? 60 : 25) * h;
		Heading = Wrap(Heading + Math.Max(-rate, Math.Min(rate, turn)));
	}

	/// <summary>A craft that is no rubber boat keeps wide of the ship until she is nearly abreast of her place: extra metres abeam.</summary>
	public static double Wide(double along)
	{
		return Math.Min(60.0, Math.Max(0.0, Math.Abs(along) - 4.0) * 0.35);
	}

	public static double Wrap(double a)
	{
		a %= 360.0;
		if (a > 180.0)
		{
			a -= 360.0;
		}
		else if (a <= -180.0)
		{
			a += 360.0;
		}
		return a;
	}
}
