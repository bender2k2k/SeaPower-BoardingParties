using System;

namespace BoardingParties;

internal enum ShipKind
{
	Merchant,
	SmallCivilian,
	Passenger,
	Warship,
	Carrier,
	Auxiliary,
	Landing
}

/// <summary>People aboard a ship that declares none, from her type and displacement. No game types: shared with the bench.</summary>
internal static class Crews
{
	/// <summary>Under this displacement (t) a ship lowers no boat: she goes alongside herself.</summary>
	public const double Fast = 120.0, Smallest = 3.0;

	public static int Default(ShipKind kind, double tons)
	{
		double d = Math.Max(1.0, tons);
		// fitted on real complements: Osa 28 (210 t), Perry 215 (4,100 t), Spruance 330 (8,000 t), Kirov 750 (28,000 t)
		double naval = 0.76 * Math.Pow(d, 0.675);
		switch (kind)
		{
		case ShipKind.Merchant:
			// coaster 6, 5,000 t 18, 20,000 t 24, never above 30
			return (int)Math.Round(Clamp(6.0 + 9.8 * Math.Log10(d / 300.0), 5.0, 30.0));
		case ShipKind.SmallCivilian:
			return (int)Math.Round(Clamp(2.0 + 2.5 * Math.Log10(Math.Max(1.0, d / 5.0)), 2.0, 12.0));
		case ShipKind.Passenger:
			return (int)Math.Round(Clamp(d / 60.0, 12.0, 900.0));
		case ShipKind.Carrier:
			return Whole(naval * 2.7);
		case ShipKind.Auxiliary:
			return Whole(naval * 0.45);
		case ShipKind.Landing:
			return Whole(naval * 0.6);
		default:
			return Whole(naval);
		}
	}

	/// <summary>Men a modern warship can send away in her boats.</summary>
	public static int BoatTeam(double tons, int crew)
	{
		if (tons < Fast)
		{
			// she carries them herself, over and above the men who sail and fight her: Boghammar 5, Zhuk 6, P-6 8
			return tons < Smallest ? 0 : (int)Math.Round(Clamp(4.6 + tons * 0.045, 4.0, 8.0));
		}
		return (int)Clamp(Math.Min(8.0 + tons / 1000.0, crew * 0.25), 4.0, 16.0);
	}

	private static int Whole(double v)
	{
		return Math.Max(4, (int)Math.Round(v));
	}

	private static double Clamp(double v, double lo, double hi)
	{
		return Math.Max(lo, Math.Min(hi, v));
	}
}
