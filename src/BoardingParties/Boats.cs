using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>
/// The boat of a boarding team is a unit of the game (vessels/bp_rib.ini): it is on the map, sensors see it, guns open fire on it and
/// it can be sunk, with the men who are still in it. The mod steers it: position and heading come from the <see cref="Mover"/>, height
/// and tilt from the sea under it.
/// </summary>
internal static class Boats
{
	public const string Unit = "bp_rib";

	internal sealed class Boat
	{
		public Vessel V;

		/// <summary>the ship its position is reckoned from: the target, then her own ship on the way home</summary>
		public ObjectBase To, Mother;

		public Mover M;

		public bool Home;

		public int Men;

		public string Uniform;

		public readonly List<People.Man> Crew = new List<People.Man>();

		public float Y, Pitch, Roll, Clock, Fend, Fend2, Late;

		public bool Placed, Lost;

		/// <summary>no rubber boat but a small ship of the game, steered by the mod only while she goes alongside and draws off</summary>
		public bool Own;

		/// <summary>half length and half beam where the sea is asked, height of the hull over it (game units)</summary>
		public float Long = 3.4f, Broad = 1.2f, Base;

		public bool Alive => V != null && Util.Alive(V);
	}

	private static readonly Dictionary<ObjectBase, Boat> All = new Dictionary<ObjectBase, Boat>();

	private static float _scan;

	public static void Reset()
	{
		foreach (Boat b in All.Values)
		{
			b.Crew.Clear();
		}
		All.Clear();
		_scan = 0f;
	}

	public static bool Is(ObjectBase o)
	{
		try
		{
			return o is Vessel && o._obp != null && o._obp._objectIniName == Unit;
		}
		catch
		{
			return false;
		}
	}

	public static Boat Launch(ObjectBase ship, ObjectBase target, Mover m, int men, string nation, string uniform)
	{
		try
		{
			Vector3 at = target.transform.position + new Vector3((float)m.X, 0f, (float)m.Z) * Util.M2U;
			at.y = 0f;
			GeoPosition geo = Utils.worldPositionFromUnityToLongLat(at, Globals._currentCenterTile);
			Vessel v = Singleton<ObjectsManager>.Instance.createShip("Default", "Default", Unit, Singleton<ObjectsManager>.Instance._listOfAllObjects.Count + 1,
				Singleton<SceneCreator>.Instance.GeoCenterPosition, geo, 0, new Vector3(0f, (float)m.Heading, 0f), ship._taskforce, "", loadAsync: true, nation ?? "");
			if (v == null)
			{
				Plugin.Log("Boat: the unit could not be created");
				return null;
			}
			v.transform.position = at;
			v._geoPosition = geo;
			Boat b = new Boat { V = v, To = target, Mother = ship, M = m, Men = men, Uniform = uniform };
			All[v] = b;
			Seat(b);
			Plugin.Log($"Boat of {Util.Name(ship)} in the water, {men} men");
			return b;
		}
		catch (Exception ex)
		{
			Plugin.Log("Boat: " + ex);
			return null;
		}
	}

	public static bool Steered(ObjectBase o)
	{
		return o is Vessel && All.TryGetValue(o, out Boat b) && b.Own;
	}

	/// <summary>A small craft that goes alongside with her own hull.</summary>
	public static Boat Adopt(Vessel v, ObjectBase target, Mover m, int men)
	{
		Vector2 size = Util.SizeM(v);
		Vector3 e = v.transform.eulerAngles, p = v.transform.position;
		Boat b = new Boat { V = v, To = target, Mother = target, M = m, Men = men, Own = true, Long = size.x * 0.4f, Broad = size.y * 0.4f };
		b.Y = p.y;
		b.Pitch = (float)Mover.Wrap(e.x);
		b.Roll = (float)Mover.Wrap(e.z);
		b.Base = Mathf.Clamp(p.y - Level(b, p.x, p.z, e.y, out _, out _), -1f * Util.M2U, 1f * Util.M2U);
		b.Placed = true;
		All[v] = b;
		return b;
	}

	/// <summary>Her men are over: she draws off abeam before the game has her back.</summary>
	private static void LetGo(Boat b)
	{
		b.Home = true;
		b.Late = 0f;
		b.M.MaxSpeed = Math.Min(b.M.MaxSpeed, 12);
	}

	private static bool DrawnOff(Boat b, float dt)
	{
		b.Late += dt;
		Vector3 v = Util.Velocity(b.To) * Util.U2M, right = b.To.transform.right, ahead = b.To.transform.forward;
		float side = right.x * (float)b.M.X + right.z * (float)b.M.Z >= 0f ? 1f : -1f, along = ahead.x * (float)b.M.X + ahead.z * (float)b.M.Z;
		b.M.Step(dt, v.x, v.z, b.To.transform.eulerAngles.y, side * (Util.SizeM(b.To).y * 0.5f + 80f), along, 0, 0);
		return b.M.Dist < 20.0 || b.Late > 60f;
	}

	/// <summary>The game steers her again, with the way she has on.</summary>
	private static void HandBack(Boat b)
	{
		try
		{
			Rigidbody body = b.V.GetComponent<Rigidbody>();
			if (body != null && !body.isKinematic)
			{
				body.velocity = new Vector3((float)b.M.VX, 0f, (float)b.M.VZ) * Util.M2U;
			}
			if (b.V.getTelegraph() < 1)
			{
				b.V.setTelegraph(1);
			}
			Ramming.PartCompany(b.V, b.To);
		}
		catch (Exception ex)
		{
			Plugin.Log("Craft: " + ex.Message);
		}
		Plugin.Log(Util.Name(b.V) + " has drawn off");
	}

	/// <summary>Coxswain and men, two and two along the tubes.</summary>
	private static void Seat(Boat b)
	{
		if (!Plugin.Animate.Value)
		{
			return;
		}
		People.Man cox = People.New(b.Uniform, "cox", b.Mother, b.V.transform);
		if (cox == null)
		{
			return;
		}
		cox.T.localPosition = new Vector3(0f, 0.32f, -1.52f) * Util.M2U;
		b.Crew.Add(cox);
		for (int i = 0; i < Mathf.Min(16, b.Men); i++)
		{
			float side = i % 2 == 0 ? -1f : 1f;
			People.Man p = People.New(b.Uniform, "sit", b.Mother, b.V.transform);
			p.T.localPosition = new Vector3(side * 1.02f, 0.33f, 1.55f - i / 2 * 0.62f) * Util.M2U;
			p.T.localRotation = Quaternion.Euler(0f, -side * (38f + i * 7 % 15), 0f);
			b.Crew.Add(p);
		}
	}

	/// <summary>The men still in the boat; they leave it from the stern forward.</summary>
	public static void Aboard(Boat b, int men)
	{
		for (int i = 1; i < b.Crew.Count; i++)
		{
			b.Crew[i].Show(b.Crew.Count - 1 - i < men);
		}
		b.Men = men;
	}

	public static void SendHome(Boat b, ObjectBase mother)
	{
		if (b == null || !b.Alive)
		{
			return;
		}
		if (b.Own)
		{
			LetGo(b);
			return;
		}
		b.Home = true;
		b.Mother = mother;
		b.Late = 0f;
		if (!Util.Alive(mother))
		{
			return;
		}
		Vector3 d = (b.V.transform.position - mother.transform.position) * Util.U2M;
		b.M = new Mover(d.x, 0, d.z, b.M.VX, b.M.VZ, b.M.Heading) { Boat = true, MaxSpeed = 13, Accel = 2 };
		b.To = mother;
	}

	public static void Tick(float dt)
	{
		List<ObjectBase> gone = null;
		foreach (KeyValuePair<ObjectBase, Boat> e in All)
		{
			Boat b = e.Value;
			if (!b.Alive)
			{
				if (!b.Lost)
				{
					b.Lost = true;
					foreach (People.Man p in b.Crew)
					{
						p.Kill();
					}
					b.Crew.Clear();
				}
				if (b.V == null || b.V.IsDestroyed)
				{
					(gone ??= new List<ObjectBase>()).Add(e.Key);
				}
				continue;
			}
			b.Clock += dt;
			if (b.Own && (!Util.Alive(b.To) || b.Home && DrawnOff(b, dt)))
			{
				(gone ??= new List<ObjectBase>()).Add(e.Key);
				HandBack(b);
				continue;
			}
			if (Util.Alive(b.To))
			{
				Ramming.Fend(b.V, b.To, dt, ref b.Fend);
			}
			if (b.Mother != b.To && Util.Alive(b.Mother))
			{
				Ramming.Fend(b.V, b.Mother, dt, ref b.Fend2);
			}
			if (b.Home && !b.Own && Return(b, dt))
			{
				(gone ??= new List<ObjectBase>()).Add(e.Key);
				b.Crew.Clear();
				try
				{
					b.V.despawnObject(embarked: true);
				}
				catch (Exception ex)
				{
					Plugin.Log("Boat recovery: " + ex.Message);
				}
				continue;
			}
			Place(b, dt);
		}
		if (gone != null)
		{
			foreach (ObjectBase o in gone)
			{
				All.Remove(o);
			}
		}
		_scan += dt;
		if (_scan > 5f)
		{
			_scan = 0f;
			Strays();
		}
	}

	/// <summary>true when she is back alongside and hoisted, or when there is no ship left to go back to.</summary>
	private static bool Return(Boat b, float dt)
	{
		if (!Util.Alive(b.Mother) || b.Mother._taskforce != b.V._taskforce)
		{
			ObjectBase m = Nearest(b.V);
			if (m == null)
			{
				b.Late += dt;
				return b.Late > 600f;
			}
			SendHome(b, m);
		}
		b.Late += dt;
		Vector3 v = Util.Velocity(b.Mother) * Util.U2M;
		Vector3 right = b.Mother.transform.right;
		float side = right.x * (float)b.M.X + right.z * (float)b.M.Z >= 0f ? 1f : -1f;
		b.M.Step(dt, v.x, v.z, b.Mother.transform.eulerAngles.y, side * (Util.SizeM(b.Mother).y * 0.5f + 2.5f), 0, 0, 0);
		return b.M.Dist < 5.0;
	}

	private static ObjectBase Nearest(ObjectBase from)
	{
		ObjectBase best = null;
		float d = 20000f;
		foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
		{
			if (o is Vessel && o != from && o._taskforce == from._taskforce && Util.Alive(o) && !Util.IsProp(o) && Util.Displacement(o) >= 120f && Util.DistanceM(o, from) < d)
			{
				d = Util.DistanceM(o, from);
				best = o;
			}
		}
		return best;
	}

	/// <summary>Boats without an errand (a game loaded while they were away) go back to the nearest ship of theirs.</summary>
	private static void Strays()
	{
		List<Vessel> found = null;
		foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
		{
			if (Is(o) && !All.ContainsKey(o) && Util.Alive(o))
			{
				(found ??= new List<Vessel>()).Add((Vessel)o);
			}
		}
		if (found == null)
		{
			return;
		}
		foreach (Vessel v in found)
		{
			Boat b = new Boat { V = v, M = new Mover(0, 0, 0, 0, 0, v.transform.eulerAngles.y) { Boat = true }, Uniform = People.Team(v.getNation()), Home = true };
			b.To = b.Mother = Nearest(v);
			All[v] = b;
			SendHome(b, b.Mother);
		}
	}

	/// <summary>After the game's own physics step: the boat is where the mod wants it.</summary>
	public static void Fixed(Vessel v)
	{
		if (All.TryGetValue(v, out Boat b) && b.Alive)
		{
			Place(b, 0f);
		}
	}

	private static void Place(Boat b, float dt)
	{
		if (!Util.Alive(b.To))
		{
			return;
		}
		UnityEngine.Transform t = b.V.transform;
		Vector3 p = b.To.transform.position;
		float x = p.x + (float)b.M.X * Util.M2U, z = p.z + (float)b.M.Z * Util.M2U, h = (float)b.M.Heading;
		if (dt > 0f || !b.Placed)
		{
			float level = Level(b, x, z, h, out float pitch, out float roll), y;
			// she planes: a little higher and nose up when she is fast, and she slaps
			float fast = Mathf.Clamp01((float)b.M.Speed / 12f);
			if (b.Own)
			{
				y = level + b.Base;
				pitch -= 2f * fast;
			}
			else
			{
				y = level + (0.02f + 0.16f * fast + 0.05f * fast * Mathf.Sin(b.Clock * 5.3f)) * Util.M2U;
				pitch += -3.5f * fast + 0.8f * fast * Mathf.Sin(b.Clock * 5.3f + 1f);
				roll += 1.2f * Mathf.Sin(b.Clock * 1.7f);
			}
			float k = b.Placed ? 1f - Mathf.Exp(-5f * dt) : 1f;
			b.Y = Mathf.Lerp(b.Y, y, k);
			b.Pitch = Mathf.Lerp(b.Pitch, Mathf.Clamp(pitch, -20f, 20f), k);
			b.Roll = Mathf.Lerp(b.Roll, Mathf.Clamp(roll, -20f, 20f), k);
			b.Placed = true;
		}
		t.position = new Vector3(x, b.Y, z);
		t.eulerAngles = new Vector3(b.Pitch, h, b.Roll);
		b.V._velocityInKnots = (float)b.M.Speed / Util.Kn;
		Rigidbody body = b.V.GetComponent<Rigidbody>();
		if (body != null && !body.isKinematic)
		{
			body.velocity = Vector3.zero;
			body.angularVelocity = Vector3.zero;
		}
	}

	/// <summary>Mean height of the sea under her, and the tilt it gives her.</summary>
	private static float Level(Boat b, float x, float z, float heading, out float pitch, out float roll)
	{
		Quaternion q = Quaternion.Euler(0f, heading, 0f);
		Vector3 f = q * Vector3.forward * (b.Long * Util.M2U), r = q * Vector3.right * (b.Broad * Util.M2U);
		float bow = Sea(x + f.x, z + f.z), stern = Sea(x - f.x, z - f.z), right = Sea(x + r.x, z + r.z), left = Sea(x - r.x, z - r.z);
		pitch = -Mathf.Atan2(bow - stern, 2f * b.Long * Util.M2U) * Mathf.Rad2Deg;
		roll = Mathf.Atan2(right - left, 2f * b.Broad * Util.M2U) * Mathf.Rad2Deg;
		return (bow + stern + right + left) * 0.25f;
	}

	private static bool _looked;

	private static Func<float, float, float> _waves;

	/// <summary>Height of the sea (game units); flat water if the ocean cannot be asked.</summary>
	private static float Sea(float x, float z)
	{
		if (!_looked)
		{
			_looked = true;
			try
			{
				Type ocean = AccessTools.TypeByName("Ceto.Ocean");
				MethodInfo ask = ocean?.GetMethod("QueryWaves", new[] { typeof(float), typeof(float), typeof(bool) });
				MethodInfo get = AccessTools.PropertyGetter(ocean, "Instance");
				if (ask != null && get != null)
				{
					object[] a = new object[3];
					_waves = (u, w) =>
					{
						object o = get.Invoke(null, null);
						if (o == null)
						{
							return 0f;
						}
						a[0] = u;
						a[1] = w;
						a[2] = true;
						return Convert.ToSingle(ask.Invoke(o, a));
					};
				}
			}
			catch
			{
			}
			Plugin.Log("Boat: height of the waves " + (_waves != null ? "found" : "not found, flat water"));
		}
		try
		{
			return _waves != null ? _waves(x, z) : 0f;
		}
		catch
		{
			return 0f;
		}
	}
}
