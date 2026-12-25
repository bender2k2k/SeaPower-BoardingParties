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

internal enum Style
{
	/// <summary>she is already ramming the target: the hooks go over when the hulls meet</summary>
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

	private HaulPath _path;

	private SpinGuard _guard;

	private float _fendClock;

	private Taskforce _owner;

	private float _clock;

	private float _apart;

	private int _defenders;

	public int Defenders => _defenders;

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
		if (_owner == null)
		{
			_owner = Boarder._taskforce;
		}
		if (Boarder._taskforce != _owner)
		{
			Attackers = 0;
			End("boarding ship changed sides", lost: true);
			return;
		}
		if (Target._taskforce == _owner)
		{
			// taken by another of our ships, or struck to us, while we were at it
			Say(Util.Name(Target) + " is ours already: the boarders of " + Util.Name(Boarder) + " stand down.");
			End("target is ours", lost: false);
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
		if (Yields())
		{
			// she is closing us to board as well, and ordered it first: hold on slowly and let her come, or the two circle each other
			crs = Boarder.transform.eulerAngles.y;
			tele = 1;
		}
		else if (num5 > 80f)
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
			string text = $"Boarding {Util.Name(Target)}: {num:0} m of water";
			if (Boarder.CurrentOrderText.Value != text)
			{
				Boarder.CurrentOrderText.Value = text;
			}
		}
		catch
		{
		}
		float num8 = Mathf.Abs(Boarder._velocityInKnots - velocityInKnots);
		Throw(now, num, num8, velocityInKnots);
	}

	/// <summary>Two ships closing to board each other: the one that gave the order later does not manoeuvre.</summary>
	private bool Yields()
	{
		BoardJob other = Jobs.Of(Target);
		if (other == null || other.Target != Boarder || other.Phase != Phase.Approach)
		{
			return false;
		}
		return other.Start < Start || (other.Start == Start && Target.GetInstanceID() < Boarder.GetInstanceID());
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
		bool touching = gap <= Plugin.BoardGapM.Value;
		if (!touching && dv > 4f || tKn > Plugin.MaxGrappleKnots.Value)
		{
			Say($"Hooks held: {Util.Name(Target)} is running too fast past us ({dv:0.0} kn difference).");
			return;
		}
		float num = touching ? 1f : Mathf.Lerp(0.95f, 0.6f, Mathf.Clamp01((gap - 10f) / Mathf.Max(1f, value - 10f)));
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
		// the ram missed or bounced off: close with the hooks as usual
		Say("The ram did not bring us alongside " + Util.Name(Target) + ": closing her for the hooks.");
		Style = Style.Grapple;
		Phase = Phase.Approach;
		Start = GameTime.missionElapsedTime;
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

	private HaulPath PathNow()
	{
		Vector3 d = Boarder.transform.position - Target.transform.position;
		d.y = 0f;
		float yaw = Target.transform.eulerAngles.y;
		d = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * d * Util.U2M;
		Vector2 b = Util.SizeM(Boarder), t = Util.SizeM(Target);
		return new HaulPath(b.x, b.y, t.x, t.y, d.x, d.z, Mathf.DeltaAngle(yaw, Boarder.transform.eulerAngles.y), _side);
	}

	/// <summary>The hull path while the hooks are fast, or null.</summary>
	internal HaulPath Path => Phase == Phase.Hauling || Phase == Phase.Fighting ? _path : null;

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
		HaulPath path = PathNow();
		BoardJob beside = Jobs.Alongside(Target, path, this);
		if (beside != null)
		{
			if (Phase == Phase.Approach)
			{
				if (GameTime.missionElapsedTime >= _nextNote)
				{
					_nextNote = GameTime.missionElapsedTime + 20.0;
					Say("Hooks held: " + Util.Name(beside.Boarder) + " already lies alongside " + Util.Name(Target) + " on this side.");
				}
				return;
			}
			Say("Boarding of " + Util.Name(Target) + " given up: " + Util.Name(beside.Boarder) + " already lies alongside.");
			End("no room alongside", lost: false);
			return;
		}
		_path = path;
		_side = path.Side;
		_guard = new SpinGuard();
		SailLink.InSweeps(Boarder);
		_fendClock = 0f;
		Ramming.Fend(Boarder, Target, 0f, ref _fendClock);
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

	/// <summary>She is made fast: every frame she takes her place beside the ship she holds, which is never pushed or turned by it.</summary>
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
		if (_guard.Tripped(transform.eulerAngles.y, dt, Plugin.MaxHeldTurn.Value, 4.0))
		{
			Say(Util.Name(Target) + " swings too fast: the grapples are cut away.", both: true);
			Plugin.Log($"Spin guard: {Util.Name(Target)} held by {Util.Name(Boarder)}, hooks let go");
			Release();
			return;
		}
		Ramming.Fend(Boarder, Target, dt, ref _fendClock);
		if (hauling)
		{
			_path.Step(dt);
			if (_path.Done)
			{
				Plugin.Log($"Alongside: {Util.Name(Boarder)} on {Util.Name(Target)} after {_path.Time:0} s");
				StartFight();
			}
			else if (_path.Time > 90.0)
			{
				Say("The hooks do not hold: " + Util.Name(Boarder) + " cannot be hauled alongside " + Util.Name(Target) + ".");
				End("haul failed", lost: false);
				return;
			}
		}
		if (Phase == Phase.Done)
		{
			return;
		}
		Quaternion quaternion = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
		Vector3 position = transform.position + quaternion * (new Vector3((float)_path.X, 0f, (float)_path.Z) * Util.M2U);
		position.y = transform2.position.y;
		transform2.position = position;
		Vector3 eulerAngles = transform2.eulerAngles;
		eulerAngles.y = transform.eulerAngles.y + (float)_path.Yaw;
		transform2.eulerAngles = eulerAngles;
		try
		{
			Boarder._velocityInKnots = Target._velocityInKnots * Mathf.Cos((float)_path.Yaw * Mathf.Deg2Rad);
		}
		catch
		{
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
		if (!_defIsParty && !Util.Unarmed(Target))
		{
			_defWeight = Plugin.SailorWeight.Value;
		}
		Phase = Phase.Fighting;
		_clock = 0f;
		Plugin.Log($"Fight: {Attackers} {PartyName} of {Util.Name(Boarder)} vs {_defenders} {_defName} of {Util.Name(Target)}");
		Say(_defenders > 0
			? string.Format("BOARDING: {0} {1} storm {2}, defended by {3} {4}.", Attackers, PartyName.ToLowerInvariant(), Util.Name(Target), _defenders, _defIsParty ? _defName.ToLowerInvariant() : "crew")
			: string.Format("BOARDING: {0} {1} storm {2}: her crew of {3} offers no resistance.", Attackers, PartyName.ToLowerInvariant(), Util.Name(Target), Parties.Crew(Target)), both: true);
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
			party.Prize = true;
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
		if (Path != null)
		{
			Ramming.PartCompany(Boarder, Target);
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
