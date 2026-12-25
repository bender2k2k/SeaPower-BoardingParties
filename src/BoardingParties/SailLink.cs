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

internal static class SailLink
{
	private static bool _looked;

	private static IDictionary _ships;

	private static PropertyInfo _alive;

	private static PropertyInfo _complement;

	private static PropertyInfo _hands;

	private static MethodInfo _crewHit;

	private static MethodInfo _detach;

	private static MethodInfo _rejoin;

	private static MethodInfo _prize;

	private static PropertyInfo _hasSweeps;

	private static FieldInfo _engineOn;

	private static MethodInfo _toggleEngine;

	private static FieldInfo _prof;

	private static FieldInfo _mastPos;

	private static void Look()
	{
		if (_looked && _ships != null)
		{
			return;
		}
		_looked = true;
		Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
		foreach (Assembly assembly in assemblies)
		{
			Type type = assembly.GetType("Sail.Runner");
			if (!(type == null))
			{
				_ships = type.GetField("Ships", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as IDictionary;
				Type type2 = assembly.GetType("Sail.SailShip");
				_alive = type2?.GetProperty("Alive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_complement = type2?.GetProperty("Complement", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_hands = type2?.GetProperty("Hands", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_crewHit = type2?.GetMethod("CrewHit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_detach = type2?.GetMethod("Detach", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_rejoin = type2?.GetMethod("Rejoin", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_prize = type2?.GetMethod("SetPrizeCrew", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_hasSweeps = type2?.GetProperty("HasSweeps", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_engineOn = type2?.GetField("EngineOn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_toggleEngine = type2?.GetMethod("ToggleEngine", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_prof = type2?.GetField("P", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				_mastPos = _prof?.FieldType.GetField("MastPos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				Plugin.Log($"Sailing found: crew link {_alive != null && _detach != null}");
				break;
			}
		}
	}

	private static object Of(ObjectBase o)
	{
		Look();
		try
		{
			return (_ships != null && o != null && _ships.Contains(o)) ? _ships[o] : null;
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Her men are counted by Sailing and fight as a crew. Not on a galley: there the marines of her file fight, the rowers do not.</summary>
	public static bool HasCrew(ObjectBase o)
	{
		if (Of(o) != null && !Galley(o))
		{
			return _alive != null;
		}
		return false;
	}

	private static PropertyInfo _galley;

	private static bool Galley(ObjectBase o)
	{
		object obj = Of(o);
		try
		{
			_galley ??= obj.GetType().GetProperty("IsGalley", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			return _galley != null && (bool)_galley.GetValue(obj);
		}
		catch
		{
			return false;
		}
	}

	public static int Alive(ObjectBase o)
	{
		object obj = Of(o);
		try
		{
			return (obj != null) ? ((int)_alive.GetValue(obj)) : 0;
		}
		catch
		{
			return 0;
		}
	}

	public static int Complement(ObjectBase o)
	{
		object obj = Of(o);
		try
		{
			return (obj != null) ? ((int)_complement.GetValue(obj)) : 0;
		}
		catch
		{
			return 0;
		}
	}

	public static void Down(ObjectBase o, int men, string what)
	{
		object obj = Of(o);
		if (obj != null && men > 0)
		{
			try
			{
				_crewHit.Invoke(obj, new object[2] { men, what });
			}
			catch
			{
			}
		}
	}

	public static void Detach(ObjectBase o, int men)
	{
		object obj = Of(o);
		if (obj != null && men > 0)
		{
			try
			{
				_detach.Invoke(obj, new object[1] { men });
			}
			catch
			{
			}
		}
	}

	public static void Rejoin(ObjectBase o, int men)
	{
		object obj = Of(o);
		if (obj != null && men > 0)
		{
			try
			{
				_rejoin.Invoke(obj, new object[1] { men });
			}
			catch
			{
			}
		}
	}

	/// <summary>A sailing vessel that is rowing takes her sweeps in before she lies alongside.</summary>
	public static void InSweeps(ObjectBase o)
	{
		object obj = Of(o);
		// a galley boats her oars by herself (Galleys)
		if (obj == null || Galley(o) || _hasSweeps == null || _engineOn == null || _toggleEngine == null)
		{
			return;
		}
		try
		{
			if ((bool)_hasSweeps.GetValue(obj) && (bool)_engineOn.GetValue(obj))
			{
				_toggleEngine.Invoke(obj, null);
			}
		}
		catch
		{
		}
	}

	public static void Prize(ObjectBase o, int men, string why)
	{
		object obj = Of(o);
		if (obj != null)
		{
			try
			{
				_prize.Invoke(obj, new object[2] { men, why });
			}
			catch
			{
			}
		}
	}

	public static Vector3[] Tops(ObjectBase o)
	{
		object obj = Of(o);
		try
		{
			if (obj == null || _mastPos == null)
			{
				return new Vector3[0];
			}
			IDictionary obj2 = _mastPos.GetValue(_prof.GetValue(obj)) as IDictionary;
			List<Vector3> list = new List<Vector3>();
			foreach (DictionaryEntry item in obj2)
			{
				Vector2 vector = (Vector2)item.Value;
				if (!((string)item.Key).StartsWith("bow"))
				{
					list.Add(new Vector3(0f, vector.y * 0.45f, vector.x));
				}
			}
			return list.ToArray();
		}
		catch
		{
			return new Vector3[0];
		}
	}
}
