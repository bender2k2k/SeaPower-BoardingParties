using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>The shape of a ship as a helicopter or a boat sees it, measured on her colliders.</summary>
internal static class Decks
{
	private static readonly Dictionary<ObjectBase, Shape> Known = new Dictionary<ObjectBase, Shape>();

	internal sealed class Shape
	{
		public DropSpot Spot;

		/// <summary>lowest side of the hull (m over the sea), and where along her length</summary>
		public float Freeboard, LadderZ;

		public bool Measured;
	}

	public static void Reset()
	{
		Known.Clear();
	}

	public static Shape Of(ObjectBase ship)
	{
		if (Known.TryGetValue(ship, out var s))
		{
			return s;
		}
		Vector2 size = Util.SizeM(ship);
		s = new Shape();
		try
		{
			Measure(ship, size, s);
		}
		catch (Exception ex)
		{
			Plugin.Log("Decks: " + ex.Message);
		}
		if (!s.Measured)
		{
			// nothing to measure: a plain hull of her length
			float deck = Mathf.Clamp(size.x * 0.045f, 1.5f, 16f);
			s.Spot = new DropSpot { Z = -0.2 * size.x, Deck = deck, Hover = deck + 24f };
			s.Freeboard = deck;
			s.LadderZ = -0.15f * size.x;
		}
		Known[ship] = s;
		Plugin.Log($"Deck of {Util.Name(ship)} ({(s.Measured ? "measured" : "estimated")}): drop {s.Spot.Z:0} m from the centre, deck {s.Spot.Deck:0.0} m, hover {s.Spot.Hover:0.0} m; freeboard {s.Freeboard:0.0} m at {s.LadderZ:0} m");
		return s;
	}

	private static void Measure(ObjectBase ship, Vector2 size, Shape s)
	{
		Collider[] parts = ship.GetComponentsInChildren<Collider>();
		UnityEngine.Transform t = ship.transform;
		Quaternion turn = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
		const int NZ = 41, NX = 5;
		double[] zs = new double[NZ], xs = new double[NX];
		double[,] top = new double[NZ, NX];
		for (int i = 0; i < NZ; i++)
		{
			zs[i] = (i / (double)(NZ - 1) - 0.5) * 0.9 * size.x;
		}
		for (int k = 0; k < NX; k++)
		{
			xs[k] = (k / (double)(NX - 1) - 0.5) * 0.7 * size.y;
		}
		int hits = 0;
		for (int i = 0; i < NZ; i++)
		{
			for (int k = 0; k < NX; k++)
			{
				float y = Top(parts, t.position, turn, (float)xs[k], (float)zs[i]);
				top[i, k] = float.IsNaN(y) ? double.NaN : y;
				if (!float.IsNaN(y))
				{
					hits++;
				}
			}
		}
		if (hits < NZ)
		{
			return;
		}
		if (!DropSpot.Find(zs, xs, top, 11.0, out s.Spot))
		{
			return;
		}
		// the ladder goes up where the side is lowest, on the middle two thirds of the hull
		s.Freeboard = float.MaxValue;
		for (int i = NZ / 6; i < NZ - NZ / 6; i++)
		{
			float y = Mathf.Min(Side(parts, t.position, turn, size.y, (float)zs[i], 1f), Side(parts, t.position, turn, size.y, (float)zs[i], -1f));
			if (y > 0.3f && y < s.Freeboard - 0.05f)
			{
				s.Freeboard = y;
				s.LadderZ = (float)zs[i];
			}
		}
		if (s.Freeboard == float.MaxValue)
		{
			s.Freeboard = Mathf.Clamp(size.x * 0.045f, 1.5f, 16f);
			s.LadderZ = -0.15f * size.x;
		}
		s.Measured = true;
	}

	/// <summary>How far from the middle line her side is where the ladder hangs (m).</summary>
	public static float SideX(ObjectBase ship, Shape s, float side)
	{
		float half = Util.SizeM(ship).y * 0.5f, best = float.NaN;
		try
		{
			UnityEngine.Transform t = ship.transform;
			Quaternion turn = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
			foreach (float up in new[] { 0.85f, 0.5f })
			{
				Vector3 from = t.position + turn * (new Vector3(side * (half + 12f), 0f, s.LadderZ) * Util.M2U);
				from.y = Mathf.Max(0.8f, s.Freeboard * up) * Util.M2U;
				Ray ray = new Ray(from, turn * new Vector3(-side, 0f, 0f));
				foreach (Collider c in ship.GetComponentsInChildren<Collider>())
				{
					if (c != null && c.enabled && !c.isTrigger && c.Raycast(ray, out RaycastHit hit, (half + 12f) * Util.M2U))
					{
						float x = half + 12f - hit.distance * Util.U2M;
						if (float.IsNaN(best) || x > best)
						{
							best = x;
						}
					}
				}
			}
		}
		catch
		{
		}
		return float.IsNaN(best) || best < half * 0.5f || best > half * 1.3f ? half : best;
	}

	private static float Side(Collider[] parts, Vector3 at, Quaternion turn, float beam, float z, float side)
	{
		float y = Top(parts, at, turn, side * beam * 0.42f, z);
		return float.IsNaN(y) ? float.MaxValue : y;
	}

	private static float Top(Collider[] parts, Vector3 at, Quaternion turn, float x, float z)
	{
		Vector3 from = at + turn * (new Vector3(x, 0f, z) * Util.M2U);
		from.y = 120f * Util.M2U;
		Ray ray = new Ray(from, Vector3.down);
		float best = float.NaN;
		foreach (Collider c in parts)
		{
			if (c != null && c.enabled && !c.isTrigger && c.Raycast(ray, out RaycastHit hit, 125f * Util.M2U))
			{
				float y = hit.point.y * Util.U2M;
				if (float.IsNaN(best) || y > best)
				{
					best = y;
				}
			}
		}
		return best;
	}
}
