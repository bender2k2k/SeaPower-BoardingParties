using System;

namespace BoardingParties;

/// <summary>Where a helicopter can hover to land its men by rope, from a grid of heights over the ship. No game types: shared with the bench.</summary>
internal struct DropSpot
{
	/// <summary>metres in the ship's axes: ahead of the centre; deck and hover height over the sea</summary>
	public double Z, Deck, Hover;

	public double Rope => Hover - Deck;

	/// <summary>top[iz, ix]: height (m) of what is under each point, NaN where there is no ship; zs, xs the coordinates; rotor = clear radius.</summary>
	public static bool Find(double[] zs, double[] xs, double[,] top, double rotor, out DropSpot best)
	{
		best = default;
		bool found = false;
		double score = double.MaxValue;
		int mid = xs.Length / 2;
		for (int i = 0; i < zs.Length; i++)
		{
			double deck = top[i, mid];
			if (double.IsNaN(deck))
			{
				continue;
			}
			double high = deck;
			for (int j = 0; j < zs.Length; j++)
			{
				for (int k = 0; k < xs.Length; k++)
				{
					double dz = zs[j] - zs[i], dx = xs[k] - xs[mid];
					if (dz * dz + dx * dx <= rotor * rotor && !double.IsNaN(top[j, k]))
					{
						high = Math.Max(high, top[j, k]);
					}
				}
			}
			DropSpot s = new DropSpot { Z = zs[i], Deck = deck, Hover = Math.Max(high + 7.0, deck + 12.0) };
			// a short rope first; then the lower deck: aerials and funnels on the superstructure are not in the collision shapes
			double q = s.Rope + 0.05 * deck;
			if (q < score - 1e-9)
			{
				score = q;
				best = s;
				found = true;
			}
		}
		return found;
	}
}
