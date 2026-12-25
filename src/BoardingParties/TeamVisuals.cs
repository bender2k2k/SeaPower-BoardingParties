using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>What is seen of a modern boarding, besides the boat (<see cref="Boats"/>): the rope and the men on it, the ladder, the men on deck.</summary>
internal static class TeamVisuals
{
	private sealed class Post
	{
		public People.Man M;

		public Vector3 From, To;

		public float Face, Born;

		public string Pose;
	}

	private sealed class Show
	{
		public TeamJob J;

		public string Uniform;

		public GameObject Rope, Ladder;

		public readonly List<People.Man> Moving = new List<People.Man>();

		public readonly List<Post> Deck = new List<Post>();

		public float Clock, SideX;
	}

	private static readonly Dictionary<TeamJob, Show> Shows = new Dictionary<TeamJob, Show>();

	private static Material _dark;

	public static void Reset()
	{
		foreach (Show s in Shows.Values)
		{
			Clear(s);
		}
		Shows.Clear();
		_dark = null;
		People.Reset();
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
			Show s = new Show { J = j, Uniform = People.Team(j.Nation) };
			if (j.ByAir)
			{
				s.Rope = Shape(PrimitiveType.Cylinder, null);
			}
			else
			{
				s.SideX = Decks.SideX(j.Target, j.Deck, j.BoatSide);
				s.Ladder = Ladder(j, s.SideX);
			}
			for (int i = 0; i < (j.ByAir ? 3 : 2); i++)
			{
				People.Man m = People.New(s.Uniform, j.ByAir ? "rope" : "climb1", j.Target, j.ByAir ? null : j.Target.transform);
				if (m != null)
				{
					m.Show(false);
					s.Moving.Add(m);
				}
			}
			Shows[j] = s;
		}
		catch (Exception ex)
		{
			Plugin.Log("Team visuals: " + ex);
		}
	}

	public static void Stop(TeamJob j)
	{
		if (Shows.TryGetValue(j, out Show s))
		{
			Shows.Remove(j);
			Clear(s);
		}
	}

	private static void Clear(Show s)
	{
		foreach (People.Man m in s.Moving)
		{
			m.Kill();
		}
		foreach (Post p in s.Deck)
		{
			p.M.Kill();
		}
		s.Moving.Clear();
		s.Deck.Clear();
		Kill(s.Rope);
		Kill(s.Ladder);
		s.Rope = s.Ladder = null;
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
				if (s.J.ByAir)
				{
					Rope(s);
				}
				else
				{
					Climb(s);
				}
				OnDeck(s);
			}
			catch
			{
			}
		}
	}

	private static void Rope(Show s)
	{
		TeamJob j = s.J;
		bool rope = j.Flying && j.Phase == TeamPhase.Transfer && j.Carrier != null;
		if (s.Rope != null && s.Rope.activeSelf != rope)
		{
			s.Rope.SetActive(rope);
		}
		UnityEngine.Transform t = j.Target.transform;
		Vector3 top = Vector3.zero, bottom = Vector3.zero;
		if (rope)
		{
			top = j.Carrier.transform.position;
			bottom = t.position + Quaternion.Euler(0f, t.eulerAngles.y, 0f) * new Vector3(0f, 0f, (float)j.Deck.Spot.Z * Util.M2U);
			bottom.y = (float)j.Deck.Spot.Deck * Util.M2U;
			if (s.Rope != null)
			{
				s.Rope.transform.position = (top + bottom) * 0.5f;
				s.Rope.transform.up = (top - bottom).normalized;
				s.Rope.transform.localScale = new Vector3(0.06f * Util.M2U, (top - bottom).magnitude * 0.5f, 0.06f * Util.M2U);
			}
		}
		for (int i = 0; i < s.Moving.Count; i++)
		{
			People.Man m = s.Moving[i];
			bool on = rope && i < j.Waiting;
			m.Show(on);
			if (on)
			{
				// the figure holds a rope that passes 0.27 m in front of it
				float f = Mathf.Repeat(s.Clock / 9f + i / 3f, 1f);
				Quaternion turn = Quaternion.Euler(0f, t.eulerAngles.y + i * 115f + s.Clock * 14f, 0f);
				Vector3 at = Vector3.Lerp(top + Vector3.down * (2.1f * Util.M2U), bottom, f);
				m.T.position = at - turn * Vector3.forward * (0.27f * Util.M2U);
				m.T.rotation = turn;
			}
		}
	}

	private static void Climb(Show s)
	{
		TeamJob j = s.J;
		bool up = j.Phase == TeamPhase.Transfer;
		if (s.Ladder != null && s.Ladder.activeSelf != (up || j.Phase == TeamPhase.Aboard))
		{
			s.Ladder.SetActive(!s.Ladder.activeSelf);
		}
		for (int i = 0; i < s.Moving.Count; i++)
		{
			People.Man m = s.Moving[i];
			bool on = up && i < j.Waiting;
			m.Show(on);
			if (on)
			{
				float f = Mathf.Repeat(s.Clock / 20f + i * 0.5f, 1f);
				float y = Mathf.Lerp(0.4f, j.Deck.Freeboard - 0.6f, f);
				m.Pose(Mathf.Repeat(s.Clock * 1.1f + i * 0.5f, 1f) < 0.5f ? "climb1" : "climb2");
				m.T.localPosition = new Vector3(j.BoatSide * (s.SideX + 0.42f), y, j.Deck.LadderZ) * Util.M2U;
				m.T.localRotation = Quaternion.Euler(0f, -90f * j.BoatSide, 0f);
			}
		}
	}

	/// <summary>The men who are aboard: each goes from the rope or the ladder to his post; the first kneel and cover the others.</summary>
	private static void OnDeck(Show s)
	{
		TeamJob j = s.J;
		if (j.Deck == null)
		{
			return;
		}
		int men = Math.Min(16, j.Landed);
		while (s.Deck.Count < men)
		{
			int n = s.Deck.Count;
			float z = j.ByAir ? (float)j.Deck.Spot.Z : j.Deck.LadderZ, y = j.ByAir ? (float)j.Deck.Spot.Deck : j.Deck.Freeboard;
			float half = Util.SizeM(j.Target).y * 0.5f, x = j.ByAir ? 0f : j.BoatSide * (half - 1.0f), mid = j.ByAir ? 0f : j.BoatSide * Mathf.Max(0f, half - 2.4f);
			float across = Mathf.Min(1.5f, half * 0.4f);
			Post p = new Post
			{
				From = new Vector3(x, y, z) * Util.M2U,
				To = new Vector3(mid + (n % 3 - 1) * across, y, z + (n / 3 - 2) * 1.9f + (n % 3 == 1 ? 0.6f : 0f)) * Util.M2U,
				Face = n % 3 == 0 ? -60f + n * 9f : n % 3 == 2 ? 60f - n * 7f : n < 8 ? 175f + n * 4f : n * 5f - 40f,
				Born = s.Clock,
				Pose = n < 4 ? "kneel" : n % 3 == 1 ? "ready" : n % 2 == 0 ? "aim" : "ready",
				M = People.New(s.Uniform, "walk1", j.Target, j.Target.transform)
			};
			if (p.M == null)
			{
				return;
			}
			s.Deck.Add(p);
		}
		for (int i = 0; i < s.Deck.Count; i++)
		{
			Post p = s.Deck[i];
			// the last go below as the ship is searched
			p.M.Show(i < men && (j.Fight == null || i < 4 || s.Clock % 400f < 60f + 15f * i));
			float way = (p.To - p.From).magnitude * Util.U2M, done = Mathf.Clamp01((s.Clock - p.Born) * 1.9f / Mathf.Max(0.5f, way));
			p.M.T.localPosition = Vector3.Lerp(p.From, p.To, done);
			if (done < 1f)
			{
				Vector3 d = p.To - p.From;
				p.M.Pose(Mathf.Repeat((s.Clock - p.Born) * 1.7f, 1f) < 0.5f ? "walk1" : "walk2");
				p.M.T.localRotation = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
			}
			else
			{
				p.M.Pose(p.Pose);
				p.M.T.localRotation = Quaternion.Euler(0f, p.Face + 12f * Mathf.Sin(s.Clock * 0.21f + i * 1.7f), 0f);
			}
		}
	}

	private static GameObject Shape(PrimitiveType type, UnityEngine.Transform parent)
	{
		GameObject g = GameObject.CreatePrimitive(type);
		g.name = "BP_team";
		Collider c = g.GetComponent<Collider>();
		if (c != null)
		{
			c.enabled = false;
			UnityEngine.Object.Destroy(c);
		}
		if (_dark != null)
		{
			g.GetComponent<UnityEngine.Renderer>().sharedMaterial = _dark;
		}
		if (parent != null)
		{
			g.transform.SetParent(parent, worldPositionStays: false);
		}
		return g;
	}

	/// <summary>A boarding ladder hooked over the rail: two wires and rungs every 0.3 m.</summary>
	private static GameObject Ladder(TeamJob j, float sideX)
	{
		GameObject l = new GameObject("BP_ladder");
		l.transform.SetParent(j.Target.transform, worldPositionStays: false);
		l.transform.localPosition = new Vector3(j.BoatSide * (sideX + 0.05f), 0f, j.Deck.LadderZ) * Util.M2U;
		l.transform.localScale = Vector3.one * Util.M2U;
		float top = j.Deck.Freeboard + 0.9f;
		foreach (float z in new[] { -0.2f, 0.2f })
		{
			GameObject w = Shape(PrimitiveType.Cylinder, l.transform);
			w.transform.localPosition = new Vector3(0f, (top + 0.2f) * 0.5f, z);
			w.transform.localScale = new Vector3(0.035f, (top - 0.2f) * 0.5f, 0.035f);
		}
		for (float y = 0.4f; y < top; y += 0.3f)
		{
			GameObject r = Shape(PrimitiveType.Cylinder, l.transform);
			r.transform.localPosition = new Vector3(0f, y, 0f);
			r.transform.localEulerAngles = new Vector3(90f, 0f, 0f);
			r.transform.localScale = new Vector3(0.03f, 0.2f, 0.03f);
		}
		l.SetActive(false);
		return l;
	}
}
