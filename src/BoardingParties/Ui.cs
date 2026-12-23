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

/// <summary>The boarding team of modern ships and helicopters, shown among their weapons. No ini file of theirs is touched.</summary>
internal static class Ui
{
	private static readonly List<WeakReference<WeaponEntry>> Entries = new List<WeakReference<WeaponEntry>>();

	private static readonly ConditionalWeakTable<WeaponEntry, ObjectBase> Owners = new ConditionalWeakTable<WeaponEntry, ObjectBase>();

	private static readonly FieldInfo NameField = AccessTools.Field(typeof(WeaponEntry), "<Name>k__BackingField");

	public static void Install(Harmony h)
	{
		try
		{
			h.Patch(AccessTools.Method(typeof(ObjectEffectorsViewModel), "CreateWeaponsMenuItems"), postfix: new HarmonyMethod(typeof(Ui), nameof(EntriesPost)));
			Plugin.Log("UI: boarding team added to the weapons of helicopters and modern ships");
		}
		catch (Exception ex)
		{
			Plugin.Log("UI: " + ex.Message);
		}
	}

	private static void EntriesPost(ObjectEffectorsViewModel __instance, ObjectBase objectBase, bool isWaypointEdit)
	{
		try
		{
			if (isWaypointEdit || !Plugin.Enabled.Value || objectBase == null || !objectBase.IsPlayerObject)
			{
				return;
			}
			int men = Teams.Aboard(objectBase);
			if (men <= 0)
			{
				return;
			}
			ObjectBase o = objectBase;
			WeaponEntry entry = new WeaponEntry(o, BaseSystem.SystemType.Generic)
			{
				Label = "Boarding team",
				AmmoAmount = men,
				Command = new DelegateCommand((object _) => Click(o))
			};
			NameField?.SetValue(entry, "Boarding team");
			__instance.WeaponEntries.Add(entry);
			Entries.Add(new WeakReference<WeaponEntry>(entry));
			Owners.Add(entry, o);
		}
		catch (Exception ex)
		{
			Plugin.Log("Weapon list: " + ex.Message);
		}
	}

	/// <summary>keeps the number of men in the list right</summary>
	public static void Refresh()
	{
		for (int i = Entries.Count - 1; i >= 0; i--)
		{
			if (!Entries[i].TryGetTarget(out WeaponEntry e) || !Owners.TryGetValue(e, out ObjectBase o) || o == null)
			{
				Entries.RemoveAt(i);
				continue;
			}
			int men = Teams.Aboard(o);
			if (e.AmmoAmount != men)
			{
				e.AmmoAmount = men;
			}
			string label = Teams.Of(o) != null && Teams.Of(o).Landed == 0 ? "Recall boarding team" : "Boarding team";
			if (!Equals(e.Label, label))
			{
				e.Label = label;
			}
		}
	}

	private static void Click(ObjectBase o)
	{
		try
		{
			TeamJob j = Teams.Of(o);
			if (j != null)
			{
				if (j.Landed == 0)
				{
					Teams.Cancel(o, "recalled");
					Util.Alert(o, "The boarding team is called back.");
				}
				else
				{
					Util.Alert(o, "The boarding team is already going aboard.");
				}
				return;
			}
			if (Teams.Aboard(o) <= 0)
			{
				Util.Alert(o, o is Helicopter ? "No boarding team in this helicopter: it takes a new one when it lands." : "No boarding team left aboard.");
				return;
			}
			if (BoardPickState.Start(target =>
			{
				string no = target == null ? "no ship under the cursor" : Teams.Start(o, target);
				Util.Alert(o, no != null ? "Boarding: " + no + "." : "Boarding team ordered to " + Util.Name(target) + ".");
			}))
			{
				Util.Alert(o, "Boarding: right-click the ship to board (Esc to cancel).");
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Click: " + ex.Message);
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
