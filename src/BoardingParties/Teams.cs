using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>Modern boarding teams: who has one, who may be boarded, and the boardings under way.</summary>
internal static class Teams
{
	private static readonly List<TeamJob> Active = new List<TeamJob>();

	/// <summary>men a carrier has used up; a helicopter takes a new team when it lands</summary>
	private static readonly Dictionary<ObjectBase, int> Gone = new Dictionary<ObjectBase, int>();

	public const int MinSeats = 8;

	public static IEnumerable<TeamJob> All => Active;

	public static void Reset()
	{
		foreach (TeamJob j in Active)
		{
			TeamVisuals.Stop(j);
		}
		Active.Clear();
		Gone.Clear();
		Decks.Reset();
		MissionLink.Reset();
		TeamVisuals.Reset();
		Boats.Reset();
		Colours.Reset();
		Haven.Reset();
	}

	/// <summary>Too small to lower a boat: she goes alongside herself and her men climb from her own deck.</summary>
	public static bool Fast(ObjectBase o)
	{
		float t = o is Vessel ? Util.Displacement(o) : 0f;
		return t >= Crews.Smallest && t < Crews.Fast;
	}

	/// <summary>Men of another side are already going aboard this ship, or fighting on her.</summary>
	public static bool Contested(ObjectBase target, Taskforce side)
	{
		foreach (TeamJob j in Active)
		{
			if (j.Target == target && j.Side != side && j.Phase >= TeamPhase.RunIn && j.Phase != TeamPhase.Done)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>The boarding that still holds this helicopter or ship, or null.</summary>
	public static TeamJob Of(ObjectBase o)
	{
		foreach (TeamJob j in Active)
		{
			if (j.Carrier == o && j.HoldsCarrier)
			{
				return j;
			}
		}
		return null;
	}

	public static TeamJob On(ObjectBase target)
	{
		foreach (TeamJob j in Active)
		{
			if (j.Target == target && j.Phase != TeamPhase.Done)
			{
				return j;
			}
		}
		return null;
	}

	public static void Spend(ObjectBase o, int men)
	{
		if ((object)o != null && men > 0)
		{
			Gone.TryGetValue(o, out int g);
			Gone[o] = g + men;
		}
	}

	/// <summary>The team comes back to its ship.</summary>
	public static void Rejoin(ObjectBase o, int men)
	{
		if (Util.Alive(o) && o is Vessel && men > 0 && Gone.TryGetValue(o, out int g))
		{
			Gone[o] = Math.Max(0, g - men);
		}
	}

	/// <summary>Men this helicopter or ship can send now.</summary>
	public static int Aboard(ObjectBase o)
	{
		if ((object)o == null || o == null || o._obp == null)
		{
			return 0;
		}
		int men = 0;
		if (o is Helicopter)
		{
			int seats = o._obp._transportCapacity;
			try
			{
				seats -= o._obp.CurrentTransportedOnBoard.Value;
			}
			catch
			{
			}
			men = seats >= MinSeats ? Math.Min(seats, Plugin.HeloTeam.Value) : 0;
		}
		else if (o is Vessel && !Util.IsProp(o))
		{
			Party party = Parties.Of(o);
			if (party.Hooks)
			{
				return 0;
			}
			int pirates = party.Prize ? 0 : MissionLink.Pirates(o);
			if (pirates > 0)
			{
				Gone.TryGetValue(o, out int away);
				return Util.Integrity(o) >= 0f && Util.Integrity(o) < 40f || pirates - away < 4 ? 0 : pirates - away;
			}
			if (party.Declared)
			{
				return party.Prize ? 0 : Math.Min(party.Men, 30);
			}
			if (Util.Unarmed(o) || Util.Kind(o) == ShipKind.Carrier || Util.Integrity(o) >= 0f && Util.Integrity(o) < 40f)
			{
				return 0;
			}
			men = Crews.BoatTeam(Util.Displacement(o), Parties.Crew(o));
		}
		if (Gone.TryGetValue(o, out int g))
		{
			men -= g;
		}
		return men >= 4 ? men : 0;
	}

	/// <summary>Why this target cannot be boarded by this carrier, or null. final: the conditions of the moment too (speed, sea).</summary>
	public static string Refuse(ObjectBase carrier, ObjectBase target, bool final)
	{
		if (!Util.Alive(target) || target == carrier)
		{
			return "not possible";
		}
		if (target is Submarine)
		{
			return "a submarine cannot be boarded";
		}
		if (!(target is Vessel) || Util.IsProp(target))
		{
			return "only ships can be boarded";
		}
		bool contested = Contested(target, carrier._taskforce);
		if (target._taskforce == carrier._taskforce && !contested)
		{
			return "that ship is ours";
		}
		foreach (TeamJob j in Active)
		{
			if (j.Target == target && j.Carrier != carrier && j.Side == carrier._taskforce && j.Phase != TeamPhase.Done)
			{
				return "another team is already on its way to her";
			}
		}
		if (final && contested)
		{
			return "there are others aboard her: it has to be decided first";
		}
		if (Jobs.IsBeingBoarded(target) || Jobs.BoardingTarget(target) != null)
		{
			return "she is lashed alongside another ship";
		}
		if (!final)
		{
			return null;
		}
		bool air = carrier is Helicopter;
		int sea = 0;
		try
		{
			sea = Singleton<SeaPower.Environment>.Instance.SeaState;
		}
		catch
		{
		}
		if (Fast(carrier) && sea > Plugin.CraftMaxSea.Value)
		{
			return $"sea state {sea} is too high for a craft of her size to lie alongside";
		}
		if (sea > (air ? Plugin.HeloMaxSea.Value : Plugin.BoatMaxSea.Value))
		{
			return air ? $"sea state {sea} is too high to hover over her deck" : $"sea state {sea} is too high for the boat";
		}
		float max = air ? Plugin.HeloMaxKnots.Value : Plugin.BoatMaxKnots.Value;
		if (target._velocityInKnots > max)
		{
			return $"she makes {target._velocityInKnots:0} knots, more than {max:0}";
		}
		if (!air)
		{
			float side = Decks.Of(target).Freeboard;
			if (side > Plugin.BoatMaxFreeboard.Value)
			{
				return $"her side is {side:0} m high, too much for a ladder: only a helicopter can do it";
			}
		}
		return null;
	}

	/// <summary>null when the order is accepted, else the reason.</summary>
	public static string Start(ObjectBase carrier, ObjectBase target)
	{
		if (!Util.Alive(carrier))
		{
			return "not possible";
		}
		if (carrier is Helicopter h && (!h._isInFlight || !h.HasControl))
		{
			return "the helicopter must be in the air";
		}
		int men = Aboard(carrier);
		if (men <= 0)
		{
			return "no boarding team aboard";
		}
		string no = Refuse(carrier, target, final: false);
		if (no != null)
		{
			return no;
		}
		if (carrier is Vessel)
		{
			// what will not change is said at once, not after half an hour's chase
			float side = Decks.Of(target).Freeboard;
			if (side > Plugin.BoatMaxFreeboard.Value)
			{
				return $"her side is {side:0} m high, too much for a ladder: only a helicopter can do it";
			}
		}
		Cancel(carrier, "new boarding order");
		try
		{
			carrier.CeaseFire(report: false, clearOrder: true, formationCheck: false, stopJamming: false, airFormationCheck: false);
		}
		catch
		{
		}
		try
		{
			carrier.Formation?.DetachUnit(carrier);
		}
		catch
		{
		}
		Active.Add(new TeamJob(carrier, target, men));
		Plugin.Log($"Team order: {Util.Name(carrier)} -> {Util.Name(target)}, {men} men, {Util.DistanceM(carrier, target):0} m");
		return null;
	}

	/// <summary>Only a team that nobody has landed yet can be called back.</summary>
	public static void Cancel(ObjectBase carrier, string why)
	{
		TeamJob j = Of(carrier);
		if (j != null && j.Landed == 0)
		{
			j.End(why, 0);
		}
	}

	public static bool Involved(ObjectBase o)
	{
		foreach (TeamJob j in Active)
		{
			if (j.Flying && (j.Carrier == o || j.Target == o))
			{
				return true;
			}
		}
		return false;
	}

	public static void Fly(Helicopter h, float dt)
	{
		for (int i = 0; i < Active.Count; i++)
		{
			if (Active[i].Flying && Active[i].Carrier == h)
			{
				Active[i].Fly(dt);
				return;
			}
		}
	}

	private static float _slow;

	public static void Tick(float dt)
	{
		for (int i = Active.Count - 1; i >= 0; i--)
		{
			TeamJob j = Active[i];
			try
			{
				j.Tick(dt);
			}
			catch (Exception ex)
			{
				Plugin.Log("Team: " + ex);
				j.End("error", 0);
			}
			if (j.Phase == TeamPhase.Done)
			{
				Active.RemoveAt(i);
			}
		}
		_slow += dt;
		if (_slow > 5f)
		{
			_slow = 0f;
			List<ObjectBase> back = null;
			foreach (ObjectBase o in Gone.Keys)
			{
				if (o == null || o is Helicopter h && !h._isInFlight)
				{
					(back ??= new List<ObjectBase>()).Add(o);
				}
			}
			if (back != null)
			{
				foreach (ObjectBase o in back)
				{
					Gone.Remove(o);
				}
			}
		}
	}
}
