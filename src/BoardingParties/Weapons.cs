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

internal static class Weapons
{
	public static readonly string[] AmmoNames = new string[3] { "boarding_party", "grc_boarding_party", "grappling_hooks" };

	private static readonly Dictionary<(ObjectBase, ObjectBase), double> Declined = new Dictionary<(ObjectBase, ObjectBase), double>();

	public static bool IsBoardingAmmo(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string[] ammoNames = AmmoNames;
		foreach (string value in ammoNames)
		{
			if (name.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static void Install(Harmony h)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Expected Obj, but got Unknown
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Expected Obj, but got Unknown
		//IL_0187: Unknown result type (might be due to invalid IL or missing references)
		//IL_0194: Expected Obj, but got Unknown
		try
		{
			h.Patch((MethodBase)AccessTools.Method(typeof(WeaponSystemLauncher), "launch", (Type[])null, (Type[])null), new HarmonyMethod(typeof(Weapons), "LaunchPre", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex)
		{
			Plugin.Log("Patch launch: " + ex.Message);
		}
		try
		{
			h.Patch((MethodBase)AccessTools.Method(typeof(WeaponSystemLauncher), "OnUpdate", (Type[])null, (Type[])null), new HarmonyMethod(typeof(Weapons), "UpdatePre", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex2)
		{
			Plugin.Log("Patch launcher update: " + ex2.Message);
		}
		try
		{
			h.Patch((MethodBase)AccessTools.Method(typeof(ObjectBase), "HandleEngageTasks", (Type[])null, (Type[])null), new HarmonyMethod(typeof(Weapons), "TasksPre", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex3)
		{
			Plugin.Log("Patch engage tasks: " + ex3.Message);
		}
		try
		{
			MethodInfo methodInfo = AccessTools.Method(typeof(WeaponEntry), "GetSalvoCommands", new Type[4]
			{
				typeof(ObjectBase),
				typeof(AmmunitionParameters),
				typeof(ReactiveProperty<string>),
				typeof(bool)
			}, (Type[])null);
			if (methodInfo != null)
			{
				h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(Weapons), "SalvoPost", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			else
			{
				Plugin.Log("Salvo menu not patched (method not found)");
			}
		}
		catch (Exception ex4)
		{
			Plugin.Log("Patch salvo menu: " + ex4.Message);
		}
	}

	/// <summary>Hooks and boarders have no salvo: the submenu is dropped, the entry itself is the order.</summary>
	private static void SalvoPost(AmmunitionParameters ap, ref TrulyObservableCollection<ContextMenuItem> __result)
	{
		if (ap != null && IsBoardingAmmo(ap._ammunitionFileName))
		{
			__result = null;
		}
	}

	private static void TasksPre(ObjectBase __instance)
	{
		try
		{
			List<EngageTask> currentEngageTasks = __instance._currentEngageTasks;
			if (currentEngageTasks == null || currentEngageTasks.Count == 0)
			{
				return;
			}
			for (int num = currentEngageTasks.Count - 1; num >= 0; num--)
			{
				EngageTask engageTask = currentEngageTasks[num];
				if (engageTask != null && IsBoardingAmmo(engageTask._ammoId))
				{
					ObjectBase targetObject = engageTask._targetObject;
					string ammoId = engageTask._ammoId;
					int uid = engageTask._uid;
					currentEngageTasks.RemoveAt(num);
					try
					{
						__instance.EndAlignment(uid, "BoardingParties");
					}
					catch
					{
					}
					Order(null, __instance, targetObject, ammoId);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Boarding weapon (tasks): " + ex.Message);
		}
	}

	private static bool UpdatePre(WeaponSystemLauncher __instance)
	{
		try
		{
			if (!__instance._executingEngageTask)
			{
				return true;
			}
			string text = __instance._ammoForEngage?._ap?._ammunitionFileName;
			if (!IsBoardingAmmo(text))
			{
				return true;
			}
			Order(__instance, __instance._baseObject, __instance._targetObject, text);
		}
		catch (Exception ex)
		{
			Plugin.Log("Boarding weapon (update): " + ex.Message);
		}
		return true;
	}

	private static bool LaunchPre(WeaponSystemLauncher __instance, ObjectBase targetObject, ref bool __result)
	{
		string text = null;
		try
		{
			text = __instance._ammoForEngage?._ap?._ammunitionFileName;
		}
		catch
		{
		}
		if (!IsBoardingAmmo(text))
		{
			return true;
		}
		__result = false;
		Order(__instance, __instance._baseObject, targetObject, text);
		return false;
	}

	public static void ResetDeclined()
	{
		Declined.Clear();
	}

	private static void Order(WeaponSystemLauncher launcher, ObjectBase boarder, ObjectBase targetObject, string ammo)
	{
		try
		{
			if (boarder.IsPlayerObject)
			{
				Plugin.Log("Boarding weapon fired by " + Util.Name(boarder) + " at " + ((targetObject == null) ? "nothing" : Util.Name(targetObject)) + " (" + ammo + ")");
			}
			string text;
			bool boat = false;
			double value;
			if (Jobs.Of(boarder) != null)
			{
				text = "already boarding";
			}
			else if (!Parties.Of(boarder).Hooks)
			{
				// a boarding party on a modern ship goes over in her boat
				text = targetObject == null ? "no target" : Teams.Of(boarder) != null ? "already boarding" : !boarder.IsPlayerObject && !MissionLink.AiMayBoard ? "ai declines" : Teams.Start(boarder, targetObject);
				boat = text == null;
			}
			else if (targetObject == null || !Util.IsShip(targetObject))
			{
				text = "a boarding party can only board a ship";
			}
			else if (!boarder.IsPlayerObject && Declined.TryGetValue((boarder, targetObject), out value) && GameTime.missionElapsedTime < value)
			{
				text = "ai declines";
			}
			else if (!boarder.IsPlayerObject && Util.GapM(boarder, targetObject) > Plugin.AiGrappleGapMeters.Value)
			{
				text = "ai declines";
				Declined[(boarder, targetObject)] = GameTime.missionElapsedTime + 5.0;
			}
			else if (!boarder.IsPlayerObject && !AiShouldBoard(boarder, targetObject))
			{
				text = "ai declines";
				Declined[(boarder, targetObject)] = GameTime.missionElapsedTime + 15.0;
			}
			else
			{
				text = Jobs.Start(boarder, targetObject);
			}
			if (text == null)
			{
				Util.Alert(boarder, (boat ? "Boarding team ordered to " : "Boarding " + (Ramming.IsRamming(boarder) ? "when the ram strikes: " : "with the grappling hooks: ")) + Util.Name(targetObject));
			}
			else if (boarder.IsPlayerObject)
			{
				Util.Alert(boarder, "Boarding: " + text + ".");
			}
			if (text != null && boarder.IsPlayerObject)
			{
				Plugin.Log("Boarding weapon of " + Util.Name(boarder) + " refused: " + text);
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Boarding weapon: " + ex.Message);
		}
		if (launcher != null)
		{
			EndTask(launcher);
		}
	}

	private static void EndTask(WeaponSystemLauncher launcher)
	{
		EngageTask engageTask = null;
		try
		{
			engageTask = launcher._takenEngageTask;
		}
		catch
		{
		}
		try
		{
			launcher.EndEngageTask();
		}
		catch
		{
		}
		try
		{
			if (engageTask != null)
			{
				launcher._baseObject.RemoveEngageTask(engageTask);
			}
		}
		catch
		{
		}
	}

	private static bool AiShouldBoard(ObjectBase boarder, ObjectBase target)
	{
		int men = Parties.Of(boarder).Men;
		float num = Parties.DefenceWeight(target, out var _, out var _);
		if (SailLink.HasCrew(boarder))
		{
			if (men > 0)
			{
				return Parties.SailAttack(boarder, men) >= num;
			}
			return false;
		}
		if (men > 0)
		{
			return num <= (float)men * 0.7f;
		}
		return false;
	}

	public static void Sync(ObjectBase o, Party p)
	{
		try
		{
			List<WeaponSystem> list = o._obp?._weaponSystems;
			if (list == null)
			{
				return;
			}
			string text = null;
			foreach (WeaponSystem item in list)
			{
				if (!(item is WeaponSystemLauncher { _vwp: var vwp } weaponSystemLauncher))
				{
					continue;
				}
				WeaponMagazineSystem weaponMagazineSystem = vwp?._associatedMagazine;
				if (weaponMagazineSystem == null)
				{
					continue;
				}
				string text2 = null;
				string[] ammoNames = AmmoNames;
				foreach (string text3 in ammoNames)
				{
					try
					{
						if (weaponMagazineSystem.getAmmunitionCount(text3) >= 0)
						{
							text2 = text3;
							break;
						}
					}
					catch
					{
					}
				}
				if (text2 != null)
				{
					text = text2;
					int num = 0;
					try
					{
						num = weaponSystemLauncher.getNumberOfAmmunitionInAllContainers();
					}
					catch
					{
					}
					weaponMagazineSystem.setAmmunitionCount(text2, Math.Max(0, p.Men - num));
				}
			}
			if (text != null && o.getAmmunitionAmountByName(text) != p.Men)
			{
				o.setAmmunitionAmount(text, p.Men);
			}
		}
		catch
		{
		}
	}
}
