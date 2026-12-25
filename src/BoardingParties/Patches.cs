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

internal static class Patches
{
	public static void Install(Harmony h)
	{
		try
		{
			h.Patch((MethodBase)AccessTools.PropertySetter(typeof(ObjectCollisionAvoidance), "UnitToAvoid"), new HarmonyMethod(typeof(Patches), "AvoidPre", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex)
		{
			Plugin.Log("Patch UnitToAvoid: " + ex.Message);
		}
		try
		{
			h.Patch((MethodBase)AccessTools.Method(typeof(ObjectBase), "CeaseFire", (Type[])null, (Type[])null), (HarmonyMethod)null, new HarmonyMethod(typeof(Patches), "CeaseFirePost", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex2)
		{
			Plugin.Log("Patch CeaseFire: " + ex2.Message);
		}
		try
		{
			h.Patch(AccessTools.Method(typeof(Helicopter), "OnFixedUpdate"), postfix: new HarmonyMethod(typeof(Patches), nameof(HeloPost)));
		}
		catch (Exception ex3)
		{
			Plugin.Log("Patch helicopter: " + ex3.Message);
		}
		try
		{
			h.Patch(AccessTools.Method(typeof(Vessel), "OnFixedUpdate"), postfix: new HarmonyMethod(typeof(Patches), nameof(BoatPost)) { priority = Priority.Last });
		}
		catch (Exception ex4)
		{
			Plugin.Log("Patch vessel: " + ex4.Message);
		}
	}

	/// <summary>The boat of a team goes where the mod steers it.</summary>
	private static void BoatPost(Vessel __instance)
	{
		try
		{
			if (!GameTime.IsPaused())
			{
				Boats.Fixed(__instance);
			}
		}
		catch
		{
		}
	}

	/// <summary>Over a ship that is being boarded the helicopter is flown by the mod.</summary>
	private static void HeloPost(Helicopter __instance)
	{
		try
		{
			if (!GameTime.IsPaused())
			{
				Teams.Fly(__instance, GameTime.fixedDeltaTime);
			}
		}
		catch
		{
		}
	}

	private static void AvoidPre(ObjectCollisionAvoidance __instance, ref ObjectBase value)
	{
		try
		{
			if (value != null && (Boats.Is(value) || Boats.Is(__instance.ParentObjectBase) || Boats.Steered(value) || Boats.Steered(__instance.ParentObjectBase) || Jobs.Involved(__instance.ParentObjectBase) || Teams.Involved(__instance.ParentObjectBase)))
			{
				value = null;
			}
		}
		catch
		{
		}
	}

	private static void CeaseFirePost(ObjectBase __instance, bool report)
	{
		try
		{
			if (report && Teams.Of(__instance) != null)
			{
				Teams.Cancel(__instance, "cease fire");
			}
			if (report && Jobs.Of(__instance) != null)
			{
				Jobs.Cancel(__instance, "cease fire");
			}
		}
		catch
		{
		}
	}
}
