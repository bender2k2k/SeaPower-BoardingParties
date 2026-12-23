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
		if (Util.IsCivilian(o))
		{
			men = 0;
			what = "crew";
			return 0f;
		}
		int num = ((party.Crew >= 0) ? party.Crew : Mathf.RoundToInt(Plugin.CrewPerSqrtTon.Value * Mathf.Sqrt(Mathf.Max(1f, Util.Displacement(o)))));
		num = (men = Mathf.CeilToInt((float)num * Mathf.Clamp01(Mathf.Max(0f, Util.Integrity(o)) / 100f)));
		what = "crew";
		return (float)num * Plugin.SailorWeight.Value;
	}
}
