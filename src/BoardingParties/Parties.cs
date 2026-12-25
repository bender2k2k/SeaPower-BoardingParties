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

namespace BoardingParties;

internal sealed class Party
{
	public string Name = "Marines";

	public int Initial;

	public int Men;

	public int Crew = -1;

	public bool Declared;

	public float LastIntegrity = 100f;

	public bool SyncedOnce;

	public bool Sail;

	/// <summary>she fights at the rail: grappling hooks, hulls lashed together. Every other ship sends a boat.</summary>
	public bool Hooks;

	/// <summary>complement written in the ship's file, or -1</summary>
	public int Complement = -1;

	/// <summary>these men came aboard as a prize crew: they hold the ship, they are not a team to send away</summary>
	public bool Prize;

	/// <summary>worth of one man of the prize crew against a boarding team, relative to the team's own</summary>
	public float Worth = 1f;

	/// <summary>whose she was before anybody took her, and under which flag; the first who did</summary>
	public Taskforce HomeSide, FirstTaker;

	public string HomeNation;
}

internal static class Parties
{
	private static readonly Dictionary<ObjectBase, Party> Map = new Dictionary<ObjectBase, Party>();

	public static float Morale(ObjectBase o)
	{
		int num = Math.Max(1, SailLink.Complement(o));
		float num2 = Mathf.Clamp01((float)(SailLink.Alive(o) + Jobs.AwayFrom(o)) / (float)num);
		float num3 = Util.Integrity(o);
		num3 = ((num3 < 0f) ? 1f : Mathf.Clamp01(num3 / 100f));
		return Mathf.Clamp(0.3f + 0.7f * num2 * num2 * Mathf.Sqrt(num3), 0.3f, 1f);
	}

	public static float SailDefence(ObjectBase o, int men)
	{
		return (float)men * Mathf.Clamp01(Plugin.DefendShare.Value) * Quality(o) * Morale(o);
	}

	public static float SailAttack(ObjectBase o, int men)
	{
		return (float)men * Quality(o) * Plugin.AssaultBonus.Value;
	}

	public static float Quality(ObjectBase o)
	{
		try
		{
			switch (o._crew.OverallSkill)
			{
			case ObjectBase.CrewSkill.Green:
				return 0.8f;
			case ObjectBase.CrewSkill.Seasoned:
				return 1.1f;
			case ObjectBase.CrewSkill.Veterans:
				return 1.2f;
			case ObjectBase.CrewSkill.Ultra:
				return 1.35f;
			case ObjectBase.CrewSkill.Trained:
				break;
			}
		}
		catch
		{
		}
		return 1f;
	}

	public static void Reset()
	{
		Map.Clear();
	}

	public static Party Of(ObjectBase o)
	{
		if (o == null)
		{
			return null;
		}
		if (Map.TryGetValue(o, out var value))
		{
			return value;
		}
		value = new Party();
		try
		{
			ObjectBaseParameters obp = o._obp;
			string text = (string.IsNullOrEmpty(obp._objectIniFolder) ? "vessels" : obp._objectIniFolder);
			IniHandler iniHandler = Utils.openIniFile("/" + text, "/" + obp._objectIniName + ".ini", logErrors: false);
			if (iniHandler != null)
			{
				value.Complement = iniHandler.readValue("Sail", "Complement", -1, performLogging: false);
				if (value.Complement <= 0)
				{
					value.Complement = iniHandler.readValue("BoardingParty", "Crew", -1, performLogging: false);
				}
				if (value.Complement <= 0)
				{
					value.Complement = iniHandler.readValue("General", "Crew", -1, performLogging: false);
				}
				int n = iniHandler.readValue("WeaponSystems", "NumberOfWeaponSystems", 0, performLogging: false);
				for (int i = 1; i <= n && !value.Hooks; i++)
				{
					string system = iniHandler.readValue("WeaponSystem" + i, "SystemName", "", performLogging: false);
					value.Hooks = system.StartsWith("BP_Grapples") || system.StartsWith("GRC_Boarding");
				}
			}
			if (iniHandler != null && iniHandler.doesSectionExist("BoardingParty"))
			{
				value.Declared = true;
				value.Initial = (value.Men = Math.Max(0, iniHandler.readValue("BoardingParty", "Marines", 0, performLogging: false)));
				value.Name = iniHandler.readValue("BoardingParty", "Name", "Marines", performLogging: false);
				value.Crew = iniHandler.readValue("BoardingParty", "Crew", -1, performLogging: false);
				Plugin.Log($"Party {Util.Name(o)}: {value.Men} {value.Name}");
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Party ini: " + ex.Message);
		}
		Map[o] = value;
		return value;
	}

	/// <summary>People aboard: the men fit for duty of a sailing ship; the number in her file; else by type and displacement. Fewer as she is damaged.</summary>
	public static int Crew(ObjectBase o)
	{
		if (SailLink.HasCrew(o))
		{
			return SailLink.Alive(o);
		}
		Party party = Of(o);
		int full = party.Complement > 0 ? party.Complement : Crews.Default(Util.Kind(o), Util.Displacement(o));
		float whole = Util.Integrity(o);
		return Mathf.CeilToInt(full * (whole < 0f ? 1f : Mathf.Clamp01(whole / 100f)));
	}

	public static void Refresh(ObjectBase o)
	{
		if (!SailLink.HasCrew(o))
		{
			return;
		}
		Party party = Of(o);
		if (!party.Sail)
		{
			party.Sail = true;
			party.Declared = true;
			party.Hooks = true;
			if (party.Name == "Marines")
			{
				party.Name = "Boarders";
			}
			party.Crew = -1;
		}
		int val = Mathf.RoundToInt((float)SailLink.Alive(o) * Mathf.Clamp01(Plugin.BoardShare.Value));
		party.Men = Math.Max(0, val);
		party.Initial = Math.Max(party.Initial, party.Men);
	}

	public static void ApplyDamage(ObjectBase o)
	{
		Party party = Of(o);
		if (party == null || party.Initial <= 0 || party.Sail)
		{
			return;
		}
		float num = Util.Integrity(o);
		if (num < 0f)
		{
			return;
		}
		if (num < party.LastIntegrity - 0.01f)
		{
			int num2 = Mathf.CeilToInt((float)party.Initial * Mathf.Clamp01(num / 100f) - 0.0001f);
			if (party.Men > num2)
			{
				int num3 = party.Men - num2;
				party.Men = num2;
				Plugin.Log($"Damage to {Util.Name(o)} ({num:0}%): {num3} {party.Name} lost, {party.Men} left");
				Util.Alert(o, $"{Util.Name(o)}: {num3} {party.Name.ToLowerInvariant()} lost to damage, {party.Men} left");
			}
		}
		party.LastIntegrity = num;
	}

	public static float DefenceWeight(ObjectBase o, out int men, out string what)
	{
		Party party = Of(o);
		if (SailLink.HasCrew(o))
		{
			men = SailLink.Alive(o);
			what = "crew";
			return SailDefence(o, men);
		}
		if (party.Declared && (party.Men > 0 || party.Crew < 0))
		{
			men = party.Men;
			what = party.Name;
			return party.Men;
		}
		if (Util.Unarmed(o))
		{
			// her people are there, but they do not fight
			men = 0;
			what = "crew";
			return 0f;
		}
		int num = men = Crew(o);
		what = "crew";
		return (float)num * Plugin.SailorWeight.Value;
	}
}
