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

	private static readonly Dictionary<ObjectBase, (Style style, double t)> Pending = new Dictionary<ObjectBase, (Style, double)>();

	private static MethodInfo _tryStart;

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
			_tryStart = AccessTools.Method(AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState"), "TryStart", (Type[])null, (Type[])null);
			if (methodInfo != null && _tryStart != null)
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

	private static void SalvoPost(ObjectBase obj, AmmunitionParameters ap, bool isWaypointEdit, ref TrulyObservableCollection<ContextMenuItem> __result)
	{
		try
		{
			if (ap != null && IsBoardingAmmo(ap._ammunitionFileName) && !ap._ammunitionFileName.StartsWith("grappling"))
			{
				string ammo = ap._ammunitionFileName;
				TrulyObservableCollection<ContextMenuItem> trulyObservableCollection = new TrulyObservableCollection<ContextMenuItem>();
				trulyObservableCollection.Add(Item("Ram (default)", () =>
				{
					Fire(obj, ammo, Style.Ram, isWaypointEdit);
				}));
				trulyObservableCollection.Add(Item("Alongside", () =>
				{
					Fire(obj, ammo, Style.Alongside, isWaypointEdit);
				}));
				__result = trulyObservableCollection;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Salvo menu: " + ex.Message);
		}
	}

	private static ContextMenuItem Item(string label, Action act)
	{
		return new ContextMenuItem(label, null, new DelegateCommand((object _) =>
		{
			try
			{
				act();
			}
			catch (Exception ex)
			{
				Plugin.Log("Mode: " + ex.Message);
			}
		}));
	}

	private static void Fire(ObjectBase obj, string ammo, Style style, bool wp)
	{
		Pending[obj] = (style, GameTime.missionElapsedTime);
		try
		{
			_tryStart.Invoke(null, new object[5]
			{
				Globals._mainGameViewModel?.StateManager,
				obj,
				ammo,
				-1,
				wp
			});
		}
		catch (Exception ex)
		{
			Plugin.Log("TryStart: " + ex.Message);
		}
	}

	private static Style ModeFor(ObjectBase o)
	{
		if (Pending.TryGetValue(o, out (Style, double) value))
		{
			Pending.Remove(o);
			if (GameTime.missionElapsedTime - value.Item2 < 3600.0)
			{
				return value.Item1;
			}
		}
		if (!Ramming.Available)
		{
			return Style.Alongside;
		}
		return Style.Ram;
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
			Style style = (ammo.StartsWith("grappling_hooks", StringComparison.OrdinalIgnoreCase) ? Style.Grapple : (ammo.EndsWith("_ram", StringComparison.OrdinalIgnoreCase) ? Style.Ram : ModeFor(boarder)));
			string text;
			double value;
			if (Jobs.Of(boarder) != null)
			{
				text = "already boarding";
			}
			else if (targetObject == null || !Util.IsShip(targetObject))
			{
				text = "a boarding party can only board a ship";
			}
			else if (!boarder.IsPlayerObject && Declined.TryGetValue((boarder, targetObject), out value) && GameTime.missionElapsedTime < value)
			{
				text = "ai declines";
			}
			else if (!boarder.IsPlayerObject && style == Style.Grapple && Util.GapM(boarder, targetObject) > Plugin.AiGrappleGapMeters.Value)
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
				text = Jobs.Start(boarder, targetObject, style);
			}
			if (text == null)
			{
				Util.Alert(boarder, style switch
				{
					Style.Ram => "Boarding by ramming: " + Util.Name(targetObject), 
					Style.Grapple => "Grappling hooks have bitten: " + Util.Name(targetObject) + " is hauled alongside, boarders away!", 
					_ => "Coming alongside " + Util.Name(targetObject) + " to board", 
				});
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
