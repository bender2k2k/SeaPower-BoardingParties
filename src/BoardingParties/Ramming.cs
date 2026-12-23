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

internal static class Ramming
{
	private static bool _looked;

	private static MethodInfo _ram;

	private static MethodInfo _is;

	private static MethodInfo _cancel;

	private static MethodInfo _suspend;

	public static bool Available
	{
		get
		{
			Look();
			return _ram != null;
		}
	}

	private static void Look()
	{
		if (_looked)
		{
			return;
		}
		_looked = true;
		try
		{
			Type type = null;
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				type = assemblies[i].GetType("RammingCollisions.RamApi");
				if (type != null)
				{
					break;
				}
			}
			if (!(type == null))
			{
				_ram = type.GetMethod("Ram");
				_is = type.GetMethod("IsRamming");
				_cancel = type.GetMethod("Cancel");
				_suspend = type.GetMethod("SuspendCollision");
				Plugin.Log("Ramming & Collisions found: boarding by ramming available");
				if (_suspend == null)
				{
					Plugin.Log("Ramming & Collisions is older than 1.1.5: grappled ships may still be pushed apart by the collisions");
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("RamApi: " + ex.Message);
		}
	}

	public static bool Ram(ObjectBase a, ObjectBase b)
	{
		Look();
		try
		{
			return _ram != null && (bool)_ram.Invoke(null, new object[2] { a, b });
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Ships made fast to each other do not collide: renewed once a second while the hooks hold.</summary>
	public static void Fend(ObjectBase a, ObjectBase b, float dt, ref float clock)
	{
		clock -= dt;
		if (clock <= 0f)
		{
			clock = 1f;
			Suspend(a, b, 5f);
		}
	}

	/// <summary>The hooks are let go: time to drift apart before the hulls can collide again.</summary>
	public static void PartCompany(ObjectBase a, ObjectBase b)
	{
		Suspend(a, b, 15f);
	}

	private static void Suspend(ObjectBase a, ObjectBase b, float seconds)
	{
		Look();
		try
		{
			_suspend?.Invoke(null, new object[3] { a, b, seconds });
		}
		catch
		{
		}
	}

	public static bool IsRamming(ObjectBase a)
	{
		Look();
		try
		{
			return _is != null && (bool)_is.Invoke(null, new object[1] { a });
		}
		catch
		{
			return false;
		}
	}

	public static void Cancel(ObjectBase a)
	{
		Look();
		try
		{
			_cancel?.Invoke(null, new object[1] { a });
		}
		catch
		{
		}
	}
}
