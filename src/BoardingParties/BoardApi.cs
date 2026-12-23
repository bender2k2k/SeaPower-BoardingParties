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

public static class BoardApi
{
	public const int ApiVersion = 2;

	public static bool IsBoarding(ObjectBase boarder)
	{
		return Jobs.Of(boarder) != null;
	}

	public static ObjectBase TargetOf(ObjectBase boarder)
	{
		return Jobs.Of(boarder)?.Target;
	}

	public static string PhaseOf(ObjectBase boarder)
	{
		BoardJob boardJob = Jobs.Of(boarder);
		if (boardJob != null)
		{
			return boardJob.Phase.ToString();
		}
		return "";
	}

	/// <summary>ApiVersion 2: a modern team is on its way to this ship or aboard her</summary>
	public static bool IsTeamAt(ObjectBase target)
	{
		return Teams.On(target) != null;
	}

	/// <summary>ApiVersion 2: orders a modern team from a helicopter or a ship; null when accepted, else the reason</summary>
	public static string SendTeam(ObjectBase carrier, ObjectBase target)
	{
		return Teams.Start(carrier, target);
	}

	/// <summary>ApiVersion 2: people aboard</summary>
	public static int CrewOf(ObjectBase ship)
	{
		return Parties.Crew(ship);
	}
}
