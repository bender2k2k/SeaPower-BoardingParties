using System;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>A ship taken by a modern team: she changes side, nation and flag, stops, and keeps the team aboard as a prize crew.</summary>
internal static class Prize
{
	/// <summary>true when she was not taken but freed: back to her own side and flag, with her own crew.</summary>
	public static bool Take(ObjectBase ship, Taskforce by, string nation, int men, string partyName, float worth = 1f)
	{
		Taskforce from = ship._taskforce;
		Party party = Parties.Of(ship);
		if (party.HomeSide == null)
		{
			party.HomeSide = from;
			party.FirstTaker = by;
			try
			{
				party.HomeNation = ship.getNation();
			}
			catch
			{
			}
		}
		bool freed = party.Prize && Frees(party, by);
		Taskforce to = freed ? party.HomeSide : by;
		if (freed)
		{
			nation = party.HomeNation;
		}
		Colours.Remember(ship);
		try
		{
			ship.CeaseFire(report: false, clearOrder: true, formationCheck: false, stopJamming: true, airFormationCheck: false);
		}
		catch
		{
		}
		try
		{
			ship.TransferToTaskforce(to, clearWaypoints: true, detachFromFormation: true);
		}
		catch (Exception ex)
		{
			Plugin.Log("Transfer failed: " + ex.Message);
		}
		try
		{
			ship.SetWeaponStatus(ObjectBase.WeaponStatus.Hold);
		}
		catch
		{
		}
		try
		{
			ship.setTelegraph(freed ? 2 : 0);
		}
		catch
		{
		}
		party.Declared = !freed;
		party.Name = freed ? "Marines" : partyName;
		party.Initial = party.Men = freed ? 0 : Math.Max(0, men);
		party.Crew = -1;
		party.Prize = !freed;
		party.Worth = worth;
		party.LastIntegrity = Mathf.Max(0f, Util.Integrity(ship));
		try
		{
			if (!string.IsNullOrEmpty(nation))
			{
				ship.setNation(nation);
			}
		}
		catch
		{
		}
		if (freed)
		{
			Colours.Restore(ship);
			party.HomeSide = party.FirstTaker = null;
		}
		else
		{
			Colours.HoistNation(ship, nation);
		}
		MissionLink.Captured(ship, !freed);
		Haven.Taken(ship, freed);
		Plugin.Log($"{(freed ? "FREED" : "CAPTURED")}: {Util.Name(ship)} by a team of {men}; from {from?._nameInMissionFile} to {to?._nameInMissionFile}, flag {nation}");
		return freed;
	}

	/// <summary>Her own side frees her. The player frees a neutral ship too, unless he was the first to seize her; whoever else takes a prize keeps it.</summary>
	private static bool Frees(Party p, Taskforce by)
	{
		return p.HomeSide == by || by == Globals._playerTaskforce && p.HomeSide != Globals._enemyTaskforce && p.FirstTaker != by;
	}
}
