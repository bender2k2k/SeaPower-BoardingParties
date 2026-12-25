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

internal static class Util
{
	public const float Kn = 0.514444f;

	public static float M2U => 0.0148809375f;

	public static float U2M => 67.200066f;

	public static string Name(ObjectBase o)
	{
		try
		{
			string value = o.Name.Value;
			return string.IsNullOrEmpty(value) ? o.getUIDAndName() : value;
		}
		catch
		{
			return "?";
		}
	}

	public static float Integrity(ObjectBase o)
	{
		try
		{
			return (o.Compartments != null) ? o.Compartments.IntegrityPercentage : (-1f);
		}
		catch
		{
			return -1f;
		}
	}

	public static bool Sinking(ObjectBase o)
	{
		try
		{
			return o.Compartments != null && o.Compartments._isSinking;
		}
		catch
		{
			return false;
		}
	}

	public static bool Alive(ObjectBase o)
	{
		if (o != null && !o.IsDestroyed)
		{
			return !Sinking(o);
		}
		return false;
	}

	public static bool IsShip(ObjectBase o)
	{
		if (!(o is Vessel))
		{
			return o is Submarine;
		}
		return true;
	}

	public static bool IsCivilian(ObjectBase o)
	{
		try
		{
			return (o._taskforce != null && o._taskforce.IsCivilian) || o._obp._isCivilian;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Rafts, mines and scenery that the game keeps among the vessels.</summary>
	public static bool IsProp(ObjectBase o)
	{
		if (Boats.Is(o))
		{
			return true;
		}
		try
		{
			var roles = o._obp._unitRoles;
			return roles != null && (roles.Contains(ObjectBaseParameters.UnitRoles.Deco) || roles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft) || roles.Contains(ObjectBaseParameters.UnitRoles.SeaMine));
		}
		catch
		{
			return false;
		}
	}

	public static ShipKind Kind(ObjectBase o)
	{
		try
		{
			var roles = o._obp._unitRoles;
			bool Is(ObjectBaseParameters.UnitRoles r) => roles != null && roles.Contains(r);
			if (Is(ObjectBaseParameters.UnitRoles.Passenger))
			{
				return ShipKind.Passenger;
			}
			if (Is(ObjectBaseParameters.UnitRoles.SmallCivilian))
			{
				return ShipKind.SmallCivilian;
			}
			if (o._obp._isCivilian || Is(ObjectBaseParameters.UnitRoles.Merchant))
			{
				return ShipKind.Merchant;
			}
			if (Is(ObjectBaseParameters.UnitRoles.Carrier) || Is(ObjectBaseParameters.UnitRoles.CVS) || Is(ObjectBaseParameters.UnitRoles.CVL))
			{
				return Is(ObjectBaseParameters.UnitRoles.Landing) ? ShipKind.Landing : ShipKind.Carrier;
			}
			if (Is(ObjectBaseParameters.UnitRoles.RAS) || Is(ObjectBaseParameters.UnitRoles.Transport))
			{
				return ShipKind.Auxiliary;
			}
			if (Is(ObjectBaseParameters.UnitRoles.Landing))
			{
				return ShipKind.Landing;
			}
		}
		catch
		{
		}
		return ShipKind.Warship;
	}

	/// <summary>Merchantmen, passenger ships, fishing boats: people who do not fight as a crew.</summary>
	public static bool Unarmed(ObjectBase o)
	{
		ShipKind k = Kind(o);
		return k == ShipKind.Merchant || k == ShipKind.SmallCivilian || k == ShipKind.Passenger;
	}

	public static float DistanceM(ObjectBase a, ObjectBase b)
	{
		Vector3 d = a.transform.position - b.transform.position;
		d.y = 0f;
		return d.magnitude * U2M;
	}

	public static float Displacement(ObjectBase o)
	{
		try
		{
			if (o is Vessel { VP: not null } vessel)
			{
				return vessel.VP._displacement;
			}
			if (o is Submarine { SP: not null } submarine)
			{
				return submarine.SP._displacement;
			}
		}
		catch
		{
		}
		return 100f;
	}

	public static void Alert(ObjectBase o, string text)
	{
		try
		{
			Globals._mainGameViewModel?.RaiseAlert(o, text);
		}
		catch
		{
		}
	}

	public static Vector2 SizeM(ObjectBase o)
	{
		float num = 50f;
		float b = 8f;
		try
		{
			num = ((o._obp._length > 1f) ? o._obp._length : num);
			string text = (string.IsNullOrEmpty(o._obp._objectIniFolder) ? "vessels" : o._obp._objectIniFolder);
			IniHandler iniHandler = Utils.openIniFile("/" + text, "/" + o._obp._objectIniName + ".ini", logErrors: false);
			if (iniHandler != null)
			{
				b = iniHandler.readValue("General", "Beam", num * 0.12f, performLogging: false);
			}
		}
		catch
		{
		}
		return new Vector2(num, Mathf.Max(1f, b));
	}

	public static float GapM(ObjectBase a, ObjectBase b)
	{
		Vector2 size = SizeM(a) * M2U;
		Vector2 size2 = SizeM(b) * M2U;
		UnityEngine.Transform transform = a.transform;
		UnityEngine.Transform transform2 = b.transform;
		Vector2[] array = Corners(transform, size);
		Vector2[] array2 = Corners(transform2, size2);
		if (Overlap(array, array2))
		{
			return 0f;
		}
		float num = float.MaxValue;
		for (int i = 0; i < 4; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				num = Mathf.Min(num, SegSeg(array[i], array[(i + 1) % 4], array2[j], array2[(j + 1) % 4]));
			}
		}
		return num * U2M;
	}

	private static Vector2[] Corners(UnityEngine.Transform t, Vector2 size)
	{
		Vector3 forward = t.forward;
		forward.y = 0f;
		forward.Normalize();
		Vector3 vector = new Vector3(forward.z, 0f, 0f - forward.x);
		Vector2 vector2 = new Vector2(t.position.x, t.position.z);
		Vector2 vector3 = new Vector2(forward.x, forward.z) * (size.x * 0.5f);
		Vector2 vector4 = new Vector2(vector.x, vector.z) * (size.y * 0.5f);
		return new Vector2[4]
		{
			vector2 + vector3 + vector4,
			vector2 + vector3 - vector4,
			vector2 - vector3 - vector4,
			vector2 - vector3 + vector4
		};
	}

	private static bool Overlap(Vector2[] A, Vector2[] B)
	{
		Vector2[][] array = new Vector2[2][] { A, B };
		foreach (Vector2[] array2 in array)
		{
			for (int j = 0; j < 4; j++)
			{
				Vector2 vector = array2[(j + 1) % 4] - array2[j];
				Vector2 rhs = new Vector2(0f - vector.y, vector.x);
				float num = float.MaxValue;
				float num2 = float.MinValue;
				float num3 = float.MaxValue;
				float num4 = float.MinValue;
				Vector2[] array3 = A;
				for (int k = 0; k < array3.Length; k++)
				{
					float b = Vector2.Dot(array3[k], rhs);
					num = Mathf.Min(num, b);
					num2 = Mathf.Max(num2, b);
				}
				array3 = B;
				for (int k = 0; k < array3.Length; k++)
				{
					float b2 = Vector2.Dot(array3[k], rhs);
					num3 = Mathf.Min(num3, b2);
					num4 = Mathf.Max(num4, b2);
				}
				if (num2 < num3 || num4 < num)
				{
					return false;
				}
			}
		}
		return true;
	}

	private static float PointSeg(Vector2 p, Vector2 a, Vector2 b)
	{
		Vector2 vector = b - a;
		float num = Mathf.Clamp01(Vector2.Dot(p - a, vector) / Mathf.Max(1E-12f, vector.sqrMagnitude));
		return Vector2.Distance(p, a + vector * num);
	}

	private static float SegSeg(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
	{
		return Mathf.Min(Mathf.Min(PointSeg(a, c, d), PointSeg(b, c, d)), Mathf.Min(PointSeg(c, a, b), PointSeg(d, a, b)));
	}

	public static Vector3 Velocity(ObjectBase o)
	{
		Vector3 forward = o.transform.forward;
		forward.y = 0f;
		forward.Normalize();
		return forward * (o._velocityInKnots * 0.514444f * M2U);
	}
}
