using System;
using System.Collections.Generic;
using System.Globalization;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>
/// Where the AI takes its prizes, by the mission's word (Boarding_Haven, or Haven_&lt;unit> for one ship): a place in miles from the centre
/// of the map, or a unit. The prize crew needs two minutes to get her under way; the mission learns of her arrival (InHaven_&lt;unit>).
/// </summary>
internal static class Haven
{
	private const double GetUnderWay = 120.0;

	private const float ThereNm = 1f;

	private sealed class Run
	{
		public ObjectBase Ship;

		public Taskforce Side;

		public double At;

		public bool Off;
	}

	private static readonly List<Run> Runs = new List<Run>();

	private static float _clock;

	public static void Reset()
	{
		Runs.Clear();
		_clock = 0f;
	}

	/// <summary>A ship has changed hands.</summary>
	public static void Taken(ObjectBase ship, bool freed)
	{
		Runs.RemoveAll(r => r.Ship == ship);
		MissionLink.Set("InHaven_" + ship._sectionName, false);
		if (freed || ship._taskforce != Globals._enemyTaskforce || !Place(ship, out _, out _))
		{
			return;
		}
		Runs.Add(new Run { Ship = ship, Side = ship._taskforce, At = GameTime.missionElapsedTime + GetUnderWay });
	}

	/// <summary>false when the mission gives no haven, or the unit that marks it is lost.</summary>
	private static bool Place(ObjectBase ship, out GeoPosition at, out ObjectBase unit)
	{
		at = default;
		unit = null;
		string s = MissionLink.Text("Haven_" + ship._sectionName) ?? MissionLink.Text("Boarding_Haven");
		if (string.IsNullOrWhiteSpace(s))
		{
			return false;
		}
		string[] p = s.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (p.Length == 2 && float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
		{
			at = Utils.StationPosition(Singleton<SceneCreator>.Instance.GeoCenterPosition, x, z, 0f);
			return true;
		}
		if (Singleton<SceneCreator>.Instance.ObjectsByPvKey.TryGetValue(s.Trim(), out unit) && unit != null && unit != ship && !unit.IsDestroyed)
		{
			at = unit._geoPosition;
			return true;
		}
		Plugin.Log($"Haven \"{s}\": neither a place (miles east and north, \"40 -12\") nor a unit of the mission");
		return false;
	}

	public static void Tick(float dt)
	{
		_clock += dt;
		if (_clock < 5f || Runs.Count == 0)
		{
			return;
		}
		_clock = 0f;
		for (int i = Runs.Count - 1; i >= 0; i--)
		{
			Run r = Runs[i];
			if (!Util.Alive(r.Ship) || r.Ship._taskforce != r.Side)
			{
				Runs.RemoveAt(i);
				continue;
			}
			if (GameTime.missionElapsedTime < r.At || !Place(r.Ship, out GeoPosition at, out ObjectBase unit))
			{
				continue;
			}
			Vector3 there = Utils.longLatToLocalV3(at, Globals._currentCenterTile), d = there - r.Ship.transform.position;
			d.y = 0f;
			if (d.magnitude * Util.U2M < ThereNm * 1852f)
			{
				Runs.RemoveAt(i);
				Order(r.Ship, null, 0);
				MissionLink.Set("InHaven_" + r.Ship._sectionName, true);
				Util.Alert(r.Ship, Util.Name(r.Ship) + " has reached the haven of her captors.");
				Plugin.Log($"Haven: {Util.Name(r.Ship)} has arrived");
				continue;
			}
			// the course is given again now and then: a unit may move, and the prize may have been turned aside
			if (!r.Off || unit != null)
			{
				if (!r.Off)
				{
					Util.Alert(r.Ship, Util.Name(r.Ship) + " gets under way with her captors.");
					Plugin.Log($"Haven: {Util.Name(r.Ship)} under way, {d.magnitude * Util.U2M / 1852f:0.0} nm to go");
				}
				r.Off = true;
				r.At = GameTime.missionElapsedTime + 60.0;
				Order(r.Ship, at, 4);
			}
		}
	}

	private static void Order(ObjectBase ship, GeoPosition? to, int telegraph)
	{
		try
		{
			ship.RemoveWaypoints();
			if (to != null)
			{
				ship.SetWaypointTask(new WaypointData { _heightState = WaypointData.WaypointHeightState.Current, _allowFormationManeuver = false, _geoposition = to.Value });
			}
			ship.setTelegraph(telegraph);
		}
		catch (Exception ex)
		{
			Plugin.Log("Haven: " + ex.Message);
		}
	}
}
