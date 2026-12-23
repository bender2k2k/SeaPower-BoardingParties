using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>What is seen of a modern boarding: the rope and the men going down it, the boat, the men on deck.</summary>
internal static class TeamVisuals
{
	private sealed class Show
	{
		public TeamJob J;

		public GameObject Rope, Boat;

		public readonly List<GameObject> OnRope = new List<GameObject>(), OnDeck = new List<GameObject>();

		public float Clock;

		/// <summary>the boat on its way back to the ship</summary>
		public Mover Home;

		public ObjectBase Ship;
	}

	private static readonly Dictionary<TeamJob, Show> Shows = new Dictionary<TeamJob, Show>();

	private static readonly List<Show> Homing = new List<Show>();

	private static Material _dark, _grey;

	public static void Reset()
	{
		foreach (Show s in Shows.Values)
		{
			Clear(s, true);
		}
		foreach (Show s in Homing)
		{
			Clear(s, true);
		}
		Shows.Clear();
		Homing.Clear();
		_dark = _grey = null;
	}

	private static Material Paint(ObjectBase like, Color colour)
	{
		foreach (UnityEngine.Renderer r in like.GetComponentsInChildren<UnityEngine.Renderer>())
		{
			if (r is MeshRenderer && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Color") && r.sharedMaterial.HasProperty("_MainTex") && r.sharedMaterial.renderQueue < 2500)
			{
				Material m = new Material(r.sharedMaterial) { name = "BP_paint" };
				Texture2D t = new Texture2D(2, 2);
				t.SetPixels(new[] { colour, colour, colour, colour });
				t.Apply();
				m.SetTexture("_MainTex", t);
				m.SetColor("_Color", Color.white);
				if (m.HasProperty("_BumpMap"))
				{
					m.SetTexture("_BumpMap", null);
				}
				return m;
			}
		}
		return null;
	}

	public static void Start(TeamJob j)
	{
		if (!Plugin.Animate.Value || Shows.ContainsKey(j))
		{
			return;
		}
		try
		{
			_dark ??= Paint(j.Target, new Color(0.07f, 0.08f, 0.09f));
			_grey ??= Paint(j.Target, new Color(0.30f, 0.32f, 0.33f));
			Show s = new Show { J = j };
			if (j.ByAir)
			{
				s.Rope = Shape(PrimitiveType.Cylinder, _dark, null);
				for (int i = 0; i < 3; i++)
				{
					s.OnRope.Add(Man());
				}
			}
			else
			{
				s.Boat = Boat(Math.Min(12, j.Waiting));
			}
			Shows[j] = s;
		}
		catch (Exception ex)
		{
			Plugin.Log("Team visuals: " + ex.Message);
		}
	}

	public static void Stop(TeamJob j)
	{
		if (!Shows.TryGetValue(j, out Show s))
		{
			return;
		}
		Shows.Remove(j);
		if (s.Boat != null && j.Mover != null && Util.Alive(j.Carrier))
		{
			Clear(s, false);
			Vector3 d = (s.Boat.transform.position - j.Carrier.transform.position) * Util.U2M;
			s.Home = new Mover(d.x, 0, d.z, j.Mover.VX, j.Mover.VZ, j.Mover.Heading) { Boat = true, MaxSpeed = 13, Accel = 2 };
			s.Ship = j.Carrier;
			Homing.Add(s);
			return;
		}
		Clear(s, true);
	}

	private static void Clear(Show s, bool boat)
	{
		foreach (GameObject g in s.OnRope)
		{
			Kill(g);
		}
		foreach (GameObject g in s.OnDeck)
		{
			Kill(g);
		}
		s.OnRope.Clear();
		s.OnDeck.Clear();
		Kill(s.Rope);
		s.Rope = null;
		if (boat)
		{
			Kill(s.Boat);
			s.Boat = null;
		}
	}

	private static void Kill(GameObject g)
	{
		if (g != null)
		{
			UnityEngine.Object.Destroy(g);
		}
	}

	public static void Tick(float dt)
	{
		foreach (Show s in Shows.Values)
		{
			try
			{
				s.Clock += dt;
				Draw(s);
			}
			catch
			{
			}
		}
		for (int i = Homing.Count - 1; i >= 0; i--)
		{
			Show s = Homing[i];
			bool done = true;
			try
			{
				if (Util.Alive(s.Ship))
				{
					s.Clock += dt;
					Vector3 v = Util.Velocity(s.Ship) * Util.U2M;
					Vector3 right = s.Ship.transform.right;
					float side = right.x * (float)s.Home.X + right.z * (float)s.Home.Z >= 0f ? 1f : -1f;
					s.Home.Step(dt, v.x, v.z, s.Ship.transform.eulerAngles.y, side * (Util.SizeM(s.Ship).y * 0.5f + 3f), 0, 0, 0);
					Place(s.Boat, s.Ship, s.Home, s.Clock);
					done = s.Home.Dist < 5.0;
				}
			}
			catch
			{
			}
			if (done)
			{
				Clear(s, true);
				Homing.RemoveAt(i);
			}
		}
	}

	private static void Place(GameObject boat, ObjectBase to, Mover m, float clock)
	{
		Vector3 p = to.transform.position;
		boat.transform.position = new Vector3(p.x + (float)m.X * Util.M2U, (0.25f + 0.25f * Mathf.Sin(clock * 2.1f)) * Util.M2U, p.z + (float)m.Z * Util.M2U);
		boat.transform.eulerAngles = new Vector3(-Mathf.Clamp((float)m.Speed * 0.5f, 0f, 6f) + 2f * Mathf.Sin(clock * 1.7f), (float)m.Heading, 2f * Mathf.Sin(clock * 1.3f));
	}

	private static void Draw(Show s)
	{
		TeamJob j = s.J;
		if (s.Boat != null && j.Mover != null)
		{
			Place(s.Boat, j.Target, j.Mover, s.Clock);
		}
		bool rope = j.ByAir && j.Flying && j.Phase == TeamPhase.Transfer;
		if (s.Rope != null)
		{
			if (s.Rope.activeSelf != rope)
			{
				s.Rope.SetActive(rope);
			}
			UnityEngine.Transform t = j.Target.transform;
			Vector3 top = j.Carrier != null ? j.Carrier.transform.position : t.position;
			Vector3 bottom = t.position + Quaternion.Euler(0f, t.eulerAngles.y, 0f) * new Vector3(0f, 0f, (float)j.Deck.Spot.Z * Util.M2U);
			bottom.y = (float)j.Deck.Spot.Deck * Util.M2U;
			if (rope)
			{
				s.Rope.transform.position = (top + bottom) * 0.5f;
				s.Rope.transform.up = (top - bottom).normalized;
				s.Rope.transform.localScale = new Vector3(0.12f * Util.M2U, (top - bottom).magnitude * 0.5f, 0.12f * Util.M2U);
			}
			for (int i = 0; i < s.OnRope.Count; i++)
			{
				bool on = rope && i < j.Waiting;
				s.OnRope[i].SetActive(on);
				if (on)
				{
					float f = Mathf.Repeat(s.Clock / 9f + i / 3f, 1f);
					s.OnRope[i].transform.position = Vector3.Lerp(top, bottom, f);
					s.OnRope[i].transform.rotation = Quaternion.Euler(0f, i * 120f, 0f);
				}
			}
		}
		// the men who are aboard, spreading along the deck near the place where they landed
		int men = Math.Min(16, j.Landed);
		if (j.Deck == null)
		{
			return;
		}
		while (s.OnDeck.Count < men)
		{
			GameObject g = Man();
			g.transform.SetParent(j.Target.transform, worldPositionStays: false);
			int n = s.OnDeck.Count;
			float z = j.ByAir ? (float)j.Deck.Spot.Z : j.Deck.LadderZ;
			float y = j.ByAir ? (float)j.Deck.Spot.Deck : j.Deck.Freeboard;
			float x = j.ByAir ? 0f : j.BoatSide * Util.SizeM(j.Target).y * 0.36f;
			g.transform.localPosition = new Vector3(x + (n % 3 - 1) * 1.4f, y + 0.9f, z + (n / 3 - 2) * 1.6f) * Util.M2U;
			g.transform.localRotation = Quaternion.Euler(0f, n * 77f, 0f);
			s.OnDeck.Add(g);
		}
		for (int i = 0; i < s.OnDeck.Count; i++)
		{
			// the last go below as the ship is searched
			bool seen = i < men && (j.Fight == null || i < 4 || s.Clock % 400f < 60f + 15f * i);
			if (s.OnDeck[i].activeSelf != seen)
			{
				s.OnDeck[i].SetActive(seen);
			}
		}
	}

	private static GameObject Shape(PrimitiveType type, Material m, UnityEngine.Transform parent)
	{
		GameObject g = GameObject.CreatePrimitive(type);
		g.name = "BP_team";
		Collider c = g.GetComponent<Collider>();
		if (c != null)
		{
			c.enabled = false;
			UnityEngine.Object.Destroy(c);
		}
		if (m != null)
		{
			g.GetComponent<UnityEngine.Renderer>().sharedMaterial = m;
		}
		if (parent != null)
		{
			g.transform.SetParent(parent, worldPositionStays: false);
		}
		return g;
	}

	private static GameObject Man()
	{
		GameObject g = Shape(PrimitiveType.Capsule, _dark, null);
		g.transform.localScale = new Vector3(0.5f, 0.75f, 0.4f) * Util.M2U;
		GameObject head = Shape(PrimitiveType.Sphere, _dark, g.transform);
		head.transform.localPosition = new Vector3(0f, 1.15f, 0f);
		head.transform.localScale = new Vector3(0.5f, 0.32f, 0.6f);
		return g;
	}

	/// <summary>A rigid inflatable, 9 m long.</summary>
	private static GameObject Boat(int men)
	{
		GameObject boat = new GameObject("BP_boat");
		boat.transform.localScale = Vector3.one * Util.M2U;
		void Part(PrimitiveType t, Material m, Vector3 at, Vector3 rot, Vector3 size)
		{
			GameObject g = Shape(t, m, boat.transform);
			g.transform.localPosition = at;
			g.transform.localEulerAngles = rot;
			g.transform.localScale = size;
		}
		Part(PrimitiveType.Capsule, _dark, new Vector3(-1.15f, 0.45f, -0.6f), new Vector3(90f, 0f, 0f), new Vector3(0.6f, 3.6f, 0.6f));
		Part(PrimitiveType.Capsule, _dark, new Vector3(1.15f, 0.45f, -0.6f), new Vector3(90f, 0f, 0f), new Vector3(0.6f, 3.6f, 0.6f));
		Part(PrimitiveType.Capsule, _dark, new Vector3(-0.62f, 0.55f, 3.5f), new Vector3(83f, 32f, 0f), new Vector3(0.58f, 1.25f, 0.58f));
		Part(PrimitiveType.Capsule, _dark, new Vector3(0.62f, 0.55f, 3.5f), new Vector3(83f, -32f, 0f), new Vector3(0.58f, 1.25f, 0.58f));
		Part(PrimitiveType.Cube, _grey, new Vector3(0f, 0.2f, -0.4f), Vector3.zero, new Vector3(2f, 0.3f, 7.4f));
		Part(PrimitiveType.Cube, _grey, new Vector3(0f, 0.9f, -0.9f), Vector3.zero, new Vector3(0.8f, 1.1f, 0.7f));
		Part(PrimitiveType.Cube, _dark, new Vector3(0f, 0.8f, -4f), Vector3.zero, new Vector3(1.2f, 1.1f, 0.6f));
		for (int i = 0; i < men; i++)
		{
			GameObject g = Man();
			g.transform.SetParent(boat.transform, worldPositionStays: false);
			g.transform.localScale = new Vector3(0.5f, 0.6f, 0.45f);
			g.transform.localPosition = new Vector3(i % 2 == 0 ? -0.65f : 0.65f, 0.95f, 2.2f - i / 2 * 1.0f);
		}
		return boat;
	}
}
