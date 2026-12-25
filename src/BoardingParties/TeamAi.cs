using System;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>The AI boards the player's merchant ships, only in a mission that asks for it: BoardingAI=True in [CampaignVariables], or a ship with pirates (Boarding_&lt;unit>=Pirates).</summary>
internal static class TeamAi
{
	private const float HeloNm = 20f, ShipNm = 6f, PirateNm = 12f, EscortNm = 4f;

	private static float _clock;

	private static bool _said;

	public static void Reset()
	{
		_clock = 0f;
		_said = false;
	}

	public static void Tick(float dt)
	{
		_clock += dt;
		if (_clock < 20f)
		{
			return;
		}
		_clock = 0f;
		bool all = MissionLink.AiMayBoard, pirates = MissionLink.AnyPirates;
		if (!all && !pirates)
		{
			return;
		}
		if (!_said)
		{
			_said = true;
			Plugin.Log("The AI may board: " + (all ? "merchant ships of the player" : "") + (all && pirates ? "; " : "") + (pirates ? "pirates, any merchant ship" : ""));
		}
		Taskforce red = Globals._enemyTaskforce, blue = Globals._playerTaskforce;
		if (red == null || blue == null)
		{
			return;
		}
		int busy = 0;
		foreach (TeamJob j in Teams.All)
		{
			if (j.Side == red && j.Phase != TeamPhase.Done && ++busy >= (pirates ? 3 : 1))
			{
				return;
			}
		}
		var units = Singleton<ObjectsManager>.Instance._listOfAllUnits;
		ObjectBase who = null, prey = null;
		float best = float.MaxValue;
		foreach (ObjectBase c in units)
		{
			if (c == null || c._taskforce != red || !Util.Alive(c))
			{
				continue;
			}
			bool air = c is Helicopter, pirate = !air && MissionLink.Pirates(c) > 0;
			if (!all && !pirate || !air && !(c is Vessel) || c is Helicopter h && (!h._isInFlight || !h.HasControl || h.CurrentOrder.Value.OrderType == Order.Type.ReturnToBase))
			{
				continue;
			}
			if (Teams.Of(c) != null || Teams.Aboard(c) <= 0 || !pirate && c._currentEngageTasks != null && c._currentEngageTasks.Count > 0)
			{
				continue;
			}
			float reach = air ? HeloNm : pirate ? PirateNm : ShipNm;
			foreach (ObjectBase t in units)
			{
				// pirates take the merchant ships of anybody; the others only the player's
				if (t == null || !(t is Vessel) || t._taskforce == red || t._taskforce != blue && !pirate || !Util.Alive(t) || Util.IsProp(t) || !Util.Unarmed(t)
					|| pirate && Util.Kind(t) == ShipKind.SmallCivilian || t.GetMapVehicle(red) == null)
				{
					continue;
				}
				float d = Util.DistanceM(c, t) / 1852f;
				if (d > reach || d >= best || MissionLink.Guarded(t, blue, EscortNm) || Teams.Refuse(c, t, final: true) != null)
				{
					continue;
				}
				best = d;
				who = c;
				prey = t;
			}
		}
		if (who == null)
		{
			return;
		}
		string no = Teams.Start(who, prey);
		Plugin.Log($"AI boarding: {Util.Name(who)} -> {Util.Name(prey)} at {best:0.0} nm: {no ?? "ordered"}");
	}
}
