using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>What the mission file can say to the mod, and what the mod tells the mission: the [CampaignVariables] of the mission.
/// BoardingAI=True                      the AI may board the player's merchant ships
/// Boarding_&lt;unit>=Compliant|Obstructs|Resists   how the people of that merchant ship behave (unit = her section, e.g. NeutralVessel3)
/// Boarding_&lt;unit>=Pirates | Pirates 6     she carries pirates (8, or that many), whatever she is
/// Captured_&lt;unit>=False                True while strangers hold that ship, False again when she is freed
/// Boarding_Haven=40 -12 | &lt;unit>       where the AI takes its prizes (Haven_&lt;unit> for one ship); InHaven_&lt;unit>=False turns True on arrival
/// Captures_&lt;unit>=0                    how many times she has changed hands
/// Holder_&lt;unit>=Neutral                the side that holds her now (Taskforce1, Taskforce2, Neutral)</summary>
internal static class MissionLink
{
	private static readonly Dictionary<ObjectBase, Mood> Moods = new Dictionary<ObjectBase, Mood>();

	private static readonly System.Random Rnd = new System.Random();

	public static void Reset()
	{
		Moods.Clear();
	}

	private static MissionManager.CampaignVariable Var(string name)
	{
		try
		{
			if (Singleton<MissionManager>.InstanceExists() && Singleton<MissionManager>.Instance._campaignVariables.TryGetValue(name, out var v))
			{
				return v;
			}
		}
		catch
		{
		}
		return null;
	}

	public static bool AiMayBoard
	{
		get
		{
			MissionManager.CampaignVariable v = Var("BoardingAI");
			return v != null && (v._boolValue || v._floatValue > 0f);
		}
	}

	public static string Text(string name)
	{
		return Var(name)?._stringValue;
	}

	public static void Set(string name, bool value)
	{
		MissionManager.CampaignVariable v = Var(name);
		if (v != null)
		{
			v._boolValue = value;
			v._floatValue = value ? 1f : 0f;
		}
	}

	/// <summary>She has changed hands: taken by strangers, or freed.</summary>
	public static void Captured(ObjectBase ship, bool held = true)
	{
		MissionManager.CampaignVariable v = Var("Captured_" + ship._sectionName);
		if (v != null)
		{
			v._boolValue = held;
			v._floatValue = held ? 1f : 0f;
		}
		v = Var("Captures_" + ship._sectionName);
		if (v != null)
		{
			v._floatValue += 1f;
		}
		v = Var("Holder_" + ship._sectionName);
		if (v != null)
		{
			v._stringValue = ship._taskforce?._nameInMissionFile ?? "";
		}
		Plugin.Log($"Mission variables of [{ship._sectionName}]: Captured {Var("Captured_" + ship._sectionName)?._boolValue}, Captures {Var("Captures_" + ship._sectionName)?._floatValue}, Holder {Var("Holder_" + ship._sectionName)?._stringValue}");
	}

	private static int PirateCount(string value)
	{
		string s = (value ?? "").Trim();
		if (!s.StartsWith("Pirates", StringComparison.OrdinalIgnoreCase))
		{
			return 0;
		}
		return int.TryParse(s.Substring(7).Trim(' ', ',', ':'), out int n) && n > 0 ? Math.Max(4, Math.Min(16, n)) : 8;
	}

	/// <summary>Pirates this ship sails with, by the mission's word; 0 for everybody else.</summary>
	public static int Pirates(ObjectBase ship)
	{
		return ship == null || string.IsNullOrEmpty(ship._sectionName) ? 0 : PirateCount(Var("Boarding_" + ship._sectionName)?._stringValue);
	}

	public static bool AnyPirates
	{
		get
		{
			try
			{
				foreach (KeyValuePair<string, MissionManager.CampaignVariable> e in Singleton<MissionManager>.Instance._campaignVariables)
				{
					if (e.Key.StartsWith("Boarding_") && PirateCount(e.Value._stringValue) > 0)
					{
						return true;
					}
				}
			}
			catch
			{
			}
			return false;
		}
	}

	/// <summary>How the people of a merchant ship take it: decided once for each ship.</summary>
	public static Mood MoodOf(ObjectBase ship)
	{
		if (Moods.TryGetValue(ship, out var mood))
		{
			return mood;
		}
		string how = "drawn";
		MissionManager.CampaignVariable v = Var("Boarding_" + ship._sectionName);
		if (v != null && !string.IsNullOrWhiteSpace(v._stringValue) && Enum.TryParse(v._stringValue.Trim(), true, out Mood given) && given <= Mood.Resists)
		{
			mood = given;
			how = "from the mission";
		}
		else if (Pirates(ship) > 0)
		{
			mood = Mood.Resists;
			how = "pirates";
		}
		else
		{
			// most merchant crews are unarmed and give way; a friendly warship in sight makes them hold out, damage makes them give in
			double obstructs = 0.25, resists = 0.05;
			if (Escorted(ship, 5f))
			{
				obstructs = 0.55;
			}
			if (Util.Integrity(ship) >= 0f && Util.Integrity(ship) < 95f)
			{
				obstructs *= 0.4;
				resists *= 0.4;
			}
			double x = Rnd.NextDouble();
			mood = x < resists ? Mood.Resists : (x < resists + obstructs ? Mood.Obstructs : Mood.Compliant);
		}
		Moods[ship] = mood;
		Plugin.Log($"Attitude of {Util.Name(ship)} [{ship._sectionName}]: {mood} ({how})");
		return mood;
	}

	/// <summary>A warship of that side within so many miles of the ship.</summary>
	public static bool Guarded(ObjectBase ship, Taskforce by, float nm)
	{
		foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
		{
			if (o != null && o != ship && o._taskforce == by && o is Vessel && Util.Alive(o) && !Util.Unarmed(o) && !Util.IsProp(o) && Util.DistanceM(o, ship) < nm * 1852f)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>A warship of her own side within that many miles.</summary>
	public static bool Escorted(ObjectBase ship, float nm)
	{
		try
		{
			foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
			{
				if (o != null && o != ship && o._taskforce == ship._taskforce && o is Vessel && Util.Alive(o) && !o._obp._isCivilian && !Util.IsProp(o) && Util.DistanceM(o, ship) < nm * 1852f)
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}
}
