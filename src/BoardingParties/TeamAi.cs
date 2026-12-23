using System;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>The AI boards the player's merchant ships, only in a mission that asks for it (BoardingAI=True in [CampaignVariables]).</summary>
internal static class TeamAi
{
	private const float HeloNm = 20f, ShipNm = 6f, EscortNm = 4f;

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
		if (!MissionLink.AiMayBoard)
		{
			return;
		}
		if (!_said)
		{
			_said = true;
			Plugin.Log("BoardingAI is on: the AI may board merchant ships of the player");
		}
		Taskforce red = Globals._enemyTaskforce, blue = Globals._playerTaskforce;
		if (red == null || blue == null)
		{
			return;
		}
		foreach (TeamJob j in Teams.All)
		{
			if (j.Side == red && j.Phase != TeamPhase.Done)
			{
				return;
			}
		}
		var units = Singleton<ObjectsManager>.Instance._listOfAllUnits;
		ObjectBase who = null, prey = null;
		float best = float.MaxValue;
		foreach (ObjectBase t in units)
		{
			if (t == null || !(t is Vessel) || t._taskforce != blue || !Util.Alive(t) || Util.IsProp(t) || !Util.Unarmed(t) || t.GetMapVehicle(red) == null)
			{
				continue;
			}
			if (MissionLink.Escorted(t, EscortNm))
			{
				continue;
			}
			foreach (ObjectBase c in units)
			{
				if (c == null || c._taskforce != red || !Util.Alive(c))
				{
					continue;
				}
				bool air = c is Helicopter;
				if (!air && !(c is Vessel) || c is Helicopter h && (!h._isInFlight || !h.HasControl || h.CurrentOrder.Value.OrderType == Order.Type.ReturnToBase))
				{
					continue;
				}
				float d = Util.DistanceM(c, t) / 1852f;
				if (d > (air ? HeloNm : ShipNm) || d >= best || c._currentEngageTasks != null && c._currentEngageTasks.Count > 0 || Teams.Aboard(c) <= 0 || Teams.Refuse(c, t, final: true) != null)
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
