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

internal static class Jobs
{
	private static readonly Dictionary<ObjectBase, BoardJob> Active = new Dictionary<ObjectBase, BoardJob>();

	private static readonly System.Random Rnd2 = new System.Random();

	public static IEnumerable<BoardJob> All => Active.Values;

	internal static void Prisoners(ObjectBase struck)
	{
		foreach (BoardJob item in new List<BoardJob>(Active.Values))
		{
			if (!(item.Boarder != struck) && item.Phase != Phase.Done)
			{
				item.Say($"{Util.Name(struck)} has struck: her {item.Attackers} boarders aboard {Util.Name(item.Target)} throw down their arms.", both: true);
				Plugin.Log($"Prisoners: {item.Attackers} boarders of {Util.Name(struck)} on {Util.Name(item.Target)}");
				item.Attackers = 0;
				item.End("her ship struck", lost: true);
			}
		}
	}

	public static int AwayFrom(ObjectBase o)
	{
		int num = 0;
		foreach (BoardJob value in Active.Values)
		{
			if (value.Boarder == o && value.Phase == Phase.Fighting)
			{
				num += value.Attackers;
			}
		}
		return num;
	}

	public static void Reset()
	{
		Active.Clear();
	}

	public static BoardJob Of(ObjectBase o)
	{
		if (!(o != null) || !Active.TryGetValue(o, out var value) || value.Phase == Phase.Done)
		{
			return null;
		}
		return value;
	}

	/// <summary>true when a boarding party is alongside her (hooks fast or fighting)</summary>
	public static bool IsBeingBoarded(ObjectBase o)
	{
		if (o == null)
		{
			return false;
		}
		foreach (BoardJob value in Active.Values)
		{
			if (value.Phase != Phase.Done && value.Phase >= Phase.Hauling && value.Target == o)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Another ship already fast to the target on the same side, where this one would have to lie; or null.</summary>
	public static BoardJob Alongside(ObjectBase target, HaulPath path, BoardJob except)
	{
		foreach (BoardJob value in Active.Values)
		{
			HaulPath other = (value != except && value.Target == target) ? value.Path : null;
			if (other != null && other.Side == path.Side && other.FromZ < path.ToZ && path.FromZ < other.ToZ)
			{
				return value;
			}
		}
		return null;
	}

	/// <summary>the ship she is boarding (hooks fast or fighting), or null</summary>
	public static ObjectBase BoardingTarget(ObjectBase o)
	{
		BoardJob boardJob = Of(o);
		if (boardJob == null || boardJob.Phase < Phase.Hauling)
		{
			return null;
		}
		return boardJob.Target;
	}

	public static bool Involved(ObjectBase o)
	{
		if (o == null)
		{
			return false;
		}
		foreach (BoardJob value in Active.Values)
		{
			if (value.Phase != Phase.Done && (value.Boarder == o || (value.Target == o && value.Phase >= Phase.Hauling)))
			{
				return true;
			}
		}
		return false;
	}

	public static string Start(ObjectBase boarder, ObjectBase target, Style style)
	{
		if (!Util.Alive(boarder) || !Util.Alive(target))
		{
			return "not possible";
		}
		if (!Util.IsShip(boarder) || !Util.IsShip(target))
		{
			return "only ships can board ships";
		}
		if (boarder == target)
		{
			return "not possible";
		}
		Party party = Parties.Of(boarder);
		if (party.Men <= 0)
		{
			return "no boarding party aboard";
		}
		if (target._taskforce == boarder._taskforce)
		{
			return "that ship is ours";
		}
		foreach (BoardJob value in Active.Values)
		{
			if (value.Phase != Phase.Done && value.Target == boarder && value.Phase >= Phase.Hauling)
			{
				return "she is being boarded herself: all hands repel boarders";
			}
		}
		ObjectBase busy = BoardingTarget(target);
		if (busy != null)
		{
			return "she is boarding " + Util.Name(busy) + ": her people are on the other side";
		}
		Cancel(boarder, "new boarding order");
		BoardJob boardJob = new BoardJob
		{
			Boarder = boarder,
			Target = target,
			Style = style,
			Start = GameTime.missionElapsedTime,
			PartyName = party.Name
		};
		float num = Util.GapM(boarder, target);
		if (style != Style.Grapple && num <= Plugin.GrappleRangeM.Value && target._velocityInKnots <= Plugin.MaxGrappleKnots.Value)
		{
			if (Ramming.IsRamming(boarder))
			{
				Ramming.Cancel(boarder);
			}
			Active[boarder] = boardJob;
			Plugin.Log($"Boarding order: {Util.Name(boarder)} -> {Util.Name(target)} ({style}), {party.Men} {party.Name}: already {num:0} m apart, grappling at once");
			boardJob.GrappleNow();
			return null;
		}
		switch (style)
		{
		case Style.Grapple:
			Active[boarder] = boardJob;
			Plugin.Log($"Boarding order: {Util.Name(boarder)} -> {Util.Name(target)} (grapples), {num:0} m of water, {party.Men} {party.Name}");
			if (num <= Plugin.GrappleThrowM.Value)
			{
				boardJob._nextThrow = 0.0;
			}
			else
			{
				boardJob.Say($"Grappling hooks ready: closing {Util.Name(target)} ({num:0} m of water, the hooks reach {Plugin.GrappleThrowM.Value:0} m).", both: true);
			}
			return null;
		case Style.Ram:
			if (!Ramming.Available)
			{
				return "Ramming & Collisions is not installed";
			}
			if (!Ramming.Ram(boarder, target))
			{
				return "cannot ram that ship";
			}
			boardJob.Phase = Phase.Ramming;
			break;
		}
		Active[boarder] = boardJob;
		Plugin.Log($"Boarding order: {Util.Name(boarder)} -> {Util.Name(target)} ({style}), {party.Men} {party.Name}");
		return null;
	}

	public static void Cancel(ObjectBase boarder, string why)
	{
		Of(boarder)?.End(why, lost: false);
	}

	public static void Tick(float dt)
	{
		List<ObjectBase> list = new List<ObjectBase>();
		double missionElapsedTime = GameTime.missionElapsedTime;
		foreach (KeyValuePair<ObjectBase, BoardJob> item in Active)
		{
			if (item.Value.Phase == Phase.Done)
			{
				list.Add(item.Key);
				continue;
			}
			try
			{
				item.Value.Tick(dt, missionElapsedTime);
			}
			catch (Exception ex)
			{
				Plugin.Log("Job: " + ex);
				item.Value.End("error", lost: false);
			}
		}
		foreach (ObjectBase item2 in list)
		{
			Active.Remove(item2);
		}
	}

	public static void LateHold()
	{
		foreach (BoardJob value in Active.Values)
		{
			if (value.Phase == Phase.Hauling || value.Phase == Phase.Fighting)
			{
				try
				{
					value.Tick(0f, GameTime.missionElapsedTime);
				}
				catch
				{
				}
			}
		}
	}
}
