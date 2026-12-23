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

[assembly: CompilationRelaxations(8)]
[assembly: RuntimeCompatibility(WrapNonExceptionThrows = true)]
[assembly: Debuggable(DebuggableAttribute.DebuggingModes.IgnoreSymbolStoreSequencePoints)]
[assembly: AssemblyVersion("0.0.0.0")]
namespace BoardingParties;

[ACPlugin("com.silvio.seapower.boarding", "Boarding Parties", "1.2.2", null, null)]
public class AnchorChainEntry : IAnchorChainMod
{
	public void TriggerEntryPoint()
	{
		Assembly self = typeof(Plugin).Assembly;
		AppDomain.CurrentDomain.AssemblyResolve += (object s, ResolveEventArgs a) => (!(new AssemblyName(a.Name).Name == self.GetName().Name)) ? null : self;
		GameObject managerObject = Chainloader.ManagerObject;
		if (managerObject == null)
		{
			UnityEngine.Debug.LogWarning("[Boarding Parties] BepInEx manager object not found; not started.");
		}
		else if (Chainloader.PluginInfos.ContainsKey("com.silvio.seapower.boarding") || (UnityEngine.Object)(object)managerObject.GetComponent<Plugin>() != null)
		{
			UnityEngine.Debug.LogWarning("[Boarding Parties] already loaded (a copy is also in BepInEx/plugins); keep only one copy.");
		}
		else
		{
			managerObject.AddComponent<Plugin>();
		}
	}
}
internal static class Colours
{
	private static readonly List<(ObjectBase prize, ObjectBase captor, float at)> Pending = new List<(ObjectBase, ObjectBase, float)>();

	public static void Hoist(ObjectBase prize, ObjectBase captor)
	{
		Apply(prize, captor);
		Pending.Add((prize, captor, Time.unscaledTime + 2f));
	}

	public static void Tick()
	{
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
internal enum Style
{
	Alongside,
	Ram,
	Grapple
}
internal enum Phase
{
	Approach,
	Ramming,
	Hauling,
	Fighting,
	Done
}
internal sealed class BoardJob
{
	public ObjectBase Boarder;

	public ObjectBase Target;

	public Style Style;

	public Phase Phase;

	public double Start;

	public int Attackers;

	public string PartyName;

	private int _side;

	private bool _setup;

	private bool _prevOverride;

	private object _myCmd;

	private float _lastCourse = -1f;

	private Vector3 _rel;

	private float _relYaw;

	private float _haul;

	private float _finalYaw;

	private bool _antiParallel;

	private float _clock;

	private float _apart;

	private int _defenders;

	private bool _defIsParty;

	private string _defName;

	private float _defWeight = 1f;

	private int _exchanges;

	private bool _sailFight;

	private int _start;

	private static readonly System.Random Rnd = new System.Random();

	internal double _nextThrow = -1.0;

	internal double _nextNote;

	private int _throws;

	public void Tick(float dt, double now)
	{
		if (!Util.Alive(Boarder))
		{
			End("boarding ship lost", lost: true);
			return;
		}
		if (!Util.Alive(Target))
		{
			End("target lost", lost: true);
			return;
		}
		if (!_setup)
		{
			_setup = true;
			_prevOverride = Boarder._playerCommandOverride;
			try
			{
				Boarder._playerCommandOverride = true;
			}
			catch
			{
			}
			try
			{
				Boarder.CollisionAvoidance.UnitToAvoid = null;
			}
			catch
			{
			}
			try
			{
				Boarder.Formation?.DetachUnit(Boarder);
			}
			catch
			{
			}
		}
		switch (Phase)
		{
		case Phase.Approach:
			Approach(now);
			break;
		case Phase.Ramming:
			RamWatch();
			break;
		case Phase.Hauling:
			Hold(dt, hauling: true);
			break;
		case Phase.Fighting:
			Hold(dt, hauling: false);
			Fight(dt);
			break;
		}
	}

	private void Approach(double now)
	{
		if (now - Start > (double)Plugin.TimeoutMin.Value * 60.0)
		{
			Say("Boarding of " + Util.Name(Target) + " abandoned: could not come alongside.");
			End("timeout", lost: false);
			return;
		}
		try
		{
			ICourseCommand value = Boarder.CourseCommand.Value;
			if (_myCmd != null && value != null && value != _myCmd)
			{
				if (Boarder.IsPlayerObject)
				{
					Say("Boarding of " + Util.Name(Target) + " cancelled: new course ordered.");
					End("new course", lost: false);
					return;
				}
				_lastCourse = -1f;
			}
		}
		catch
		{
		}
		UnityEngine.Transform transform = Target.transform;
		Vector3 position = Boarder.transform.position;
		Vector3 position2 = transform.position;
		position.y = (position2.y = 0f);
		Vector3 forward = transform.forward;
		forward.y = 0f;
		forward.Normalize();
		Vector3 vector = new Vector3(forward.z, 0f, 0f - forward.x);
		if (_side == 0)
		{
			_side = ((Vector3.Dot(position - position2, vector) >= 0f) ? 1 : (-1));
		}
		Vector2 vector2 = Util.SizeM(Boarder);
		Vector2 vector3 = Util.SizeM(Target);
		float velocityInKnots = Target._velocityInKnots;
		float num = Util.GapM(Boarder, Target);
		float num2 = 9f;
		try
		{
			if (Boarder is Vessel vessel)
			{
				num2 = vessel.MaxForwardSpeedInKnots;
			}
		}
		catch
		{
		}
		float num3 = ((vector2.y + vector3.y) * 0.5f + 10f) * Util.M2U;
		Vector3 vector4 = Util.Velocity(Target);
		float magnitude = (position2 - position).magnitude;
		float num4 = Mathf.Max(num2, 1f) * 0.514444f * Util.M2U;
		Vector3 vector5 = position2 + vector * ((float)_side * num3) + vector4 * Mathf.Min(90f, magnitude / num4);
		float num5 = (vector5 - position).magnitude * Util.U2M;
		float crs;
		int tele;
		if (num5 > 80f)
		{
			crs = Bearing(position, vector5);
			tele = 5;
			if (num5 < 400f)
			{
				tele = Tele(Mathf.Max(velocityInKnots + 3f, 3f), num2);
			}
		}
		else
		{
			float num6 = Vector3.Dot(position - position2, vector) * (float)_side * Util.U2M - (vector2.y + vector3.y) * 0.5f;
			float num7 = Vector3.Dot(position2 - position, forward) * Util.U2M;
			crs = Mathf.Atan2(forward.x, forward.z) * 57.29578f - (float)_side * Mathf.Clamp(num6 * 0.8f, -12f, 25f);
			tele = Tele(Mathf.Max(0f, velocityInKnots + Mathf.Clamp(num7 / 25f, -3f, 4f)), num2);
		}
		Steer(crs, tele);
		try
		{
			string text = ((Style == Style.Grapple) ? $"Boarding {Util.Name(Target)}: {num:0} m of water" : ("Boarding " + Util.Name(Target)));
			if (Boarder.CurrentOrderText.Value != text)
			{
				Boarder.CurrentOrderText.Value = text;
			}
		}
		catch
		{
		}
		float num8 = Mathf.Abs(Boarder._velocityInKnots - velocityInKnots);
		if (Style == Style.Grapple)
		{
			Throw(now, num, num8, velocityInKnots);
		}
		else if (num <= Plugin.GrappleRangeM.Value && num8 < 3f && velocityInKnots <= Plugin.MaxGrappleKnots.Value)
		{
			Grapple();
		}
	}

	private void Throw(double now, float gap, float dv, float tKn)
	{
		float value = Plugin.GrappleThrowM.Value;
		if (gap > value)
		{
			if (now >= _nextNote)
			{
				_nextNote = now + 20.0;
				Say($"Closing {Util.Name(Target)} for the hooks: {gap:0} m of water, they reach {value:0} m.");
			}
			return;
		}
		if (_nextThrow < 0.0)
		{
			_nextThrow = now;
		}
		if (now < _nextThrow)
		{
			return;
		}
		_nextThrow = now + (double)Plugin.ThrowSeconds.Value;
		if (dv > 4f || tKn > Plugin.MaxGrappleKnots.Value)
		{
			Say($"Hooks held: {Util.Name(Target)} is running too fast past us ({dv:0.0} kn difference).");
			return;
		}
		float num = Mathf.Lerp(0.95f, 0.6f, Mathf.Clamp01((gap - 10f) / Mathf.Max(1f, value - 10f)));
		_throws++;
		if (Rnd.NextDouble() <= (double)num)
		{
			Plugin.Log($"Grapples of {Util.Name(Boarder)} bite on {Util.Name(Target)} at {gap:0} m (throw {_throws}, {num:P0})");
			Grapple();
		}
		else
		{
			Plugin.Log($"Grapples of {Util.Name(Boarder)} miss {Util.Name(Target)} at {gap:0} m (throw {_throws}, {num:P0})");
			Say($"The grappling hooks fall short ({gap:0} m of water): hauling them in to throw again.");
		}
	}

	private void RamWatch()
	{
		if (Ramming.IsRamming(Boarder))
		{
			try
			{
				Boarder.CollisionAvoidance.UnitToAvoid = null;
				return;
			}
			catch
			{
				return;
			}
		}
		if (Util.GapM(Boarder, Target) <= Plugin.GrappleRangeM.Value && Target._velocityInKnots <= Plugin.MaxGrappleKnots.Value + 3f)
		{
			Grapple();
			return;
		}
		Say("Boarding of " + Util.Name(Target) + " failed: the ram did not bring us alongside.");
		End("ram missed", lost: false);
	}

	private static float Bearing(Vector3 a, Vector3 b)
	{
		float num = Mathf.Atan2(b.x - a.x, b.z - a.z) * 57.29578f;
		if (!(num < 0f))
		{
			return num;
		}
		return num + 360f;
	}

	private static int Tele(float kn, float maxKn)
	{
		return Mathf.Clamp(Mathf.CeilToInt(kn / Mathf.Max(0.5f, maxKn) * 5f - 0.15f), 0, 5);
	}

	private void Steer(float crs, int tele)
	{
		if (crs < 0f)
		{
			crs += 360f;
		}
		if (_lastCourse < 0f || Mathf.Abs(Mathf.DeltaAngle(crs, _lastCourse)) > 0.5f)
		{
			_lastCourse = crs;
			try
			{
				SetCourse value = (SetCourse)(_myCmd = new SetCourse(crs));
				Boarder.CourseCommand.Value = value;
			}
			catch
			{
			}
		}
		float num = Mathf.Clamp(Mathf.DeltaAngle(Boarder.transform.eulerAngles.y, crs) / 2f, -25f, 25f);
		if (Mathf.Abs(num) > 0.25f && Mathf.Abs(num) < 1f)
		{
			num = Mathf.Sign(num);
		}
		try
		{
			Boarder.setRudderAngle(num);
		}
		catch
		{
		}
		try
		{
			if (Boarder.getTelegraph() != tele)
			{
				Boarder.setTelegraph(tele);
			}
		}
		catch
		{
		}
	}

	public void GrappleNow()
	{
		Grapple();
	}

	private void Grapple()
	{
		// 1.2.2: a ship being boarded cannot board, a ship boarding cannot be boarded (two ships grappling each other spun round each other)
		if (Jobs.IsBeingBoarded(Boarder))
		{
			Say("Boarding of " + Util.Name(Target) + " given up: " + Util.Name(Boarder) + " is being boarded herself - all hands repel boarders.", both: true);
			End("being boarded", lost: false);
			return;
		}
		ObjectBase busy = Jobs.BoardingTarget(Target);
		if (busy != null)
		{
			if (Phase == Phase.Approach)
			{
				if (GameTime.missionElapsedTime >= _nextNote)
				{
					_nextNote = GameTime.missionElapsedTime + 20.0;
					Say("Hooks held: " + Util.Name(Target) + " is boarding " + Util.Name(busy) + "; her people are on the other side.");
				}
				return;
			}
			Say("Boarding of " + Util.Name(Target) + " given up: she is boarding " + Util.Name(busy) + ".", both: true);
			End("target is boarding", lost: false);
			return;
		}
		UnityEngine.Transform transform = Target.transform;
		UnityEngine.Transform transform2 = Boarder.transform;
		Vector3 vector = transform2.position - transform.position;
		vector.y = 0f;
		_rel = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * vector;
		_relYaw = Mathf.DeltaAngle(transform.eulerAngles.y, transform2.eulerAngles.y);
		_antiParallel = Mathf.Abs(_relYaw) > 90f;
		_finalYaw = (_antiParallel ? (180f * Mathf.Sign((_relYaw == 0f) ? 1f : _relYaw)) : 0f);
		if (_side == 0)
		{
			_side = ((_rel.x >= 0f) ? 1 : (-1));
		}
		_haul = 0f;
		try
		{
			Boarder.setTelegraph(0);
			Boarder.setRudderAngle(0f);
		}
		catch
		{
		}
		Phase = Phase.Hauling;
		Plugin.Log($"Grapple: {Util.Name(Boarder)} on {Util.Name(Target)} ({Style}), gap {Util.GapM(Boarder, Target):0.0} m");
		BoardJob own = Jobs.Of(Target);
		if (own != null && own.Phase < Phase.Hauling)
		{
			own.Say(Util.Name(Target) + " is being boarded by " + Util.Name(Boarder) + ": her own boarding of " + Util.Name(own.Target) + " is called off.", both: true);
			own.End("being boarded", lost: false);
		}
		Say("Grappling hooks away: " + Util.Name(Boarder) + " is hauling alongside " + Util.Name(Target) + ".");
	}

	private void Hold(float dt, bool hauling)
	{
		UnityEngine.Transform transform = Target.transform;
		UnityEngine.Transform transform2 = Boarder.transform;
		if (Target._velocityInKnots > Plugin.MaxGrappleKnots.Value + 2f)
		{
			Say(Util.Name(Target) + " has torn free of the grapples.");
			Release();
			return;
		}
		Vector2 vector = Util.SizeM(Boarder);
		Vector2 vector2 = Util.SizeM(Target);
		float num = ((vector.y + vector2.y) * 0.5f + 2.5f) * Util.M2U;
		float num2 = vector2.x * 0.5f * Util.M2U;
		if (hauling)
		{
			_haul = Mathf.MoveTowards(_haul, 1f, dt / 12f);
			if (_haul >= 1f)
			{
				StartFight();
			}
		}
		float t = _haul * _haul * (3f - 2f * _haul);
		Vector3 vector3 = Vector3.Lerp(b: new Vector3((float)_side * num, 0f, Mathf.Clamp(_rel.z, 0f - num2, num2)), a: _rel, t: t);
		float num3 = Mathf.LerpAngle(_relYaw, _finalYaw, t);
		Quaternion quaternion = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
		Vector3 position = transform.position + quaternion * vector3;
		position.y = transform2.position.y;
		transform2.position = position;
		Vector3 eulerAngles = transform2.eulerAngles;
		eulerAngles.y = transform.eulerAngles.y + num3;
		transform2.eulerAngles = eulerAngles;
		try
		{
			Boarder._velocityInKnots = (_antiParallel ? (0f - Target._velocityInKnots) : Target._velocityInKnots);
		}
		catch
		{
		}
		if (!hauling)
		{
			_rel = vector3;
			_relYaw = num3;
		}
	}

	private void Release()
	{
		if (Phase == Phase.Fighting && Attackers > 0)
		{
			Return(Attackers);
			Say($"The {PartyName.ToLowerInvariant()} jump back aboard {Util.Name(Boarder)}: {Attackers} return.");
			Attackers = 0;
		}
		End("released", lost: false);
	}

	private void StartFight()
	{
		Party party = Parties.Of(Boarder);
		Attackers = party.Men;
		PartyName = party.Name;
		if (party.Sail)
		{
			SailLink.Detach(Boarder, Attackers);
		}
		else
		{
			party.Men = 0;
		}
		_sailFight = party.Sail || SailLink.HasCrew(Target);
		_start = Attackers;
		if (Plugin.Animate.Value)
		{
			Visuals.Start(this);
		}
		Party party2 = Parties.Of(Target);
		_defWeight = 1f;
		Parties.DefenceWeight(Target, out _defenders, out _defName);
		_defIsParty = party2.Declared && (party2.Men > 0 || party2.Crew < 0);
		if (!_defIsParty && !Util.IsCivilian(Target))
		{
			_defWeight = Plugin.SailorWeight.Value;
		}
		Phase = Phase.Fighting;
		_clock = 0f;
		Plugin.Log($"Fight: {Attackers} {PartyName} of {Util.Name(Boarder)} vs {_defenders} {_defName} of {Util.Name(Target)}");
		Say(string.Format("BOARDING: {0} {1} storm {2}, defended by {3} {4}.", Attackers, PartyName.ToLowerInvariant(), Util.Name(Target), _defenders, _defIsParty ? _defName.ToLowerInvariant() : "crew"), both: true);
		if (_defenders <= 0)
		{
			Capture();
		}
	}

	private void Fight(float dt)
	{
		if (Phase != Phase.Fighting)
		{
			return;
		}
		if (Util.GapM(Boarder, Target) > Plugin.BoardGapM.Value)
		{
			_apart += dt;
			if (_apart > Plugin.BreakAwaySeconds.Value)
			{
				Release();
				return;
			}
		}
		else
		{
			_apart = 0f;
		}
		if (_sailFight)
		{
			FightDice(dt);
			return;
		}
		if (_defIsParty)
		{
			_defenders = Math.Min(_defenders, Parties.Of(Target).Men);
		}
		_clock += dt;
		while (_clock >= Plugin.RoundSeconds.Value && Attackers > 0 && _defenders > 0)
		{
			_clock -= Plugin.RoundSeconds.Value;
			float num = Attackers;
			float num2 = (float)_defenders * _defWeight;
			if (Rnd.NextDouble() < (double)num / Math.Max(1E-06, num + num2))
			{
				_defenders--;
				if (_defIsParty)
				{
					Parties.Of(Target).Men = _defenders;
				}
			}
			else
			{
				Attackers--;
			}
			_exchanges++;
			if (_exchanges % 5 == 0)
			{
				Say($"Boarding of {Util.Name(Target)}: {Attackers} {PartyName.ToLowerInvariant()} against {_defenders} defenders.");
			}
		}
		if (_defenders <= 0)
		{
			Capture();
		}
		else if (Attackers <= 0)
		{
			Say("BOARDING REPULSED: the " + PartyName.ToLowerInvariant() + " of " + Util.Name(Boarder) + " have fallen on " + Util.Name(Target) + ".", both: true);
			Plugin.Log($"Repulsed: {Util.Name(Boarder)} on {Util.Name(Target)}, {_defenders} defenders left");
			End("repulsed", lost: false);
		}
	}

	private void Return(int men)
	{
		if (men > 0)
		{
			Party party = Parties.Of(Boarder);
			if (party.Sail)
			{
				SailLink.Rejoin(Boarder, men);
			}
			else
			{
				party.Men += men;
			}
		}
	}

	// 1.2.0 (29/11/2026): the shock of the rush, the fight at the rail, morale breaks instead of critical results.
	private bool _diceInit;
	private float _rail0, _rail, _resA, _resD, _s0, _mt;
	private int _a0;

	private static float Gauss(double sd)
	{
		double u1 = 1.0 - Rnd.NextDouble(), u2 = Rnd.NextDouble();
		return (float)Math.Exp(sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
	}

	private static float Sig(float x) { return 1f / (1f + Mathf.Exp(-x)); }

	private void DiceInit()
	{
		_diceInit = true;
		_a0 = Math.Max(1, Attackers);
		bool sail = SailLink.HasCrew(Target);
		int people = sail ? SailLink.Alive(Target) : Parties.Of(Target).Men;
		_mt = sail ? Parties.Morale(Target) : 1f;
		_rail0 = _rail = sail ? people * Mathf.Clamp01(Plugin.DefendShare.Value) : people;      // only the men at the rail meet the boarders
		_resA = Gauss(Plugin.MoodBoarders.Value);                                             // the mood of the day: some crews break, some fight to the last
		_resD = Gauss(Plugin.MoodDefenders.Value);
		_s0 = 1f + (Plugin.Shock.Value - 1f) * (1f + Plugin.Surprise.Value * (1f - _mt));      // a battered ship is taken more by surprise
	}

	private void FightDice(float dt)
	{
		if (!_diceInit) DiceInit();
		_clock += dt;
		while (_clock >= Plugin.RoundSeconds.Value && Phase == Phase.Fighting)
		{
			_clock -= Plugin.RoundSeconds.Value;
			bool sail = SailLink.HasCrew(Target);
			_exchanges++;
			float shock = 1f + (_s0 - 1f) * Mathf.Exp(-(_exchanges - 1) / Math.Max(0.1f, Plugin.ShockExchanges.Value));
			float wa = Parties.SailAttack(Boarder, Attackers) * shock * _resA;
			float wd = (sail ? _rail * Parties.Quality(Target) * _mt : _rail * _defWeight) * _resD;
			float r = wa / Math.Max(0.001f, wa + wd);
			int n = Math.Max(1, Mathf.RoundToInt(Plugin.LossRate.Value * (Attackers + _rail)));
			int la = Math.Min(Attackers, Mathf.RoundToInt(n * 2f * (1f - r) * (float)(0.6 + 0.8 * Rnd.NextDouble())));
			int ld = Math.Min((int)_rail, Mathf.RoundToInt(n * 2f * r * (float)(0.6 + 0.8 * Rnd.NextDouble())));
			Attackers -= la; _rail -= ld;
			if (sail) SailLink.Down(Target, ld, "boarders");
			else Parties.Of(Target).Men = Math.Max(0, Parties.Of(Target).Men - ld);
			_defenders = Mathf.RoundToInt(_rail);
			float lossD = 1f - _rail / Math.Max(1f, _rail0), lossA = 1f - (float)Attackers / _a0, w = Math.Max(0.01f, Plugin.BreakWidth.Value);
			float pd = Plugin.BreakDefenders.Value * Sig((r - 0.5f) / w) * (0.3f + lossD);
			float pa = Plugin.BreakBoarders.Value * Sig((0.5f - r) / w) * (0.3f + lossA);
			if (_exchanges == 1)
				Plugin.Log($"Fight {Util.Name(Boarder)} -> {Util.Name(Target)}: {Attackers + la} vs {_rail0:0} at the rail, shock {_s0:0.00}, mood {_resA:0.00}/{_resD:0.00}, morale {_mt:0.00}, boarders' share {r:P0}");
			double x = Rnd.NextDouble();
			if (_rail <= Math.Max(2f, 0.05f * _rail0) || x < pd)
			{
				Say(Util.Name(Target) + "'s people give way: she strikes to the boarders of " + Util.Name(Boarder) + "!", both: true);
				Plugin.Log($"Taken: {Util.Name(Target)} by {Util.Name(Boarder)} at exchange {_exchanges}, {Attackers} boarders, {_rail:0} at the rail");
				Capture();
				break;
			}
			if (Attackers <= 0 || x < pd + pa)
			{
				// counter-attack only when the defenders left clearly outweigh the men left aboard the boarding ship
				float home = SailLink.HasCrew(Boarder) ? SailLink.Alive(Boarder) * Parties.Quality(Boarder) * Parties.Morale(Boarder) : 0f;
				float left = (sail ? _rail * Parties.Quality(Target) * _mt : _rail * _defWeight) * _resD;
				if (SailLink.HasCrew(Boarder) && left > Plugin.CounterRatio.Value * home && Rnd.NextDouble() < Plugin.CounterChance.Value)
				{
					BoardersBroken();
					break;
				}
				int back = Attackers - Mathf.RoundToInt(Attackers * 0.2f);                    // a fifth of those still standing are cut off and taken
				Say($"BOARDING REPULSED: the boarders of {Util.Name(Boarder)} are driven back over the rail; {back} get back aboard.", both: true);
				Plugin.Log($"Repulsed: {Util.Name(Boarder)} on {Util.Name(Target)} at exchange {_exchanges}, {back} back, {_rail:0} at the rail");
				Return(back);
				Attackers = 0;
				End("repulsed", lost: false);
				break;
			}
			if (_exchanges % 4 == 0)
				Say($"Boarding of {Util.Name(Target)}: {Attackers} boarders against {_rail:0} at the rail.");
		}
	}

	private void BoardersBroken()
	{
		string text = Util.Name(Boarder);
		Say("The boarders of " + text + " are broken and driven back: " + Util.Name(Target) + "'s people follow them over the rail - " + text + " strikes!", both: true);
		Plugin.Log($"Counter-boarded: {text} taken by {Util.Name(Target)} ({Attackers} boarders lost as prisoners)");
		Attackers = 0;
		Taskforce taskforce = Target._taskforce;
		int men = 0;
		if (SailLink.HasCrew(Boarder))
		{
			men = Math.Min(Mathf.CeilToInt((float)SailLink.Alive(Target) * 0.3f), Mathf.CeilToInt((float)SailLink.Complement(Boarder) * Plugin.MinPrizeShare.Value));
			SailLink.Detach(Target, men);
		}
		try
		{
			Boarder.CeaseFire(report: false, clearOrder: true, formationCheck: false, stopJamming: true, airFormationCheck: false);
		}
		catch
		{
		}
		try
		{
			Boarder.TransferToTaskforce(taskforce, clearWaypoints: true, detachFromFormation: true);
		}
		catch (Exception ex)
		{
			Plugin.Log("Transfer failed: " + ex.Message);
		}
		try
		{
			Boarder.SetWeaponStatus(ObjectBase.WeaponStatus.Hold);
		}
		catch
		{
		}
		try
		{
			Boarder.setTelegraph(0);
		}
		catch
		{
		}
		Colours.Hoist(Boarder, Target);
		if (SailLink.HasCrew(Boarder))
		{
			SailLink.Prize(Boarder, men, "carried by a counter-attack");
		}
		End("counter-boarded", lost: true);
		Jobs.Prisoners(Boarder);
	}

	private void Capture()
	{
		Taskforce taskforce = Boarder._taskforce;
		Taskforce taskforce2 = Target._taskforce;
		int num = Mathf.Max((Attackers > 0) ? 1 : 0, Mathf.CeilToInt((float)Attackers * Mathf.Clamp01(Plugin.PrizeShare.Value)));
		int num2 = Attackers - num;
		string text = Util.Name(Target);
		try
		{
			Target.CeaseFire(report: false, clearOrder: true, formationCheck: false, stopJamming: true, airFormationCheck: false);
		}
		catch
		{
		}
		try
		{
			Target.TransferToTaskforce(taskforce, clearWaypoints: true, detachFromFormation: true);
		}
		catch (Exception ex)
		{
			Plugin.Log("Transfer failed: " + ex.Message);
		}
		try
		{
			Target.SetWeaponStatus(ObjectBase.WeaponStatus.Hold);
		}
		catch
		{
		}
		try
		{
			Target.setTelegraph(0);
		}
		catch
		{
		}
		Party party = Parties.Of(Target);
		if (SailLink.HasCrew(Target))
		{
			int val = Mathf.CeilToInt((float)SailLink.Complement(Target) * Plugin.MinPrizeShare.Value);
			num = Math.Min(Attackers, Math.Max(num, val));
			num2 = Attackers - num;
			SailLink.Prize(Target, num, "taken by boarding");
			party.Sail = true;
		}
		else
		{
			party.Declared = true;
			party.Name = PartyName;
			party.Initial = (party.Men = num);
			party.Crew = -1;
			party.LastIntegrity = Mathf.Max(0f, Util.Integrity(Target));
		}
		Colours.Hoist(Target, Boarder);
		Return(num2);
		Plugin.Log($"CAPTURED: {text} by {Util.Name(Boarder)}; prize crew {num}, {num2} return; from {taskforce2?._nameInMissionFile} to {taskforce?._nameInMissionFile}");
		Jobs.Prisoners(Target);
		Say($"CAPTURED: {text} has been taken by {Util.Name(Boarder)}! {num} {PartyName.ToLowerInvariant()} stay aboard as prize crew, {num2} return.", both: true);
		try
		{
			Util.Alert(Target, text + " has been boarded and taken by the enemy.");
		}
		catch
		{
		}
		Attackers = 0;
		End("captured", lost: false);
	}

	internal void Say(string text, bool both = false)
	{
		Util.Alert(Boarder, text);
		if (both && Target != null && Target._taskforce != Boarder._taskforce)
		{
			Util.Alert(Target, text);
		}
	}

	public void End(string reason, bool lost)
	{
		if (Phase == Phase.Done)
		{
			return;
		}
		if (Phase == Phase.Fighting && Attackers > 0 && !lost && Util.Alive(Boarder))
		{
			Return(Attackers);
			Attackers = 0;
		}
		Phase = Phase.Done;
		Visuals.Stop(this);
		try
		{
			if (Boarder != null && !Boarder.IsDestroyed)
			{
				Boarder.setRudderAngle(0f);
				Boarder._playerCommandOverride = Boarder._taskforce != Globals._playerTaskforce && _prevOverride;
				Boarder.CurrentOrderText.Value = "";
				try
				{
					if (_myCmd != null && Boarder.CourseCommand.Value == _myCmd)
					{
						Boarder.CourseCommand.Value = null;
					}
				}
				catch
				{
				}
				if (Style == Style.Ram && Ramming.IsRamming(Boarder))
				{
					Ramming.Cancel(Boarder);
				}
			}
		}
		catch
		{
		}
		Plugin.Log("Boarding " + Util.Name(Boarder) + " -> " + Util.Name(Target) + " ended: " + reason);
	}
}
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
public static class BoardApi
{
	public const int ApiVersion = 1;

	public static bool IsBoarding(ObjectBase boarder)
	{
		return Jobs.Of(boarder) != null;
	}

	public static ObjectBase TargetOf(ObjectBase boarder)
	{
		return Jobs.Of(boarder)?.Target;
	}

	public static string PhaseOf(ObjectBase boarder)
	{
		BoardJob boardJob = Jobs.Of(boarder);
		if (boardJob != null)
		{
			return boardJob.Phase.ToString();
		}
		return "";
	}
}
internal static class Ramming
{
	private static bool _looked;

	private static MethodInfo _ram;

	private static MethodInfo _is;

	private static MethodInfo _cancel;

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
				Plugin.Log("Ramming & Collisions found: boarding by ramming available");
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
internal sealed class Party
{
	public string Name = "Marines";

	public int Initial;

	public int Men;

	public int Crew = -1;

	public bool Declared;

	public float LastIntegrity = 100f;

	public bool SyncedOnce;

	public bool Sail;
}
internal static class Parties
{
	private static readonly Dictionary<ObjectBase, Party> Map = new Dictionary<ObjectBase, Party>();

	public static float Morale(ObjectBase o)
	{
		int num = Math.Max(1, SailLink.Complement(o));
		float num2 = Mathf.Clamp01((float)(SailLink.Alive(o) + Jobs.AwayFrom(o)) / (float)num);
		float num3 = Util.Integrity(o);
		num3 = ((num3 < 0f) ? 1f : Mathf.Clamp01(num3 / 100f));
		return Mathf.Clamp(0.3f + 0.7f * num2 * num2 * Mathf.Sqrt(num3), 0.3f, 1f);
	}

	public static float SailDefence(ObjectBase o, int men)
	{
		return (float)men * Mathf.Clamp01(Plugin.DefendShare.Value) * Quality(o) * Morale(o);
	}

	public static float SailAttack(ObjectBase o, int men)
	{
		return (float)men * Quality(o) * Plugin.AssaultBonus.Value;
	}

	public static float Quality(ObjectBase o)
	{
		try
		{
			switch (o._crew.OverallSkill)
			{
			case ObjectBase.CrewSkill.Green:
				return 0.8f;
			case ObjectBase.CrewSkill.Seasoned:
				return 1.1f;
			case ObjectBase.CrewSkill.Veterans:
				return 1.2f;
			case ObjectBase.CrewSkill.Ultra:
				return 1.35f;
			case ObjectBase.CrewSkill.Trained:
				break;
			}
		}
		catch
		{
		}
		return 1f;
	}

	public static void Reset()
	{
		Map.Clear();
	}

	public static Party Of(ObjectBase o)
	{
		if (o == null)
		{
			return null;
		}
		if (Map.TryGetValue(o, out var value))
		{
			return value;
		}
		value = new Party();
		try
		{
			ObjectBaseParameters obp = o._obp;
			string text = (string.IsNullOrEmpty(obp._objectIniFolder) ? "vessels" : obp._objectIniFolder);
			IniHandler iniHandler = Utils.openIniFile("/" + text, "/" + obp._objectIniName + ".ini", logErrors: false);
			if (iniHandler != null && iniHandler.doesSectionExist("BoardingParty"))
			{
				value.Declared = true;
				value.Initial = (value.Men = Math.Max(0, iniHandler.readValue("BoardingParty", "Marines", 0, performLogging: false)));
				value.Name = iniHandler.readValue("BoardingParty", "Name", "Marines", performLogging: false);
				value.Crew = iniHandler.readValue("BoardingParty", "Crew", -1, performLogging: false);
				Plugin.Log($"Party {Util.Name(o)}: {value.Men} {value.Name}");
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Party ini: " + ex.Message);
		}
		Map[o] = value;
		return value;
	}

	public static void Refresh(ObjectBase o)
	{
		if (!SailLink.HasCrew(o))
		{
			return;
		}
		Party party = Of(o);
		if (!party.Sail)
		{
			party.Sail = true;
			party.Declared = true;
			if (party.Name == "Marines")
			{
				party.Name = "Boarders";
			}
			party.Crew = -1;
		}
		int val = Mathf.RoundToInt((float)SailLink.Alive(o) * Mathf.Clamp01(Plugin.BoardShare.Value));
		party.Men = Math.Max(0, val);
		party.Initial = Math.Max(party.Initial, party.Men);
	}

	public static void ApplyDamage(ObjectBase o)
	{
		Party party = Of(o);
		if (party == null || party.Initial <= 0 || party.Sail)
		{
			return;
		}
		float num = Util.Integrity(o);
		if (num < 0f)
		{
			return;
		}
		if (num < party.LastIntegrity - 0.01f)
		{
			int num2 = Mathf.CeilToInt((float)party.Initial * Mathf.Clamp01(num / 100f) - 0.0001f);
			if (party.Men > num2)
			{
				int num3 = party.Men - num2;
				party.Men = num2;
				Plugin.Log($"Damage to {Util.Name(o)} ({num:0}%): {num3} {party.Name} lost, {party.Men} left");
				Util.Alert(o, $"{Util.Name(o)}: {num3} {party.Name.ToLowerInvariant()} lost to damage, {party.Men} left");
			}
		}
		party.LastIntegrity = num;
	}

	public static float DefenceWeight(ObjectBase o, out int men, out string what)
	{
		Party party = Of(o);
		if (SailLink.HasCrew(o))
		{
			men = SailLink.Alive(o);
			what = "crew";
			return SailDefence(o, men);
		}
		if (party.Declared && (party.Men > 0 || party.Crew < 0))
		{
			men = party.Men;
			what = party.Name;
			return party.Men;
		}
		if (Util.IsCivilian(o))
		{
			men = 0;
			what = "crew";
			return 0f;
		}
		int num = ((party.Crew >= 0) ? party.Crew : Mathf.RoundToInt(Plugin.CrewPerSqrtTon.Value * Mathf.Sqrt(Mathf.Max(1f, Util.Displacement(o)))));
		num = (men = Mathf.CeilToInt((float)num * Mathf.Clamp01(Mathf.Max(0f, Util.Integrity(o)) / 100f)));
		what = "crew";
		return (float)num * Plugin.SailorWeight.Value;
	}
}
internal static class Patches
{
	public static void Install(Harmony h)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Expected Obj, but got Unknown
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Expected Obj, but got Unknown
		try
		{
			h.Patch((MethodBase)AccessTools.PropertySetter(typeof(ObjectCollisionAvoidance), "UnitToAvoid"), new HarmonyMethod(typeof(Patches), "AvoidPre", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex)
		{
			Plugin.Log("Patch UnitToAvoid: " + ex.Message);
		}
		try
		{
			h.Patch((MethodBase)AccessTools.Method(typeof(ObjectBase), "CeaseFire", (Type[])null, (Type[])null), (HarmonyMethod)null, new HarmonyMethod(typeof(Patches), "CeaseFirePost", (Type[])null), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
		}
		catch (Exception ex2)
		{
			Plugin.Log("Patch CeaseFire: " + ex2.Message);
		}
	}

	private static void AvoidPre(ObjectCollisionAvoidance __instance, ref ObjectBase value)
	{
		try
		{
			if (value != null && Jobs.Involved(__instance.ParentObjectBase))
			{
				value = null;
			}
		}
		catch
		{
		}
	}

	private static void CeaseFirePost(ObjectBase __instance, bool report)
	{
		try
		{
			if (report && Jobs.Of(__instance) != null)
			{
				Jobs.Cancel(__instance, "cease fire");
			}
		}
		catch
		{
		}
	}
}
[BepInPlugin("com.silvio.seapower.boarding", "Boarding Parties", "1.2.2")]
public class Plugin : BaseUnityPlugin
{
	public const string Guid = "com.silvio.seapower.boarding";

	public const string Name = "Boarding Parties";

	public const string Version = "1.2.2";

	internal static ManualLogSource L;

	internal static Harmony H;

	internal static ConfigEntry<bool> Enabled;

	internal static ConfigEntry<float> GrappleRangeM;

	internal static ConfigEntry<float> BoardGapM;

	internal static ConfigEntry<float> MaxGrappleKnots;

	internal static ConfigEntry<float> RoundSeconds;

	internal static ConfigEntry<float> PrizeShare;

	internal static ConfigEntry<float> CrewPerSqrtTon;

	internal static ConfigEntry<float> SailorWeight;

	internal static ConfigEntry<float> TimeoutMin;

	internal static ConfigEntry<float> BreakAwaySeconds;

	internal static ConfigEntry<float> BoardShare;

	internal static ConfigEntry<float> DefendShare;

	internal static ConfigEntry<float> AssaultBonus;

	internal static ConfigEntry<float> Shock, ShockExchanges, Surprise, BreakDefenders, BreakBoarders, BreakWidth, MoodDefenders, MoodBoarders, LossRate, CounterRatio, CounterChance;

	internal static ConfigEntry<float> GrappleThrowM;

	internal static ConfigEntry<float> CritChance;

	internal static ConfigEntry<float> MinPrizeShare;

	internal static ConfigEntry<float> ThrowSeconds;

	internal static ConfigEntry<float> AiGrappleGapMeters;

	internal static ConfigEntry<int> CritAfter;

	internal static ConfigEntry<bool> Animate;

	private static StreamWriter _file;

	private void Awake()
	{
		//IL_030b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0315: Expected Obj, but got Unknown
		L = this.Logger;
		Enabled = ((BaseUnityPlugin)this).Config.Bind<bool>("General", "Enabled", true, "Master switch.");
		GrappleRangeM = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "GrappleRangeMeters", 25f, "Grappling hooks are thrown when the hulls are this close (m) and the speeds match; the ships are then hauled together.");
		BoardGapM = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "BoardGapMeters", 5f, "The boarders cross when the gap between the hulls is at most this (m).");
		MaxGrappleKnots = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "MaxGrappleKnots", 12f, "A target faster than this cannot be grappled (and tears free if it speeds up).");
		RoundSeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "SecondsPerExchange", 4f, "Game seconds per exchange (one man falls on one side or the other).");
		PrizeShare = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "PrizeCrewShare", 0.5f, "Share of the surviving boarders that stays aboard a captured ship as prize crew; the rest return.");
		CrewPerSqrtTon = ((BaseUnityPlugin)this).Config.Bind<float>("Defence", "CrewPerSqrtTon", 5f, "Fighting crew of a warship without a boarding party = this x sqrt(displacement in t) (Knox ~270, Spruance ~450). Civilian ships: 0.");
		SailorWeight = ((BaseUnityPlugin)this).Config.Bind<float>("Defence", "SailorWeight", 1f, "Weight of each defending sailor in the dice, against 1 for a marine.");
		TimeoutMin = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding", "ApproachTimeoutMinutes", 30f, "An approach that does not grapple in this time is abandoned.");
		BreakAwaySeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Fight", "BreakAwaySeconds", 15f, "If the ships are pulled apart for this long the boarders jump back and the fight ends.");
		BoardShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "BoardShare", 0.4f, "Share of a sailing ship's men fit for duty that goes away in a boarding (the rest work the ship and the guns).");
		DefendShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "DefendShare", 0.6f, "Share of the boarded ship's people who can meet the boarders at the rail (the rest are at the guns below, aloft, with the wounded).");
		AssaultBonus = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "AssaultBonus", 1.3f, "Weight of each boarder against 1 for a defender: picked men, cutlasses and pistols, the shock of the rush.");
		GrappleThrowM = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "GrappleReachMeters", 45f, "Grappling hooks thrown by hand reach this far (m of water between the hulls); the chance they bite falls from 95% alongside to 60% at this range.");
		AiGrappleGapMeters = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "AiGrappleGapMeters", 90f, "The AI orders the grapples only with this much water (m) or less between the hulls: farther off its own tactics close the range first.");
		ThrowSeconds = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "ThrowSeconds", 6f, "Seconds to haul the hooks in and throw them again after a miss.");
		CritChance = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "CriticalChance", 0.05f, "Each exchange of a boarding fight, chance x share^2 that one side breaks the other at once: the ship that loses it strikes.");
		CritAfter = ((BaseUnityPlugin)this).Config.Bind<int>("Sailing ships", "CriticalFromExchange", 3, "No side breaks at once before this exchange of the fight: the first clash on the enemy's deck is always fought out.");
		Shock = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "Shock", 1.6f, "Weight of the boarders at the first clash, against 1: the rush over the rail. It fades over ShockExchanges.");
		ShockExchanges = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "ShockExchanges", 3f, "Exchanges over which the shock of the rush fades (e-folding; 3 = about 12 s).");
		Surprise = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "Surprise", 0.5f, "Extra shock against a battered ship: x (1 + Surprise x (1 - her morale)).");
		BreakDefenders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakDefenders", 0.15f, "Each exchange, chance that the defenders give way (she strikes), scaled by the boarders' advantage and the defenders' losses.");
		BreakBoarders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakBoarders", 0.3f, "Each exchange, chance that the boarders lose heart and go back over the rail, scaled by their disadvantage and losses.");
		BreakWidth = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "BreakWidth", 0.15f, "How sharply the advantage decides who breaks (smaller = sharper).");
		MoodDefenders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "MoodDefenders", 0.3f, "Spread of the defenders' resolve from fight to fight (log-normal sd).");
		MoodBoarders = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "MoodBoarders", 0.2f, "Spread of the boarders' resolve from fight to fight (log-normal sd).");
		LossRate = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "LossRate", 0.025f, "Men falling each exchange, as a share of both sides together.");
		CounterRatio = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "CounterRatio", 2f, "Repulsed boarders: the defenders follow them over the rail only if they outweigh the men left aboard the boarding ship this many times...");
		CounterChance = ((BaseUnityPlugin)this).Config.Bind<float>("Boarding fight", "CounterChance", 0.5f, "...and then with this chance.");
		MinPrizeShare = ((BaseUnityPlugin)this).Config.Bind<float>("Sailing ships", "MinPrizeCrewShare", 0.15f, "A prize crew of at least this share of the captured ship's complement is put aboard (a fifth is needed to make sail).");
		Animate = ((BaseUnityPlugin)this).Config.Bind<bool>("Sailing ships", "Animate", true, "Boarders seen crossing and fighting on the enemy's deck, musketry from the tops.");
		try
		{
			string text = System.IO.Path.Combine(Paths.BepInExRootPath, "BoardingParties");
			Directory.CreateDirectory(text);
			_file = new StreamWriter(System.IO.Path.Combine(text, "BoardingParties.log"), append: false)
			{
				AutoFlush = true
			};
		}
		catch
		{
		}
		H = new Harmony("com.silvio.seapower.boarding");
		Patches.Install(H);
		Weapons.Install(H);
		GameObject gameObject = new GameObject("BoardingParties_Runner");
		UnityEngine.Object.DontDestroyOnLoad(gameObject);
		gameObject.hideFlags = HideFlags.HideAndDontSave;
		gameObject.AddComponent<Runner>();
		Log("Boarding Parties " + Version + " loaded");
		L.LogWarning((object)"Boarding Parties " + Version + " loaded");
	}

	internal static void Log(string m)
	{
		try
		{
			_file?.WriteLine($"{DateTime.Now:HH:mm:ss} {m}");
		}
		catch
		{
		}
	}
}
internal class Runner : MonoBehaviour
{
	private object _mission;

	private float _dmgClock;

	private void Update()
	{
		Colours.Tick();
		if (!Plugin.Enabled.Value)
		{
			return;
		}
		try
		{
			ObjectsManager instance = Singleton<ObjectsManager>.Instance;
			if (instance == null || instance._listOfAllUnits == null || instance._listOfAllUnits.Count == 0 || Globals._mainGameViewModel == null)
			{
				return;
			}
			object playerTaskforce = Globals._playerTaskforce;
			if (playerTaskforce != _mission)
			{
				_mission = playerTaskforce;
				Parties.Reset();
				Jobs.Reset();
				Visuals.Reset();
				Weapons.ResetDeclined();
				Ui.InstallOnce(Plugin.H);
				Plugin.Log("Mission started");
			}
			float deltaTime = GameTime.deltaTime;
			if (deltaTime <= 0f)
			{
				return;
			}
			_dmgClock += deltaTime;
			if (_dmgClock > 1f)
			{
				_dmgClock = 0f;
				foreach (ObjectBase listOfAllUnit in instance._listOfAllUnits)
				{
					if (listOfAllUnit != null && !listOfAllUnit.IsDestroyed && Util.IsShip(listOfAllUnit))
					{
						Parties.Refresh(listOfAllUnit);
						Party party = Parties.Of(listOfAllUnit);
						if (party.Initial > 0)
						{
							Parties.ApplyDamage(listOfAllUnit);
						}
						if (party.Declared)
						{
							Weapons.Sync(listOfAllUnit, party);
						}
					}
				}
			}
			Jobs.Tick(deltaTime);
			Visuals.Tick(deltaTime);
		}
		catch (Exception ex)
		{
			Plugin.Log("Runner: " + ex);
		}
	}

	private void LateUpdate()
	{
		try
		{
			if (GameTime.deltaTime > 0f)
			{
				Jobs.LateHold();
			}
		}
		catch
		{
		}
	}
}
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

	public static bool HasCrew(ObjectBase o)
	{
		if (Of(o) != null)
		{
			return _alive != null;
		}
		return false;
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
