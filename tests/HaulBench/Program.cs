using System;
using System.Collections.Generic;
using System.Linq;
using BoardingParties;

// Sea plane in metres: x east, z north, yaw clockwise. The collision is that of Ramming & Collisions 1.1 (momentum and yaw).
struct V { public double X, Z; public V(double x, double z) { X = x; Z = z; }
	public static V operator +(V a, V b) => new(a.X + b.X, a.Z + b.Z); public static V operator -(V a, V b) => new(a.X - b.X, a.Z - b.Z);
	public static V operator *(V a, double k) => new(a.X * k, a.Z * k); public static double operator *(V a, V b) => a.X * b.X + a.Z * b.Z; }

sealed class Ship
{
	public double L, W, M, Yaw, Kn, Spin; public V P, Drift;
	public Ship(double l, double w, double t, double x, double z, double yaw, double kn) { L = l; W = w; M = t * 1000; P = new V(x, z); Yaw = yaw; Kn = kn; }
	public V F => new(Math.Sin(Yaw * Math.PI / 180), Math.Cos(Yaw * Math.PI / 180));
	public V R => new(F.Z, -F.X);
	public V Vel => F * (Kn * Bench.K) + Drift;
	public IEnumerable<V> Corners() { foreach (var (a, b) in new[] { (1, 1), (1, -1), (-1, -1), (-1, 1) }) yield return P + F * (a * L / 2) + R * (b * W / 2); }
	public bool In(V q) => Math.Abs((q - P) * F) <= L / 2 && Math.Abs((q - P) * R) <= W / 2;
	public V Clamp(V q) => P + F * Math.Clamp((q - P) * F, -L / 2, L / 2) + R * Math.Clamp((q - P) * R, -W / 2, W / 2);
	public void Move(double dt) { P += Vel * dt; Yaw += Spin * dt; Drift *= Math.Exp(-dt / 6); Spin *= Math.Exp(-dt / 5); }
}

static class Bench
{
	public const double K = 0.514444, Dt = 0.02;
	static int _failed;

	static bool Overlap(Ship a, Ship b, out V n, out double depth, out V at)
	{
		n = default; at = default; depth = 1e9; V d = b.P - a.P;
		foreach (var ax in new[] { a.F, a.R, b.F, b.R })
		{
			double o = a.L / 2 * Math.Abs(a.F * ax) + a.W / 2 * Math.Abs(a.R * ax) + b.L / 2 * Math.Abs(b.F * ax) + b.W / 2 * Math.Abs(b.R * ax) - Math.Abs(d * ax);
			if (o <= 0) return false;
			if (o < depth) { depth = o; n = d * ax >= 0 ? ax : ax * -1; }
		}
		var c = a.Corners().Where(b.In).Concat(b.Corners().Where(a.In)).ToList();
		at = c.Count > 0 ? c.Aggregate((p, q) => p + q) * (1.0 / c.Count) : (a.Clamp(b.P) + b.Clamp(a.P)) * 0.5;
		return true;
	}

	static void Collide(Ship a, Ship b)
	{
		if (!Overlap(a, b, out var n, out var depth, out var at)) return;
		double wa = b.M / (a.M + b.M);
		a.P -= n * (depth * 0.5 * wa); b.P += n * (depth * 0.5 * (1 - wa));
		double vn = (a.Vel - b.Vel) * n;
		if (vn <= 0.02) return;
		double j = a.M * b.M / (a.M + b.M) * vn;
		Kick(a, n * (-j / a.M), at); Kick(b, n * (j / b.M), at);
	}

	static void Kick(Ship o, V dv, V at)
	{
		double along = dv * o.F; o.Kn += along / K; o.Drift += dv - o.F * along;
		V r = at - o.P;
		o.Spin = Math.Clamp(o.Spin - (r.X * dv.Z - r.Z * dv.X) / ((o.L * o.L + o.W * o.W) / 12) * 180 / Math.PI, -6, 6);
	}

	/// <summary>Boarding Parties 1.2.2: straight blend of the pose in 12 s.</summary>
	sealed class Old
	{
		readonly double _x, _z, _yaw, _end, _side, _lat, _zEnd; double _h;
		public Old(Ship b, Ship t, V rel, double yaw, int side) { _x = rel.X; _z = rel.Z; _yaw = yaw; _end = Math.Abs(yaw) > 90 ? 180 * Math.Sign(yaw) : 0; _side = side; _lat = (b.W + t.W) / 2 + 2.5; _zEnd = Math.Clamp(rel.Z, -t.L / 2, t.L / 2); }
		public (double, double, double) Step(double dt) { _h = Math.Min(1, _h + dt / 12); double s = _h * _h * (3 - 2 * _h); return (_x + (_side * _lat - _x) * s, _z + (_zEnd - _z) * s, _yaw + (_end - _yaw) * s); }
	}

	static void Haul(string name, Func<(Ship b, Ship t, int side)> make, double dtHold = Dt)
	{
		Console.WriteLine(name);
		foreach (var mode in new[] { "1.2.2 + collisions", "1.3.0 + old Ramming", "1.3.0" })
		{
			var (b, t, side) = make();
			double yaw0 = t.Yaw; V p0 = t.P, r0 = t.R; V d = b.P - t.P; var rel = new V(d * t.R, d * t.F);
			double ry = ((b.Yaw - t.Yaw + 540) % 360) - 180;
			bool isOld = mode[2] == '2';
			var old = new Old(b, t, rel, ry, side == 0 ? (rel.X >= 0 ? 1 : -1) : side);
			var path = new HaulPath(b.L, b.W, t.L, t.W, rel.X, rel.Z, ry, side);
			double start = Math.Min(0, path.Clearance), worst = 0, maxSpin = 0, spin = 0, jump = 0, lastX = rel.X, acc = 0; bool guard = false; var g = new SpinGuard();
			for (double time = 0; time < 90; time += Dt)
			{
				t.Move(Dt); b.Move(Dt);
				if (mode != "1.3.0") Collide(b, t);
				acc += Dt; if (acc < dtHold - 1e-9) continue;
				double x, z, y;
				if (isOld) (x, z, y) = old.Step(acc);
				else { path.Step(acc); (x, z, y) = (path.X, path.Z, path.Yaw); worst = Math.Min(worst, path.Clearance); jump = Math.Max(jump, Math.Abs(x - lastX) / acc); lastX = x; guard |= g.Tripped(t.Yaw, acc, 6, 4); }
				acc = 0;
				b.P = t.P + t.R * x + t.F * z; b.Yaw = t.Yaw + y; b.Kn = t.Kn * Math.Cos(y * Math.PI / 180);
				maxSpin = Math.Max(maxSpin, Math.Abs(t.Spin));
			}
			spin = Math.Abs(t.Yaw - yaw0); double slip = Math.Abs((t.P - p0) * r0);
			string extra = isOld ? "" : $", alongside after {path.Time:0} s, worst overlap {-worst:0.0} m (at the start {-start:0.0})";
			Console.WriteLine($"   {mode,-20} turned {spin,4:0} deg, {maxSpin:0.0} deg/s, pushed {slip,4:0} m{extra}");
			if (mode == "1.3.0")
			{
				bool ok = spin < 0.01 && slip < 0.01 && path.Done && !guard && worst >= start - 0.01 && jump <= 3.01
					&& Math.Abs(path.Clearance - HaulPath.Gap) < 0.06 && Math.Abs(path.Yaw - path.FinalYaw) < 0.02;
				if (!ok) { _failed++; Console.WriteLine($"   FAILED (done {path.Done}, guard {guard}, clearance {path.Clearance:0.00}, jump {jump:0.0} m/s)"); }
			}
		}
	}

	/// <summary>Two ships ordered to board each other, steered as BoardJob.Approach does; nobody's hooks bite.</summary>
	static double Dance(bool yields, Random r, out double closest)
	{
		double brg = r.NextDouble() * 2 * Math.PI, far = 80 + 400 * r.NextDouble();
		var a = new Ship(45, 12, 1200, 0, 0, 360 * r.NextDouble(), 5); var b = new Ship(45, 12, 1200, far * Math.Sin(brg), far * Math.Cos(brg), 360 * r.NextDouble(), 5); double total = 0; closest = 1e9;
		int sa = 0, sb = 0;
		for (double time = 0; time < 600; time += 0.1)
		{
			double ya = a.Yaw, yb = b.Yaw;
			Steer(a, b, ref sa, false); Steer(b, a, ref sb, yields);
			a.P += a.F * (a.Kn * K * 0.1); b.P += b.F * (b.Kn * K * 0.1);
			total += Math.Abs(a.Yaw - ya) + Math.Abs(b.Yaw - yb);
			V d = b.P - a.P; closest = Math.Min(closest, Math.Sqrt(d * d));
		}
		return total;
	}

	static void Steer(Ship me, Ship t, ref int side, bool yield)
	{
		if (yield) { me.Kn += Math.Sign(2 - me.Kn) * 0.02; return; }
		V d = me.P - t.P; if (side == 0) side = d * t.R >= 0 ? 1 : -1;
		double lat = (me.W + t.W) / 2 + 10, far = Math.Sqrt(d * d);
		V goal = t.P + t.R * (side * lat) + t.Vel * Math.Min(90, far / (9 * K)); V to = goal - me.P; double dist = Math.Sqrt(to * to), crs, want;
		if (dist > 80) { crs = Math.Atan2(to.X, to.Z) * 180 / Math.PI; want = dist < 400 ? Math.Max(t.Kn + 3, 3) : 9; }
		else { double off = (d * t.R) * side - (me.W + t.W) / 2; crs = t.Yaw - side * Math.Clamp(off * 0.8, -12, 25); want = Math.Max(0, t.Kn + Math.Clamp(-(d * t.F) / 25, -3, 4)); }
		want = Math.Min(want, 9);
		double turn = ((crs - me.Yaw + 540) % 360 + 360) % 360 - 180; me.Yaw += Math.Clamp(turn, -0.25, 0.25); me.Kn += Math.Clamp(want - me.Kn, -0.02, 0.02);
	}

	static int Main()
	{
		Ship T(double kn = 3) => new(45, 12, 1200, 0, 0, 0, kn);
		Haul("side by side, equal ships", () => (new Ship(45, 12, 1200, 35, 0, 5, 4), T(4), 0));
		Haul("square into her side after a ram, equal ships", () => (new Ship(45, 12, 1200, 28, 8, -90, 3), T(), 0));
		Haul("square, big boarder on a small prize", () => (new Ship(55, 15, 3000, 33, 5, -90, 3), new Ship(28, 8, 250, 0, 0, 0, 3), 0));
		Haul("square, small boarder on a big prize", () => (new Ship(28, 8, 250, 21, 8, -90, 3), new Ship(55, 15, 3000, 0, 0, 0, 3), 0));
		Haul("at 45 degrees", () => (new Ship(45, 12, 1200, 24, 5, -45, 3), T(), 0));
		Haul("on opposite courses, 150 degrees", () => (new Ship(45, 12, 1200, 20, 5, 150, 3), T(4), 0));
		Haul("ordered on the other side", () => (new Ship(45, 12, 1200, 18, 5, 10, 3), T(), -1));
		Haul("hooks from ahead, across her bows", () => (new Ship(45, 12, 1200, 6, 40, 80, 2), T(2), 0));
		Haul("two triremes, ram buried in the side", () => (new Ship(37, 5.5, 45, 19, -4, -88, 2), new Ship(37, 5.5, 45, 0, 0, 0, 2), 0));
		Haul("time compression: a frame every 2 s", () => (new Ship(45, 12, 1200, 28, 8, -90, 3), T(), 0), 2.0);
		var rnd = new Random(1); int bad = 0; string first = null;
		for (int i = 0; i < 20000; i++)
		{
			double lb = 15 + rnd.NextDouble() * 60, wb = lb * (0.15 + 0.15 * rnd.NextDouble()), lt = 15 + rnd.NextDouble() * 60, wt = lt * (0.15 + 0.15 * rnd.NextDouble());
			double yaw = rnd.NextDouble() * 360 - 180, x = (rnd.NextDouble() * 2 - 1) * (lb + wt) * 0.7, z = (rnd.NextDouble() * 2 - 1) * (lt + lb) * 0.6;
			var p = new HaulPath(lb, wb, lt, wt, x, z, yaw, 1); double s = Math.Min(0, p.Clearance), w = 0;
			for (double t = 0; t < 90 && !p.Done; t += 0.05) { p.Step(0.05); w = Math.Min(w, p.Clearance); }
			if (!p.Done || w < s - 0.3) { bad++; first ??= $"L {lb:0.0}/{lt:0.0} W {wb:0.0}/{wt:0.0} x {x:0.0} z {z:0.0} yaw {yaw:0}: done {p.Done} in {p.Time:0} s, overlap {-w:0.0} from {-s:0.0}"; }
		}
		Console.WriteLine($"random starts: {bad} of 20000 bad {first}"); _failed += bad > 0 ? 1 : 0;
		foreach (bool y in new[] { false, true })
		{
			var r = new Random(7); var turns = new List<double>(); int met = 0;
			for (int i = 0; i < 500; i++) { turns.Add(Dance(y, r, out var c)); if (c < 45 + 12) met++; }
			turns.Sort();
			Console.WriteLine($"ordered to board each other, 500 starts, 10 minutes ({(y ? "1.3.0" : "1.2.2")}): turned in all, median {turns[250]:0} deg, worst twentieth {turns[475]:0} deg, over 720 deg {turns.Count(t => t > 720)}; within hook range {met}");
		}
		Console.WriteLine(_failed == 0 ? "ALL PASSED" : $"{_failed} FAILED");
		return _failed;
	}
}
