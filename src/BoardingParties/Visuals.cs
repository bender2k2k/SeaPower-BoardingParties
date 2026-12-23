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

internal static class Visuals
{
	private class Show
	{
		public BoardJob J;

		public List<UnityEngine.Transform> Men = new List<UnityEngine.Transform>();

		public List<Vector3> Home = new List<Vector3>();

		public List<float> Phase = new List<float>();

		public float Clock;

		public float Shot;

		public int Start;

		public Vector3[] TopsB;

		public Vector3[] TopsT;

		public float DeckY;
	}

	private static readonly Dictionary<BoardJob, Show> Shows = new Dictionary<BoardJob, Show>();

	private static readonly System.Random R = new System.Random();

	private static SeaPower.Effect _flash;

	private static IniHandler _ini;

	private static GameObject _host;

	public static void Reset()
	{
		foreach (Show value in Shows.Values)
		{
			Clear(value);
		}
		Shows.Clear();
	}

	public static void Start(BoardJob j)
	{
		try
		{
			if (!Shows.ContainsKey(j))
			{
				Show show = new Show
				{
					J = j,
					Start = Math.Max(1, j.Attackers)
				};
				show.TopsB = SailLink.Tops(j.Boarder);
				show.TopsT = SailLink.Tops(j.Target);
				UnityEngine.Transform transform = j.Target.transform;
				Material material = CrewMaterial(j.Boarder.transform);
				show.DeckY = DeckHeight(transform);
				Vector2 vector = Util.SizeM(j.Target);
				int num = Mathf.Clamp(j.Attackers / 10, 4, 30);
				for (int i = 0; i < num; i++)
				{
					GameObject gameObject = Man(material, i);
					gameObject.transform.SetParent(transform, worldPositionStays: false);
					float z = (float)(R.NextDouble() - 0.6) * vector.x * 0.55f;
					Vector3 vector2 = new Vector3((float)(R.NextDouble() - 0.5) * vector.y * 0.6f, show.DeckY + 0.9f, z) * Util.M2U;
					gameObject.transform.localPosition = vector2;
					show.Men.Add(gameObject.transform);
					show.Home.Add(vector2);
					show.Phase.Add((float)R.NextDouble() * 6.28f);
				}
				_ini = j.Target._obp?.Simple?._ini ?? j.Boarder._obp?.Simple?._ini;
				Shows[j] = show;
				Plugin.Log(string.Format("Boarding seen: {0} figures on {1}, deck {2:0.0} m, material {3}", show.Men.Count, Util.Name(j.Target), show.DeckY, (material == null) ? "none" : material.name));
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Visuals start: " + ex.Message);
		}
	}

	public static void Stop(BoardJob j)
	{
		if (Shows.TryGetValue(j, out var value))
		{
			Clear(value);
			Shows.Remove(j);
		}
	}

	private static void Clear(Show s)
	{
		foreach (UnityEngine.Transform man in s.Men)
		{
			try
			{
				if (man != null)
				{
					UnityEngine.Object.Destroy(man.gameObject);
				}
			}
			catch
			{
			}
		}
		s.Men.Clear();
	}

	public static void Tick(float dt)
	{
		if (Shows.Count == 0 || dt <= 0f)
		{
			return;
		}
		foreach (Show value in Shows.Values)
		{
			try
			{
				if (value.J.Phase != Phase.Fighting)
				{
					continue;
				}
				value.Clock += dt;
				int num = Mathf.CeilToInt((float)value.Men.Count * Mathf.Clamp01((float)value.J.Attackers / (float)value.Start));
				for (int i = 0; i < value.Men.Count; i++)
				{
					UnityEngine.Transform transform = value.Men[i];
					if (transform == null)
					{
						continue;
					}
					if (i >= num)
					{
						if (transform.gameObject.activeSelf)
						{
							transform.gameObject.SetActive(value: false);
						}
					}
					else
					{
						float num2 = value.Phase[i] + value.Clock * 2.2f;
						Vector3 vector = new Vector3(Mathf.Sin(num2) * 0.6f, Mathf.Abs(Mathf.Sin(num2 * 1.7f)) * 0.15f, Mathf.Cos(num2 * 0.8f) * 0.6f) * Util.M2U;
						transform.localPosition = value.Home[i] + vector;
						transform.localRotation = Quaternion.Euler(0f, value.Phase[i] * 57f + Mathf.Sin(num2) * 40f, 0f);
					}
				}
				value.Shot -= dt;
				if (!(value.Shot <= 0f))
				{
					continue;
				}
				value.Shot = 0.25f + (float)R.NextDouble() * 0.9f;
				UnityEngine.Transform transform2 = value.J.Target.transform;
				UnityEngine.Transform transform3 = value.J.Boarder.transform;
				double num3 = R.NextDouble();
				if (num3 < 0.35 && value.TopsB.Length != 0)
				{
					Flash(transform3.TransformPoint(value.TopsB[R.Next(value.TopsB.Length)] * Util.M2U));
				}
				else if (num3 < 0.55 && value.TopsT.Length != 0)
				{
					Flash(transform2.TransformPoint(value.TopsT[R.Next(value.TopsT.Length)] * Util.M2U));
				}
				else if (num > 0)
				{
					UnityEngine.Transform transform4 = value.Men[R.Next(num)];
					if (transform4 != null)
					{
						Flash(transform4.position + Vector3.up * 1.5f * Util.M2U);
					}
				}
			}
			catch
			{
			}
		}
	}

	private static void Flash(Vector3 pos)
	{
		try
		{
			if (_flash == null)
			{
				if (_ini == null)
				{
					return;
				}
				_flash = new SeaPower.Effect(_ini, "Particles", "BP_MusketFlash");
				string[] array = new string[2] { "effects/weapons/emitters/wp_gshg-762_burst", "effects/explosions/emitters/shell_hit_ground_small" };
				foreach (string text in array)
				{
					_flash._singleEffect = Singleton<ResourceLoader>.Instance.getGameObjectResource(text, suppressError: true);
					if (_flash._singleEffect != null)
					{
						Plugin.Log("Musket flash: " + text);
						break;
					}
				}
				_flash._isAvailable = _flash._singleEffect != null;
			}
			if (_flash._isAvailable)
			{
				Singleton<EffectsManager>.Instance.spawnEffect(new EffectParameters(_flash, pos, triggerCameraShake: true, 0.35f));
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Flash: " + ex.Message);
			if (_ini != null)
			{
				_flash = new SeaPower.Effect(_ini, "Particles", "BP_none_");
				_flash._isAvailable = false;
			}
		}
	}

	private static GameObject Man(Material mat, int i)
	{
		GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
		gameObject.name = "BP_Boarder_" + i;
		UnityEngine.Object.Destroy(gameObject.GetComponent<Collider>());
		gameObject.transform.localScale = new Vector3(0.45f, 0.75f, 0.32f) * Util.M2U;
		GameObject gameObject2 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
		UnityEngine.Object.Destroy(gameObject2.GetComponent<Collider>());
		gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
		gameObject2.transform.localPosition = new Vector3(0f, 1.15f, 0f);
		gameObject2.transform.localScale = new Vector3(0.5f, 0.3f, 0.7f);
		GameObject gameObject3 = GameObject.CreatePrimitive(PrimitiveType.Cube);
		UnityEngine.Object.Destroy(gameObject3.GetComponent<Collider>());
		gameObject3.transform.SetParent(gameObject.transform, worldPositionStays: false);
		gameObject3.transform.localPosition = new Vector3(0.45f, 0.35f, 0.9f);
		gameObject3.transform.localScale = new Vector3(0.08f, 0.05f, 1.6f);
		if (mat != null)
		{
			UnityEngine.Renderer[] componentsInChildren = gameObject.GetComponentsInChildren<UnityEngine.Renderer>();
			for (int j = 0; j < componentsInChildren.Length; j++)
			{
				componentsInChildren[j].sharedMaterial = mat;
			}
		}
		return gameObject;
	}

	private static Material CrewMaterial(UnityEngine.Transform root)
	{
		UnityEngine.Transform[] componentsInChildren = root.GetComponentsInChildren<UnityEngine.Transform>(includeInactive: true);
		foreach (UnityEngine.Transform transform in componentsInChildren)
		{
			if (transform.name.StartsWith("Crew_"))
			{
				UnityEngine.Renderer componentInChildren = transform.GetComponentInChildren<UnityEngine.Renderer>(includeInactive: true);
				if (componentInChildren != null && componentInChildren.sharedMaterial != null)
				{
					return componentInChildren.sharedMaterial;
				}
			}
		}
		UnityEngine.Renderer[] componentsInChildren2 = root.GetComponentsInChildren<UnityEngine.Renderer>(includeInactive: true);
		foreach (UnityEngine.Renderer renderer in componentsInChildren2)
		{
			if (renderer.sharedMaterial != null)
			{
				return renderer.sharedMaterial;
			}
		}
		return null;
	}

	private static float DeckHeight(UnityEngine.Transform root)
	{
		UnityEngine.Transform[] componentsInChildren = root.GetComponentsInChildren<UnityEngine.Transform>(includeInactive: true);
		foreach (UnityEngine.Transform transform in componentsInChildren)
		{
			if (transform.name.StartsWith("Crew_braces") || transform.name.StartsWith("Crew_helm"))
			{
				UnityEngine.Renderer componentInChildren = transform.GetComponentInChildren<UnityEngine.Renderer>(includeInactive: true);
				if (!(componentInChildren == null))
				{
					return root.InverseTransformPoint(componentInChildren.bounds.min).y * Util.U2M;
				}
			}
		}
		return 4f;
	}
}
