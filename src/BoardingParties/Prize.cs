using System;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>A ship taken by a modern team: she changes side, nation and flag, stops, and keeps the team aboard as a prize crew.</summary>
internal static class Prize
{
	public static void Take(ObjectBase ship, Taskforce by, string nation, int men, string partyName)
	{
		Taskforce from = ship._taskforce;
		try
		{
			ship.CeaseFire(report: false, clearOrder: true, formationCheck: false, stopJamming: true, airFormationCheck: false);
		}
		catch
		{
		}
		try
		{
			ship.TransferToTaskforce(by, clearWaypoints: true, detachFromFormation: true);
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
			ship.setTelegraph(0);
		}
		catch
		{
		}
		Party party = Parties.Of(ship);
		party.Declared = true;
		party.Name = partyName;
		party.Initial = party.Men = Math.Max(0, men);
		party.Crew = -1;
		party.Prize = true;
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
		Colours.HoistNation(ship, nation);
		MissionLink.Captured(ship);
		Plugin.Log($"CAPTURED: {Util.Name(ship)} by a team of {men}; from {from?._nameInMissionFile} to {by?._nameInMissionFile}, flag {nation}");
	}
}
