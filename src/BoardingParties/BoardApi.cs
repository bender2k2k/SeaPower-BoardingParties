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
	public const int ApiVersion = 1;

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
}
