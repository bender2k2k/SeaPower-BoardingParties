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

internal static class Ui
{
	private static bool _installed;

	public static void InstallOnce(Harmony h)
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Expected Obj, but got Unknown
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Expected Obj, but got Unknown
		if (_installed || h == null)
		{
			return;
		}
		_installed = true;
		try
		{
			MethodInfo methodInfo = AccessTools.Method(typeof(ObjectBaseViewModel), "GetContextMenuItems", (Type[])null, (Type[])null);
			if (methodInfo != null)
			{
				h.Patch((MethodBase)methodInfo, (HarmonyMethod)null, new HarmonyMethod(typeof(Ui), "OwnMenuPost", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			MethodInfo methodInfo2 = AccessTools.Method(typeof(MapUnitViewModel), "GetContextMenuItems", (Type[])null, (Type[])null);
			if (methodInfo2 != null)
			{
				h.Patch((MethodBase)methodInfo2, (HarmonyMethod)null, new HarmonyMethod(typeof(Ui), "MapMenuPost", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
			}
			Plugin.Log("UI: boarding entries added to the right-click menus");
		}
		catch (Exception ex)
		{
			Plugin.Log("UI: " + ex.Message);
		}
	}

	private static ContextMenuItem Item(string label, Action act)
	{
		return new ContextMenuItem(label, null, new DelegateCommand((object _) =>
		{
			try
			{
				act?.Invoke();
			}
			catch (Exception ex)
			{
				Plugin.Log("Menu: " + ex.Message);
			}
		}));
	}

	private static void OwnMenuPost(ObjectBaseViewModel __instance, ref TrulyObservableCollection<ContextMenuItem> __result)
	{
		try
		{
			Add(__instance?._objectBase, __result);
		}
		catch (Exception ex)
		{
			Plugin.Log("Menu: " + ex.Message);
		}
	}

	private static void MapMenuPost(MapUnitViewModel __instance, ref TrulyObservableCollection<ContextMenuItem> __result)
	{
		try
		{
			Add(__instance?.Unit?.BaseObject, __result);
		}
		catch (Exception ex)
		{
			Plugin.Log("Menu: " + ex.Message);
		}
	}

	private static void Add(ObjectBase o, TrulyObservableCollection<ContextMenuItem> menu)
	{
		if (menu == null || o == null || !Plugin.Enabled.Value || o._taskforce != Globals._playerTaskforce || !Util.IsShip(o))
		{
			return;
		}
		Party party = Parties.Of(o);
		Collection<ContextMenuItem> collection = menu;
		BoardJob boardJob = Jobs.Of(o);
		if (boardJob != null)
		{
			string label = ((boardJob.Phase == Phase.Fighting) ? $"Recall boarders ({boardJob.Attackers} {boardJob.PartyName.ToLowerInvariant()} on {Util.Name(boardJob.Target)})" : ("Cancel boarding (" + Util.Name(boardJob.Target) + ")"));
			collection.Add(Item(label, () =>
			{
				Jobs.Cancel(o, "cancelled from the menu");
			}));
		}
		else
		{
			if (!party.Declared || party.Men <= 0)
			{
				return;
			}
			string text = $"{party.Men} {party.Name.ToLowerInvariant()}";
			collection.Add(Item("Board alongside... (" + text + ")", () =>
			{
				Pick(o, Style.Alongside);
			}));
			if (Ramming.Available)
			{
				collection.Add(Item("Board by ramming... (" + text + ")", () =>
				{
					Pick(o, Style.Ram);
				}));
			}
		}
	}

	private static void Pick(ObjectBase boarder, Style style)
	{
		if (BoardPickState.Start((ObjectBase target) =>
		{
			if (target == null)
			{
				Util.Alert(boarder, "Boarding: no ship under the cursor.");
			}
			else
			{
				string text = Jobs.Start(boarder, target, style);
				if (text != null)
				{
					Util.Alert(boarder, "Boarding: " + text + ".");
				}
				else
				{
					Util.Alert(boarder, (style == Style.Ram) ? ("Boarding by ramming: " + Util.Name(target)) : ("Coming alongside " + Util.Name(target) + " to board"));
				}
			}
		}))
		{
			Util.Alert(boarder, "Boarding: right-click the ship to board (Esc or middle click to cancel).");
		}
	}
}

public class BoardPickState : InteractionState
{
	private readonly InteractionStateManager _manager;

	private readonly Action<ObjectBase> _done;

	private BoardPickState(InteractionStateManager m, Action<ObjectBase> done)
	{
		_manager = m;
		_done = done;
		CursorName = "attacking";
	}

	public static bool Start(Action<ObjectBase> done)
	{
		InteractionStateManager interactionStateManager = Globals._mainGameViewModel?.StateManager;
		if (interactionStateManager == null)
		{
			return false;
		}
		if (interactionStateManager.CurrentState?.Value is BoardPickState)
		{
			interactionStateManager.PopState<BoardPickState>();
		}
		interactionStateManager.PushSingleState(new BoardPickState(interactionStateManager, done));
		return true;
	}

	private static ObjectBase Under(object v)
	{
		try
		{
			return (v as MapUnitViewModel)?.Unit?.BaseObject;
		}
		catch
		{
			return null;
		}
	}

	public override HitTestResultBehavior MouseAction(object v, RoutedEventArgs args, GeoPosition mousePosition, MapBase map, ref bool handled)
	{
		if (args is MouseWheelEventArgs)
		{
			return base.MouseAction(v, args, mousePosition, map, ref handled);
		}
		if (args is MouseButtonEventArgs e)
		{
			if (e.ChangedButton == MouseButton.Right)
			{
				handled = true;
				ObjectBase obj = Under(v);
				_manager.PopState<BoardPickState>();
				try
				{
					_done?.Invoke(obj);
				}
				catch (Exception ex)
				{
					Plugin.Log("Pick: " + ex.Message);
				}
				return HitTestResultBehavior.Stop;
			}
			if (e.ChangedButton == MouseButton.Middle)
			{
				handled = true;
				_manager.PopState<BoardPickState>();
				try
				{
					Singleton<InputHandler>.Instance._attackStateDroppedThisTick = true;
				}
				catch
				{
				}
				return HitTestResultBehavior.Stop;
			}
			return base.MouseAction(v, args, mousePosition, map, ref handled);
		}
		ObjectBase objectBase = Under(v);
		string text = ((objectBase != null && objectBase._taskforce != Globals._playerTaskforce && Util.IsShip(objectBase)) ? "attackunit" : "attacking");
		if (CursorName != text)
		{
			CursorName = text;
		}
		return base.MouseAction(v, args, mousePosition, map, ref handled);
	}

	public override bool KeyAction(KeyEventArgs args)
	{
		if (args.Key == Key.Escape)
		{
			_manager.PopState<BoardPickState>();
			return true;
		}
		return false;
	}
}
