using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using AnchorChain;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using MapControl;
using Noesis;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;
using UniRx;
using UnityEngine;
using Vector4 = UnityEngine.Vector4;

namespace BoardingParties;

/// <summary>
/// The fight on the enemy's deck, for galleys and ships of 1800: boarders and defenders face each other in pairs, cut, parry and fall,
/// while muskets fire from the tops. The figures stand where the ship's own crew figures stand, so their feet are on her planks.
/// </summary>
internal static class Visuals
{
	private sealed class Fighter
	{
		public People.Man M;

		public Vector3 From, Home;

		public float Face, Phase, Born;

		public bool Attacker, Down, Shoots;
	}

	private sealed class Show
	{
		public BoardJob J;

		public readonly List<Fighter> A = new List<Fighter>(), D = new List<Fighter>();

		public float Clock, Shot;

		public int StartA, StartD;

		public Vector3[] TopsB, TopsT;
	}

	private static readonly Dictionary<BoardJob, Show> Shows = new Dictionary<BoardJob, Show>();

	private static readonly System.Random R = new System.Random();

	private static SeaPower.Effect _flash;

	private static IniHandler _ini;

	public static void Reset()
	{
		foreach (Show s in Shows.Values)
		{
			Clear(s);
		}
		Shows.Clear();
	}

	public static void Start(BoardJob j)
	{
		try
		{
			if (Shows.ContainsKey(j))
			{
				return;
			}
			Parties.DefenceWeight(j.Target, out int def, out _);
			Show s = new Show { J = j, StartA = Math.Max(1, j.Attackers), StartD = -1, TopsB = SailLink.Tops(j.Boarder), TopsT = SailLink.Tops(j.Target) };
			UnityEngine.Transform t = j.Target.transform;
			Vector2 size = Util.SizeM(j.Target);
			float side = Vector3.Dot(t.right, j.Boarder.transform.position - t.position) >= 0f ? 1f : -1f;
			List<Vector3> spots = Spots(j.Target, size, out string how);
			// nearest to the rail they came over first, with some disorder
			spots.Sort((p, q) => (-side * p.x + (Mathf.Abs(p.z) * 0.12f)).CompareTo(-side * q.x + Mathf.Abs(q.z) * 0.12f));
			string ua = People.Old(j.Boarder), ud = People.Old(j.Target);
			int na = Mathf.Clamp(j.Attackers / 9, Math.Min(j.Attackers, 4), 26), nd = Mathf.Min(Mathf.Clamp(def / 12, Math.Min(def, 3), 22), na + 4);
			for (int i = 0; i < Math.Max(na, nd); i++)
			{
				Vector3 p = spots[i % spots.Count] + (i >= spots.Count ? new Vector3((float)R.NextDouble() - 0.5f, 0f, 1.3f) : Vector3.zero);
				float yaw = (float)R.NextDouble() * 70f - 35f + (side > 0f ? -90f : 90f);
				Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
				if (i < na)
				{
					s.A.Add(New(ua, j, p - d * 0.55f, new Vector3(side * size.y * 0.46f, p.y + 0.6f, p.z), yaw, true, i));
				}
				if (i < nd)
				{
					s.D.Add(New(ud, j, p + d * 0.55f, p + d * 0.9f, yaw + 180f, false, i));
				}
			}
			s.A.RemoveAll(f => f == null);
			s.D.RemoveAll(f => f == null);
			_ini = j.Target._obp?.Simple?._ini ?? j.Boarder._obp?.Simple?._ini;
			Shows[j] = s;
			Plugin.Log($"Boarding seen: {s.A.Count} boarders ({ua}) and {s.D.Count} defenders ({ud}) on {Util.Name(j.Target)}, {spots.Count} places ({how})");
		}
		catch (Exception ex)
		{
			Plugin.Log("Visuals start: " + ex);
		}
	}

	private static Fighter New(string uniform, BoardJob j, Vector3 home, Vector3 from, float yaw, bool attacker, int i)
	{
		People.Man m = People.New(uniform, "guard", j.Target, j.Target.transform);
		if (m == null)
		{
			return null;
		}
		return new Fighter { M = m, Home = home, From = from, Face = yaw, Phase = (float)R.NextDouble() * 10f, Born = attacker ? i * 0.22f : 0f, Attacker = attacker, Shoots = uniform != "hop" && i % 5 == 4 };
	}

	/// <summary>Places where a man can stand (m, ship's axes), read from the figures of her crew; else a strip along her deck.</summary>
	private static List<Vector3> Spots(ObjectBase ship, Vector2 size, out string how)
	{
		List<Vector3> r = new List<Vector3>();
		UnityEngine.Transform root = ship.transform;
		float deck = float.NaN;
		foreach (MeshFilter f in ship.GetComponentsInChildren<MeshFilter>(includeInactive: true))
		{
			string n = f.name.ToLowerInvariant();
			if (!n.Contains("crew") || n.Contains("sail") || n.Contains("yards") || f.sharedMesh == null)
			{
				continue;
			}
			if (n.Contains("hoplite") || n.Contains("archer"))
			{
				Vector3 c = f.sharedMesh.bounds.center;
				c.y = f.sharedMesh.bounds.min.y;
				deck = root.InverseTransformPoint(f.transform.TransformPoint(c)).y * Util.U2M;
			}
			if (!n.Contains("watch") || !f.sharedMesh.isReadable)
			{
				continue;
			}
			// one figure per square metre: a column of points at least 1.2 m tall
			Dictionary<long, Vector4> cells = new Dictionary<long, Vector4>();
			foreach (Vector3 v in f.sharedMesh.vertices)
			{
				Vector3 p = root.InverseTransformPoint(f.transform.TransformPoint(v)) * Util.U2M;
				long k = (long)Mathf.FloorToInt(p.x + 500f) * 100000L + Mathf.FloorToInt(p.z + 500f);
				cells[k] = cells.TryGetValue(k, out Vector4 c) ? new Vector4(p.x, Mathf.Min(c.y, p.y), p.z, Mathf.Max(c.w, p.y)) : new Vector4(p.x, p.y, p.z, p.y);
			}
			foreach (Vector4 c in cells.Values)
			{
				if (c.w - c.y > 1.2f)
				{
					r.Add(new Vector3(c.x, c.y, c.z));
				}
			}
		}
		if (r.Count >= 8)
		{
			how = "her crew";
			return r;
		}
		r.Clear();
		how = "deck line";
		if (float.IsNaN(deck))
		{
			deck = 4f;
			try
			{
				IniHandler ini = Utils.openIniFile("/" + (string.IsNullOrEmpty(ship._obp._objectIniFolder) ? "vessels" : ship._obp._objectIniFolder), "/" + ship._obp._objectIniName + ".ini", logErrors: false);
				deck = ini.readValue("Sail", "DeckHeight", 4f, performLogging: false);
			}
			catch
			{
			}
		}
		bool small = size.x < 45f;
		for (float z = -0.28f * size.x; z < 0.26f * size.x; z += 1.7f)
		{
			for (int k = small ? 0 : -1; k <= (small ? 0 : 1); k++)
			{
				r.Add(new Vector3(k * size.y * 0.2f + (float)(R.NextDouble() - 0.5) * 0.5f, deck, z + k * 0.6f));
			}
		}
		return r;
	}

	public static void Stop(BoardJob j)
	{
		if (Shows.TryGetValue(j, out Show s))
		{
			Clear(s);
			Shows.Remove(j);
		}
	}

	private static void Clear(Show s)
	{
		foreach (Fighter f in s.A)
		{
			f.M.Kill();
		}
		foreach (Fighter f in s.D)
		{
			f.M.Kill();
		}
		s.A.Clear();
		s.D.Clear();
	}

	public static void Tick(float dt)
	{
		if (Shows.Count == 0 || dt <= 0f)
		{
			return;
		}
		foreach (Show s in Shows.Values)
		{
			try
			{
				if (s.J.Phase != Phase.Fighting)
				{
					continue;
				}
				s.Clock += dt;
				int def = s.J.Defenders;
				if (s.StartD < 0)
				{
					s.StartD = Math.Max(1, def);
				}
				Act(s, s.A, Mathf.Clamp01((float)s.J.Attackers / s.StartA));
				Act(s, s.D, Mathf.Clamp01((float)def / s.StartD));
				Musketry(s, dt);
			}
			catch
			{
			}
		}
	}

	private static void Act(Show s, List<Fighter> men, float left)
	{
		int up = Mathf.CeilToInt(men.Count * left);
		for (int i = 0; i < men.Count; i++)
		{
			Fighter f = men[i];
			if (!f.Down && i >= up)
			{
				f.Down = true;
				f.M.Pose("fallen");
				f.M.T.localRotation = Quaternion.Euler(0f, f.Face + (float)R.NextDouble() * 90f - 45f, 0f);
			}
			if (f.Down)
			{
				continue;
			}
			float age = s.Clock - f.Born;
			f.M.Show(age >= 0f);
			float way = (f.Home - f.From).magnitude, done = Mathf.Clamp01(age * 2.6f / Mathf.Max(0.5f, way));
			Vector3 at = Vector3.Lerp(f.From, f.Home, done);
			float face = f.Face;
			if (done < 1f)
			{
				// over the rail, then down on her deck
				at.y = Mathf.Lerp(f.From.y, f.Home.y, Mathf.Clamp01(done * 3f));
				f.M.Pose(Mathf.Repeat(age * 2.2f + f.Phase, 1f) < 0.5f ? "rush1" : "rush2");
				Vector3 d = f.Home - f.From;
				if (f.Attacker)
				{
					face = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
				}
			}
			else
			{
				float beat = Mathf.Repeat(s.Clock * 0.55f + f.Phase, 1.6f);
				bool blow = beat < 0.42f, raise = beat >= 1.25f;
				f.M.Pose(f.Shoots && beat > 0.5f ? "pistol" : blow ? "strike" : raise ? "rush1" : "guard");
				Vector3 fwd = Quaternion.Euler(0f, f.Face, 0f) * Vector3.forward;
				at += fwd * (blow ? 0.22f : 0.12f * Mathf.Sin(s.Clock * 1.3f + f.Phase)) + Quaternion.Euler(0f, 90f, 0f) * fwd * (0.15f * Mathf.Sin(s.Clock * 0.8f + f.Phase * 2f));
				face += 8f * Mathf.Sin(s.Clock * 1.1f + f.Phase);
			}
			f.M.T.localPosition = at * Util.M2U;
			f.M.T.localRotation = Quaternion.Euler(0f, face, 0f);
		}
	}

	private static void Musketry(Show s, float dt)
	{
		s.Shot -= dt;
		if (s.Shot > 0f || People.Old(s.J.Boarder) == "hop")
		{
			return;
		}
		s.Shot = 0.25f + (float)R.NextDouble() * 0.9f;
		double p = R.NextDouble();
		if (p < 0.35 && s.TopsB.Length != 0)
		{
			Flash(s.J.Boarder.transform.TransformPoint(s.TopsB[R.Next(s.TopsB.Length)] * Util.M2U));
		}
		else if (p < 0.55 && s.TopsT.Length != 0)
		{
			Flash(s.J.Target.transform.TransformPoint(s.TopsT[R.Next(s.TopsT.Length)] * Util.M2U));
		}
		else
		{
			List<Fighter> men = p < 0.8 ? s.A : s.D;
			Fighter f = men.Count > 0 ? men[R.Next(men.Count)] : null;
			if (f != null && !f.Down && f.Shoots && f.M.T != null)
			{
				Flash(f.M.T.position + f.M.T.forward * (0.95f * Util.M2U) + Vector3.up * (1.44f * Util.M2U));
			}
		}
	}

	private static void Flash(Vector3 pos)
	{
		try
		{
			if (_flash == null)
			{
				if (_ini == null)
				{
					return;
				}
				_flash = new SeaPower.Effect(_ini, "Particles", "BP_MusketFlash");
				string[] array = new string[2] { "effects/weapons/emitters/wp_gshg-762_burst", "effects/explosions/emitters/shell_hit_ground_small" };
				foreach (string text in array)
				{
					_flash._singleEffect = Singleton<ResourceLoader>.Instance.getGameObjectResource(text, suppressError: true);
					if (_flash._singleEffect != null)
					{
						Plugin.Log("Musket flash: " + text);
						break;
					}
				}
				_flash._isAvailable = _flash._singleEffect != null;
			}
			if (_flash._isAvailable)
			{
				Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(_flash, pos, triggerCameraShake: true, 0.35f));
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Flash: " + ex.Message);
			if (_ini != null)
			{
				_flash = new SeaPower.Effect(_ini, "Particles", "BP_none_");
				_flash._isAvailable = false;
			}
		}
	}
}
