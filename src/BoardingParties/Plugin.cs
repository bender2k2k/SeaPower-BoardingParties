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

[BepInPlugin("com.silvio.seapower.boarding", "Boarding Parties", "2.1.0")]
public class Plugin : BaseUnityPlugin
{
	public const string Guid = "com.silvio.seapower.boarding";

	public const string Name = "Boarding Parties";

	public const string Version = "2.1.0";

	internal static ManualLogSource L;

	internal static Harmony H;

	internal static ConfigEntry<bool> Enabled;

	internal static ConfigEntry<float> GrappleRangeM;

	internal static ConfigEntry<float> BoardGapM;

	internal static ConfigEntry<float> MaxGrappleKnots;

	internal static ConfigEntry<float> MaxHeldTurn;

	internal static ConfigEntry<float> RoundSeconds;

	internal static ConfigEntry<float> PrizeShare;

	internal static ConfigEntry<float> SailorWeight;

	internal static ConfigEntry<float> TimeoutMin;

	internal static ConfigEntry<float> BreakAwaySeconds;

	internal static ConfigEntry<float> BoardShare;

	internal static ConfigEntry<float> DefendShare;

	internal static ConfigEntry<float> AssaultBonus;

	internal static ConfigEntry<float> Shock, ShockExchanges, Surprise, BreakDefenders, BreakBoarders, BreakWidth, MoodDefenders, MoodBoarders, LossRate, CounterRatio, CounterChance;

	internal static ConfigEntry<float> GrappleThrowM;

	internal static ConfigEntry<float> CritChance;

	internal static ConfigEntry<float> MinPrizeShare;

	internal static ConfigEntry<float> ThrowSeconds;

	internal static ConfigEntry<float> AiGrappleGapMeters;

	internal static ConfigEntry<int> CritAfter;

	internal static ConfigEntry<bool> Animate;

	internal static ConfigEntry<int> HeloTeam, HeloMaxSea, BoatMaxSea, CraftMaxSea;

	internal static ConfigEntry<float> TeamWeight, HeloMaxKnots, BoatMaxKnots, BoatMaxFreeboard;

	private static StreamWriter _file;

	private void Awake()
	{
		L = this.Logger;
		Enabled = ((BaseUnityPlugin)this).Config.Bind<bool>("General", "Enabled", true, "Master switch.");
		GrappleRangeM = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "GrappleRangeMeters", 25f, "Grappling hooks are thrown when the hulls are this close (m) and the speeds match; the ships are then hauled together.");
		BoardGapM = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "BoardGapMeters", 5f, "The boarders cross when the gap between the hulls is at most this (m).");
		MaxGrappleKnots = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "MaxGrappleKnots", 12f, "A target faster than this cannot be grappled (and tears free if it speeds up).");
		MaxHeldTurn = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "MaxHeldTurnDegPerSecond", 6f, "A grappled ship that keeps turning faster than this for 4 seconds breaks loose (a safety against ships spinning round each other).");
		RoundSeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "SecondsPerExchange", 4f, "Game seconds per exchange (one man falls on one side or the other).");
		PrizeShare = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "PrizeCrewShare", 0.5f, "Share of the surviving boarders that stays aboard a captured ship as prize crew; the rest return.");
		SailorWeight = ((BaseUnityPlugin)this).Config.Bind<float>("Defence", "SailorWeight", 1f, "Weight of each defending sailor in the dice, against 1 for a marine.");
		TimeoutMin = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "ApproachTimeoutMinutes", 30f, "An approach that does not grapple in this time is abandoned.");
		BreakAwaySeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "BreakAwaySeconds", 15f, "If the ships are pulled apart for this long the boarders jump back and the fight ends.");
		BoardShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "BoardShare", 0.4f, "Share of a sailing ship's men fit for duty that goes away in a boarding (the rest work the ship and the guns).");
		DefendShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "DefendShare", 0.6f, "Share of the boarded ship's people who can meet the boarders at the rail (the rest are at the guns below, aloft, with the wounded).");
		AssaultBonus = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "AssaultBonus", 1.3f, "Weight of each boarder against 1 for a defender: picked men, cutlasses and pistols, the shock of the rush.");
		GrappleThrowM = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "GrappleReachMeters", 45f, "Grappling hooks thrown by hand reach this far (m of water between the hulls); the chance they bite falls from 95% alongside to 60% at this range.");
		AiGrappleGapMeters = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "AiGrappleGapMeters", 90f, "The AI orders the grapples only with this much water (m) or less between the hulls: farther off its own tactics close the range first.");
		ThrowSeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "ThrowSeconds", 6f, "Seconds to haul the hooks in and throw them again after a miss.");
		CritChance = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "CriticalChance", 0.05f, "Each exchange of a boarding fight, chance x share^2 that one side breaks the other at once: the ship that loses it strikes.");
		CritAfter = ((BaseUnityPlugin)this).Config.Bind<int>("Sailing ships", "CriticalFromExchange", 3, "No side breaks at once before this exchange of the fight: the first clash on the enemy's deck is always fought out.");
		Shock = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "Shock", 1.6f, "Weight of the boarders at the first clash, against 1: the rush over the rail. It fades over ShockExchanges.");
		ShockExchanges = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "ShockExchanges", 3f, "Exchanges over which the shock of the rush fades (e-folding; 3 = about 12 s).");
		Surprise = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "Surprise", 0.5f, "Extra shock against a battered ship: x (1 + Surprise x (1 - her morale)).");
		BreakDefenders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakDefenders", 0.15f, "Each exchange, chance that the defenders give way (she strikes), scaled by the boarders' advantage and the defenders' losses.");
		BreakBoarders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakBoarders", 0.3f, "Each exchange, chance that the boarders lose heart and go back over the rail, scaled by their disadvantage and losses.");
		BreakWidth = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakWidth", 0.15f, "How sharply the advantage decides who breaks (smaller = sharper).");
		MoodDefenders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "MoodDefenders", 0.3f, "Spread of the defenders' resolve from fight to fight (log-normal sd).");
		MoodBoarders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "MoodBoarders", 0.2f, "Spread of the boarders' resolve from fight to fight (log-normal sd).");
		LossRate = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "LossRate", 0.025f, "Men falling each exchange, as a share of both sides together.");
		CounterRatio = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "CounterRatio", 2f, "Repulsed boarders: the defenders follow them over the rail only if they outweigh the men left aboard the boarding ship this many times...");
		CounterChance = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "CounterChance", 0.5f, "...and then with this chance.");
		MinPrizeShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "MinPrizeCrewShare", 0.15f, "A prize crew of at least this share of the captured ship's complement is put aboard (a fifth is needed to make sail).");
		Animate = ((BaseUnityPlugin)this).Config.Bind<bool>("Sailing ships", "Animate", true, "Boarders seen crossing and fighting on the enemy's deck, musketry from the tops.");
		HeloTeam = Config.Bind("Modern boarding", "HelicopterTeam", 16, "Most men a helicopter lands (it needs at least 8 free seats: TransportCapacity in its file).");
		TeamWeight = Config.Bind("Modern boarding", "TeamWeight", 3f, "Weight of a trained boarder against an armed sailor (0.6) or a merchant seaman who fights (0.35).");
		HeloMaxKnots = Config.Bind("Modern boarding", "HelicopterMaxTargetKnots", 25f, "Men can go down the rope on a ship up to this speed.");
		HeloMaxSea = Config.Bind("Modern boarding", "HelicopterMaxSeaState", 6, "Highest sea state for a landing by rope.");
		BoatMaxKnots = Config.Bind("Modern boarding", "BoatMaxTargetKnots", 15f, "Men can climb from the boat on a ship up to this speed.");
		BoatMaxSea = Config.Bind("Modern boarding", "BoatMaxSeaState", 4, "Highest sea state for the boat.");
		CraftMaxSea = Config.Bind("Modern boarding", "SmallCraftMaxSeaState", 3, "Highest sea state for craft under 120 t, which go alongside themselves.");
		BoatMaxFreeboard = Config.Bind("Modern boarding", "BoatMaxFreeboardMeters", 8f, "A side higher than this (25 ft) cannot be climbed from the boat.");
		try
		{
			string text = System.IO.Path.Combine(Paths.BepInExRootPath, "BoardingParties");
			Directory.CreateDirectory(text);
			_file = new StreamWriter(System.IO.Path.Combine(text, "BoardingParties.log"), append: false)
			{
				AutoFlush = true
			};
		}
		catch
		{
		}
		H = new Harmony("com.silvio.seapower.boarding");
		Patches.Install(H);
		Weapons.Install(H);
		Ui.Install(H);
		GameObject gameObject = new GameObject("BoardingParties_Runner");
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.AddComponent<Runner>();
		Log("Boarding Parties " + Version + " loaded");
		L.LogWarning((object)"Boarding Parties " + Version + " loaded");
	}

	internal static void Log(string m)
	{
		try
		{
			_file?.WriteLine($"{DateTime.Now:HH:mm:ss} {m}");
		}
		catch
		{
		}
	}
}
