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

internal static class Colours
{
	private static readonly List<(ObjectBase prize, ObjectBase captor, float at)> Pending = new List<(ObjectBase, ObjectBase, float)>();

	public static void Hoist(ObjectBase prize, ObjectBase captor)
	{
		Apply(prize, captor);
		Pending.Add((prize, captor, Time.unscaledTime + 2f));
	}

	private static readonly List<(ObjectBase prize, string nation, float at)> PendingNation = new List<(ObjectBase, string, float)>();

	/// <summary>The flag of a nation, for a captor that flies none of its own (a helicopter): the same flags the missions use.</summary>
	public static void HoistNation(ObjectBase prize, string nation)
	{
		ApplyNation(prize, nation);
		PendingNation.Add((prize, nation, Time.unscaledTime + 2f));
	}

	private static void ApplyNation(ObjectBase prize, string nation)
	{
		try
		{
			GameObject flag = Flag(prize);
			if (flag == null)
			{
				return;
			}
			UnityEngine.Texture texture = null;
			if (!string.IsNullOrEmpty(nation) && UI_Parameters._nationToMilitaryMastFlagDictionary.TryGetValue(nation.ToLower(), out var name))
			{
				texture = Singleton<ResourceLoader>.Instance.getTextureResource("ships/materials/textures/" + name.Trim());
			}
			if (texture == null)
			{
				// no such flag in the game: she hauls hers down
				flag.SetActive(value: false);
				return;
			}
			foreach (UnityEngine.Renderer r in flag.GetComponentsInChildren<UnityEngine.Renderer>(includeInactive: true))
			{
				r.material.SetTexture("_MainTex", texture);
			}
			flag.SetActive(value: true);
		}
		catch (Exception ex)
		{
			Plugin.Log("colours: " + ex.Message);
		}
	}

	public static void Tick()
	{
		for (int i = PendingNation.Count - 1; i >= 0; i--)
		{
			if (Time.unscaledTime >= PendingNation[i].at)
			{
				var p = PendingNation[i];
				PendingNation.RemoveAt(i);
				if (p.prize != null)
				{
					ApplyNation(p.prize, p.nation);
				}
			}
		}
		for (int num = Pending.Count - 1; num >= 0; num--)
		{
			if (Time.unscaledTime >= Pending[num].at)
			{
				(ObjectBase, ObjectBase, float) tuple = Pending[num];
				Pending.RemoveAt(num);
				Apply(tuple.Item1, tuple.Item2);
			}
		}
	}

	private static GameObject Flag(ObjectBase o)
	{
		try
		{
			IniHandler ini = string.IsNullOrEmpty(o?._obp?._variantsFile) ? null : Utils.openIniFile(o._obp._variantsFolder, o._obp._variantsFile, logErrors: false);
			string key = ini?.readValue("General", "NationFlagReference", "", performLogging: false);
			if (!string.IsNullOrEmpty(key) && o._obp._objectsDictionary.TryGetValue(key, out var named) && named != null)
			{
				return named;
			}
			if (o != null && o._obp != null && o._obp._objectsDictionary.TryGetValue("Flag1", out var value))
			{
				return value;
			}
		}
		catch
		{
		}
		return null;
	}

	private static void Apply(ObjectBase prize, ObjectBase captor)
	{
		try
		{
			GameObject gameObject = Flag(prize);
			if (gameObject == null)
			{
				return;
			}
			GameObject gameObject2 = Flag(captor);
			UnityEngine.Renderer renderer = null;
			UnityEngine.Renderer[] componentsInChildren;
			if (gameObject2 != null)
			{
				componentsInChildren = gameObject2.GetComponentsInChildren<UnityEngine.Renderer>(includeInactive: true);
				int num = 0;
				if (num < componentsInChildren.Length)
				{
					renderer = componentsInChildren[num];
				}
			}
			if (renderer == null)
			{
				gameObject.SetActive(value: false);
				return;
			}
			componentsInChildren = gameObject.GetComponentsInChildren<UnityEngine.Renderer>(includeInactive: true);
			for (int num = 0; num < componentsInChildren.Length; num++)
			{
				componentsInChildren[num].sharedMaterials = renderer.sharedMaterials;
			}
			gameObject.SetActive(value: true);
		}
		catch (Exception ex)
		{
			Plugin.Log("colours: " + ex.Message);
		}
	}
}
