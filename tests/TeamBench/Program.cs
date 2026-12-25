using System;
using System.Collections.Generic;
using System.Linq;
using BoardingParties;

int bad = 0;
void Check(string what, bool ok, string got)
{
	Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}: {got}");
	if (!ok) bad++;
}

// ---- crews against real complements
(string name, ShipKind k, double t, int real, double tol)[] ships =
{
	("Osa", ShipKind.Warship, 210, 28, .3), ("Perry", ShipKind.Warship, 4100, 215, .3), ("Spruance", ShipKind.Warship, 8000, 330, .3),
	("Kirov", ShipKind.Warship, 28000, 750, .3), ("Essex", ShipKind.Carrier, 36000, 2600, .3), ("Nimitz", ShipKind.Carrier, 100000, 5500, .3),
	("coaster 500 t", ShipKind.Merchant, 500, 8, .5), ("freighter 30,000 t", ShipKind.Merchant, 30000, 25, .3), ("tanker 250,000 t", ShipKind.Merchant, 250000, 28, .3),
	("trawler 200 t", ShipKind.SmallCivilian, 200, 6, .5), ("oiler 40,000 t", ShipKind.Auxiliary, 40000, 450, .4)
};
foreach (var s in ships)
{
	int c = Crews.Default(s.k, s.t);
	Check($"crew of {s.name}", Math.Abs(c - s.real) <= s.tol * s.real + 1, $"{c} (real {s.real}), team by boat {Crews.BoatTeam(s.t, c)}");
}
for (double t = 1; t < 5e5; t *= 1.3)
	foreach (ShipKind k in Enum.GetValues(typeof(ShipKind)))
		if (Crews.Default(k, t) < 1) Check("crew never empty", false, $"{k} {t}");

// ---- fights
var rng = new Random(1);
(double taken, double min, double left) Run(Mood m, int team, int crew, int n = 4000)
{
	int won = 0; double time = 0, left = 0; int stuck = 0;
	for (int i = 0; i < n; i++)
	{
		var f = new TeamFight(m, team, crew, 3, rng.NextDouble);
		FightEnd e = FightEnd.None;
		int k = 0;
		while (e == FightEnd.None && k++ < 40000) e = f.Step(0.5, rng.NextDouble);
		if (e == FightEnd.None) stuck++;
		if (e == FightEnd.Taken) { won++; time += f.Time; left += f.Team; }
	}
	if (stuck > 0) Check("every fight ends", false, $"{m} {team} v {crew}: {stuck} endless");
	return ((double)won / n, won > 0 ? time / won / 60 : 0, won > 0 ? left / won : 0);
}
void Fight(string what, Mood m, int team, int crew, double lo, double hi)
{
	var r = Run(m, team, crew);
	Check(what, r.taken >= lo && r.taken <= hi, $"taken {r.taken:P1}, {r.min:0.0} min, {r.left:0.0} of {team} left");
}
Fight("compliant merchant, 12 v 24", Mood.Compliant, 12, 24, 1, 1);
Fight("barricaded merchant, 12 v 24", Mood.Obstructs, 12, 24, 1, 1);
Fight("merchant that resists, 16 v 24", Mood.Resists, 16, 24, .97, 1);
Fight("merchant that resists, 4 v 24", Mood.Resists, 4, 24, .5, .98);
Fight("missile boat, 16 v 28", Mood.Warship, 16, 28, .5, 1);
Fight("corvette, 16 v 90", Mood.Warship, 16, 90, 0, .25);
Fight("frigate, 16 v 215", Mood.Warship, 16, 215, 0, .01);
Fight("frigate, 30 v 215", Mood.Warship, 30, 215, 0, .05);
Fight("frigate wrecked to 12%, 16 v 26", Mood.Warship, 16, 26, .5, 1);
Fight("prize crew retaken, 16 v 8", Mood.Garrison, 16, 8, .85, 1);
Fight("prize crew holds, 8 v 16", Mood.Garrison, 8, 16, 0, .15);

Fight("pirates, 5 from a Boghammar v merchant that resists", Mood.Resists, 5, 20, .4, 1);
{
	(double taken, double left) Held(int team, int pirates, double w)
	{
		int won = 0; double left = 0;
		for (int i = 0; i < 4000; i++)
		{
			var f = new TeamFight(Mood.Garrison, team, pirates, 3, rng.NextDouble, w); FightEnd e = FightEnd.None;
			while (e == FightEnd.None) e = f.Step(0.5, rng.NextDouble);
			if (e == FightEnd.Taken) { won++; left += f.Team; }
		}
		return (won / 4000.0, won > 0 ? left / won : 0);
	}
	var a = Held(12, 8, 1.8); Check("12 marines retake a prize from 8 pirates", a.taken > .9, $"{a.taken:P0}, {a.left:0.0} left");
	a = Held(8, 8, 1.8); Check("8 marines against 8 pirates", a.taken > .5, $"{a.taken:P0}, {a.left:0.0} left");
	a = Held(5, 8, 1.8); Check("5 marines against 8 pirates", a.taken < .6, $"{a.taken:P0}, {a.left:0.0} left");
}
foreach (var c in new[] { ("raft 1 t", 1.0, 0), ("Boghammar 7 t", 7, 5), ("Zhuk 39 t", 39, 6), ("P-6 77 t", 77, 8), ("Komar 81 t", 81, 8) })
	Check($"men of {c.Item1}", Crews.BoatTeam(c.Item2, 5) == c.Item3, $"{Crews.BoatTeam(c.Item2, 5)}");

// ---- small craft alongside with their own hull: they arrive and never cut through the ship
{
	int never = 0, through = 0, n = 4000; var when = new List<double>();
	for (int i = 0; i < n; i++)
	{
		double L = 50 + 250 * rng.NextDouble(), B = L * .15, cb = 2.7 + 5 * rng.NextDouble(), cl = cb * 4.5, ladder = (rng.NextDouble() - .5) * L * .5;
		double kn = rng.NextDouble() * 15, head = rng.NextDouble() * 360, a = rng.NextDouble() * 6.283, h0 = rng.NextDouble() * 360, r = 700;
		var m = new Mover(r * Math.Sin(a), 0, r * Math.Cos(a), 15 * Math.Sin(Rad(h0)), 15 * Math.Cos(Rad(h0)), h0) { Boat = true, MaxSpeed = Math.Min(40, 22 + 24 * rng.NextDouble()) * .5144, Accel = 2 };
		double side = m.X * Math.Cos(Rad(head)) - m.Z * Math.Sin(Rad(head)) >= 0 ? 1 : -1, t = 0, dt = new[] { 1 / 30.0, 1 / 6.0, .5 }[i % 3]; bool cut = false, there = false;
		while (t < 900 && !there)
		{
			double along = m.X * Math.Sin(Rad(head)) + m.Z * Math.Cos(Rad(head)), abeam = m.X * Math.Cos(Rad(head)) - m.Z * Math.Sin(Rad(head));
			if (Math.Abs(along) < L / 2 && Math.Abs(abeam) < B / 2 + cb / 2) cut = true;
			double gx = side * (B / 2 + 1 + cb / 2 + Mover.Wide(along - ladder));
			m.Step(dt, kn * .5144 * Math.Sin(Rad(head)), kn * .5144 * Math.Cos(Rad(head)), head, gx, ladder, 0, 0);
			there = m.Dist < 3 && m.RelSpeed < 1.5; t += dt;
		}
		if (!there) never++; else when.Add(t);
		if (cut) through++;
	}
	when.Sort();
	Check("small craft arrive", never == 0, $"{never} of {n} never; median {(when.Count > 0 ? when[when.Count / 2] : 0):0} s");
	Check("small craft do not cut through the ship", through < n * .01, $"{through} of {n}");
}

// ---- flight and boat runs: they arrive, never overshoot into the ship, keep station at any time step
double Rad(double a) => a * Math.PI / 180;
int runs = 0, late = 0; double worst = 0, maxAcc = 0, minHigh = 999, turnMax = 0; var times = new List<double>();
for (int i = 0; i < 4000; i++)
{
	bool boat = i % 2 == 1;
	double kn = boat ? rng.NextDouble() * 15 : rng.NextDouble() * 25, head = rng.NextDouble() * 360, rate = (rng.NextDouble() - .5) * (boat ? .6 : 1.0);
	double a = rng.NextDouble() * 6.283, r = boat ? 300 + 1552 * rng.NextDouble() : 2500;
	double v0 = boat ? 5 : 60 * rng.NextDouble(), h0 = rng.NextDouble() * 360;
	double gz = (rng.NextDouble() - .5) * 200, gx = boat ? 17 : 0, hover = 20 + 40 * rng.NextDouble();
	var m = new Mover(r * Math.Sin(a), boat ? 0 : 60, r * Math.Cos(a), v0 * Math.Sin(Rad(h0)), v0 * Math.Cos(Rad(h0)), h0) { Boat = boat, MaxSpeed = boat ? 15.4 : 55, Accel = boat ? 2 : 2.2 };
	// time compression up to x60 at 30 steps a second
	double dt = new[] { 1 / 30.0, 1 / 6.0, 1.0, 2.0 }[i % 4 == 0 ? 0 : rng.Next(4)], t = 0, there = -1, vx = m.VX, vz = m.VZ;
	runs++;
	while (t < 900)
	{
		double s = kn * .5144, sx = s * Math.Sin(Rad(head)), sz = s * Math.Cos(Rad(head)), hd = m.Heading;
		m.Step(dt, sx, sz, head, gx, gz, hover, 60);
		maxAcc = Math.Max(maxAcc, Math.Sqrt((m.VX - vx) * (m.VX - vx) + (m.VZ - vz) * (m.VZ - vz)) / dt); vx = m.VX; vz = m.VZ;
		turnMax = Math.Max(turnMax, Math.Abs(Mover.Wrap(m.Heading - hd)) / dt);
		if (!boat && m.Dist > 120) minHigh = Math.Min(minHigh, m.Y);
		bool ok = m.Dist < (boat ? 3 : 5) && m.RelSpeed < 1.5 && (boat || Math.Abs(m.Y - hover) < 1.5);
		if (ok && there < 0) there = t;
		if (there >= 0 && t > there + 30) worst = Math.Max(worst, m.Dist);
		t += dt; head += rate * dt;
	}
	if (there < 0) late++; else times.Add(there);
}
times.Sort();
Check("helicopters and boats arrive", late == 0, $"{runs} runs, {late} never there; median {times[times.Count / 2]:0} s, longest {times[^1]:0} s");
Check("they keep station afterwards", worst < 12, $"worst {worst:0.0} m off");
Check("no jumps", maxAcc < 2.3 && turnMax <= 60.1, $"max {maxAcc:0.00} m/s2, {turnMax:0} deg/s");
Check("height kept away from the ship", minHigh > 44, $"lowest {minHigh:0} m beyond 120 m");

// ---- drop spot
double[] zs = Enumerable.Range(0, 41).Select(i => (i / 40.0 - .5) * 180).ToArray(), xs = { -9, -4.5, 0, 4.5, 9 };
double[,] Grid(Func<double, double, double> f) { var g = new double[41, 5]; for (int i = 0; i < 41; i++) for (int k = 0; k < 5; k++) g[i, k] = f(zs[i], xs[k]); return g; }
DropSpot d;
bool any = DropSpot.Find(zs, xs, Grid((z, x) => z < -60 ? 30 : Math.Abs(z) < 4 || Math.Abs(z - 40) < 4 ? 28 : 9), 11, out d);
Check("freighter with masts: clear hatch", any && d.Rope < 15 && d.Z > -50 && Math.Abs(d.Z) > 14 && Math.Abs(d.Z - 40) > 14, $"z {d.Z:0}, deck {d.Deck:0}, hover {d.Hover:0}, rope {d.Rope:0}");
any = DropSpot.Find(zs, xs, Grid((z, x) => 15), 11, out d);
Check("tanker", any && d.Hover - 15 >= 12, $"hover {d.Hover:0}, rope {d.Rope:0}");
any = DropSpot.Find(zs, xs, Grid((z, x) => double.NaN), 11, out d);
Check("nothing there", !any, "no spot");

Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED");
return bad;
