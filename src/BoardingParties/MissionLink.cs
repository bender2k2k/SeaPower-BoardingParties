using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>What the mission file can say to the mod, and what the mod tells the mission: the [CampaignVariables] of the mission.
/// BoardingAI=True                      the AI may board the player's merchant ships
/// Boarding_&lt;unit>=Compliant|Obstructs|Resists   how the people of that merchant ship behave (unit = her section, e.g. NeutralVessel3)
/// Captured_&lt;unit>=False                set to True when that ship is taken</summary>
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

	public static void Captured(ObjectBase ship)
	{
		MissionManager.CampaignVariable v = Var("Captured_" + ship._sectionName);
		if (v != null)
		{
			v._boolValue = true;
			v._floatValue = 1f;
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
