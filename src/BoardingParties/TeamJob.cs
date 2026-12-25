using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

internal enum TeamPhase
{
	/// <summary>the helicopter flies out, or the ship closes, under the game's own control</summary>
	Transit,
	/// <summary>the helicopter comes over the deck; the boat runs in</summary>
	RunIn,
	/// <summary>men going down the rope or up the ladder</summary>
	Transfer,
	/// <summary>the team works through the ship</summary>
	Aboard,
	Done
}

/// <summary>A modern boarding: a team landed by rope from a helicopter, or sent across in a boat. The ships never touch or tow each other.</summary>
internal sealed class TeamJob
{
	private const float LaunchM = 1852f, StationM = 450f, NearM = 2500f;

	public readonly ObjectBase Carrier, Target;

	public readonly bool ByAir;

	public readonly Taskforce Side;

	public readonly string Nation, CarrierName, Uniform;

	/// <summary>under 120 t: she is her own boat</summary>
	public readonly bool Direct;

	public readonly bool Pirates;

	public TeamPhase Phase = TeamPhase.Transit;

	/// <summary>still in the helicopter or the boat, and on the target's deck</summary>
	public int Waiting, Landed;

	public Mover Mover;

	public TeamFight Fight;

	public Boats.Boat Boat;

	public Decks.Shape Deck;

	/// <summary>+1 starboard, -1 port: the side the boat takes</summary>
	public float BoatSide = 1f;

	/// <summary>boat not hers any more: the ship takes other orders, the boat goes on</summary>
	public bool ShipFree;

	private GoToWaypointTask _mine;

	private double _nextRoute, _nextNote, _nextMan, _start, _phaseStart, _nextReport, _nextHelm;

	private bool _bridgeSaid, _warned, _settled;

	private readonly int _sent;

	private static readonly System.Random Rnd = new System.Random();

	public TeamJob(ObjectBase carrier, ObjectBase target, int men)
	{
		Carrier = carrier;
		Target = target;
		ByAir = carrier is Helicopter;
		Side = carrier._taskforce;
		Direct = Teams.Fast(carrier);
		Pirates = !ByAir && MissionLink.Pirates(carrier) > 0;
		// pirates fly no flag
		Nation = Pirates ? null : NationOf(carrier);
		Uniform = Pirates ? "pir" : People.Team(Nation);
		CarrierName = Util.Name(carrier);
		Waiting = _sent = men;
		_start = _phaseStart = GameTime.missionElapsedTime;
	}

	public Helicopter Helo => Carrier as Helicopter;

	/// <summary>The mod moves the helicopter itself: over the ship, until the last man is down.</summary>
	public bool Flying => ByAir && Mover != null && (Phase == TeamPhase.RunIn || Phase == TeamPhase.Transfer);

	/// <summary>The carrier is still tied to the job.</summary>
	public bool HoldsCarrier => Phase != TeamPhase.Done && (ByAir ? Phase != TeamPhase.Aboard : !ShipFree);

	private static double Now => GameTime.missionElapsedTime;

	private static string NationOf(ObjectBase o)
	{
		try
		{
			string n = o.getNation();
			if (string.IsNullOrEmpty(n) && o is Helicopter h && h.getHomeBase() != null)
			{
				n = h.getHomeBase().getNation();
			}
			return n;
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Where the boat is lowered, or the small craft starts her run. Pirates send their skiff from far: the mother ship is slow.</summary>
	private float RunM => Direct ? 700f : Pirates ? 7400f : LaunchM;

	private float Weight => Plugin.TeamWeight.Value * (Pirates ? 0.6f : 1f);

	private bool _contested;

	private bool Held => Parties.Of(Target).Prize && Parties.Of(Target).Men > 0;

	private float Gap => Util.DistanceM(Carrier, Target);

	public void Say(string text, bool both = false)
	{
		// the carrier may be gone, or of no use as a label, once the team is aboard
		ObjectBase from = Carrier != null && !Carrier.IsDestroyed ? Carrier : Target;
		if (from != null)
		{
			Util.Alert(from, text);
		}
		if (both && Target != null && Target._taskforce != Side)
		{
			Util.Alert(Target, text);
		}
	}

	public void Tick(float dt)
	{
		if (Phase == TeamPhase.Done)
		{
			return;
		}
		if (!Util.Alive(Target))
		{
			TargetGone();
			return;
		}
		bool contested = Phase == TeamPhase.Transit && Teams.Contested(Target, Side);
		_contested |= contested;
		if (_contested && !contested && Phase == TeamPhase.Transit && !Parties.Of(Target).Prize && Util.Unarmed(Target))
		{
			Say(Util.Name(Target) + " has thrown the boarders out by herself: nobody is needed.");
			End("defended by her crew", 0);
			return;
		}
		if (Target._taskforce == Side && !contested)
		{
			Say(Util.Name(Target) + " is ours already.");
			End("target is ours", Landed);
			return;
		}
		if (Phase != TeamPhase.Aboard && !Util.Alive(Carrier) && (ByAir || Phase == TeamPhase.Transit))
		{
			CarrierGone();
			return;
		}
		if (Util.Alive(Carrier) && Carrier._taskforce != Side && Phase != TeamPhase.Aboard)
		{
			End("carrier changed sides", 0);
			return;
		}
		React();
		SpareHer();
		if (Direct && (Phase == TeamPhase.RunIn || Phase == TeamPhase.Transfer) && Carrier.IsPlayerObject && NewOrders())
		{
			Say($"{CarrierName} is ordered away from {Util.Name(Target)}{(Landed > 0 ? $": {Landed} men are already aboard" : "")}.");
			if (Landed <= 0)
			{
				End("new orders", 0);
				return;
			}
			StandOff();
			StartWork();
		}
		switch (Phase)
		{
		case TeamPhase.Transit:
			if (ByAir)
			{
				FlyOut();
			}
			else
			{
				CloseIn();
			}
			break;
		case TeamPhase.RunIn:
			if (ByAir)
			{
				OverDeck();
			}
			else
			{
				RunBoat(dt);
				Station();
			}
			break;
		case TeamPhase.Transfer:
			if (!ByAir)
			{
				RunBoat(dt);
				Station();
			}
			TransferMen();
			break;
		case TeamPhase.Aboard:
			if (!ByAir)
			{
				RunBoat(dt);
				Station();
			}
			Work(dt);
			break;
		}
	}

	/// <summary>What the target does when she sees them coming. The player's own ships are left to the player.</summary>
	private void React()
	{
		if (Target.IsPlayerObject || !Util.Unarmed(Target) || Phase == TeamPhase.Transit && Gap > 3704f)
		{
			return;
		}
		// a prize crew does not wait for the people who come to take her back
		Mood mood = Held ? Mood.Obstructs : MissionLink.MoodOf(Target);
		bool first = !_warned;
		if (first || Now >= _nextHelm)
		{
			// her own route would set the speed again: she keeps to what she has decided
			_warned = true;
			_nextHelm = Now + 20.0;
			Helm(mood == Mood.Compliant || Fight != null && Fight.BridgeTaken ? 0 : 5);
		}
		if (!first)
		{
			return;
		}
		string name = Util.Name(Target);
		Say(mood == Mood.Compliant ? name + " stops her engines and waits for the boarding team."
			: name + " does not answer and holds her course at full speed.");
	}

	private double _nextSpare;

	/// <summary>The AI does not fire on a ship its own men are boarding.</summary>
	private void SpareHer()
	{
		if (Side == Globals._playerTaskforce || Phase == TeamPhase.Transit || Now < _nextSpare)
		{
			return;
		}
		_nextSpare = Now + 4.0;
		foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
		{
			if (o == null || o._taskforce != Side || o._currentEngageTasks == null)
			{
				continue;
			}
			for (int i = o._currentEngageTasks.Count - 1; i >= 0; i--)
			{
				if (o._currentEngageTasks[i]._targetObject == Target)
				{
					o.RemoveEngageTask(i);
				}
			}
			foreach (WeaponSystem w in o._obp._weaponSystems)
			{
				if (w._executingEngageTask && w._targetObject == Target)
				{
					w.EndEngageTask();
				}
			}
		}
	}

	/// <summary>Her men are over: the small craft draws off and is free.</summary>
	private void StandOff()
	{
		if (Direct && !ShipFree)
		{
			ShipFree = true;
			Text("");
			Boats.SendHome(Boat, Carrier);
			Boat = null;
			Mover = null;
		}
	}

	private void Helm(int telegraph)
	{
		try
		{
			if (Target.getTelegraph() != telegraph)
			{
				Target.setTelegraph(telegraph);
			}
		}
		catch
		{
		}
	}

	// ---------------------------------------------------------------- orders to the carrier under the game's own control

	private void Route(Vector3 at)
	{
		try
		{
			Carrier.RemoveWaypoints();
			WaypointData wp = new WaypointData
			{
				_heightState = WaypointData.WaypointHeightState.Current,
				_allowFormationManeuver = false,
				_geoposition = Utils.worldPositionFromUnityToLongLat(at, Globals._currentCenterTile)
			};
			_mine = Carrier.SetWaypointTask(wp);
		}
		catch (Exception ex)
		{
			Plugin.Log("Route: " + ex.Message);
		}
	}

	/// <summary>The player (or the AI) has given the carrier something else to do.</summary>
	private bool NewOrders()
	{
		try
		{
			if (ByAir && Carrier.CurrentOrder.Value.OrderType == Order.Type.ReturnToBase)
			{
				return true;
			}
			if (Carrier._userRoot == null)
			{
				return false;
			}
			foreach (var vm in Carrier._userRoot.TaskViewModels)
			{
				if (vm?.Task != null && !ReferenceEquals(vm.Task, _mine))
				{
					return true;
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	private Vector3 Lead(float speedKn)
	{
		Vector3 p = Target.transform.position;
		p.y = 0f;
		float s = Mathf.Max(5f, speedKn) * Util.Kn;
		return p + Util.Velocity(Target) * Mathf.Min(600f, Gap / s);
	}

	private void FlyOut()
	{
		Helicopter h = Helo;
		if (!h._isInFlight || !h.HasControl)
		{
			End("the helicopter is not in the air", 0);
			return;
		}
		if (_mine != null && NewOrders())
		{
			Say("Boarding of " + Util.Name(Target) + " called off: the helicopter has other orders.");
			End("new orders", 0);
			return;
		}
		if (Now - _start > 7200.0)
		{
			Say("Boarding of " + Util.Name(Target) + " called off: the helicopter cannot reach her.");
			End("timeout", 0);
			return;
		}
		if (Gap > NearM)
		{
			if (Now >= _nextRoute)
			{
				_nextRoute = Now + 15.0;
				h.DesiredAltitude.Value = 60f * Util.M2U;
				Route(Lead(110f));
				Text("Boarding team to " + Util.Name(Target));
			}
			return;
		}
		if (Teams.Contested(Target, Side))
		{
			// others are fighting aboard her: circle out of the way until it is decided
			if (Now >= _nextRoute)
			{
				_nextRoute = Now + 15.0;
				Vector3 off = h.transform.position - Target.transform.position;
				off.y = 0f;
				Route(Target.transform.position + Quaternion.Euler(0f, 40f, 0f) * off.normalized * (2300f * Util.M2U));
				Text("Waiting near " + Util.Name(Target));
			}
			if (Now >= _nextNote)
			{
				_nextNote = Now + 180.0;
				Say(CarrierName + " waits: others are aboard " + Util.Name(Target) + ".");
			}
			return;
		}
		string no = Teams.Refuse(Carrier, Target, final: true);
		if (no != null)
		{
			Say("Boarding of " + Util.Name(Target) + " called off: " + no + ".");
			End(no, 0);
			return;
		}
		Deck = Decks.Of(Target);
		Vector3 d = (h.transform.position - Target.transform.position) * Util.U2M;
		Vector3 v = h.transform.forward * (h._velocityInKnots * Util.Kn);
		Mover = new Mover(d.x, h.transform.position.y * Util.U2M, d.z, v.x, v.z, h.transform.eulerAngles.y)
		{
			MaxSpeed = Mathf.Clamp(h._hp._maxSpeedSeaLevel * 0.8f, 60f, 150f) * Util.Kn,
			Accel = 2.2
		};
		h.RemoveWaypoints();
		_mine = null;
		Go(TeamPhase.RunIn);
		Plugin.Log($"Helicopter {CarrierName}: run in on {Util.Name(Target)} from {Gap:0} m");
	}

	/// <summary>Called after each physics step of the helicopter: the mod's own flight replaces the game's.</summary>
	public void Fly(float dt)
	{
		if (!Flying || dt <= 0f || Target == null)
		{
			return;
		}
		Helicopter h = Helo;
		UnityEngine.Transform t = Target.transform;
		Vector3 sv = Util.Velocity(Target) * Util.U2M;
		Mover.Step(dt, sv.x, sv.z, t.eulerAngles.y, 0, Deck.Spot.Z, Deck.Spot.Hover, 60);
		h.transform.position = new Vector3(t.position.x + (float)Mover.X * Util.M2U, (float)Mover.Y * Util.M2U, t.position.z + (float)Mover.Z * Util.M2U);
		// nose down when she accelerates, nose up when she brakes
		float along = (float)(Mover.VX * Math.Sin(Mover.Heading * Math.PI / 180.0) + Mover.VZ * Math.Cos(Mover.Heading * Math.PI / 180.0));
		float pitch = float.IsNaN(_along) ? 0f : Mathf.Clamp((along - _along) / dt * 3f, -8f, 8f);
		_along = along;
		_pitch = Mathf.MoveTowards(_pitch, pitch, 8f * dt);
		h.transform.eulerAngles = new Vector3(_pitch, (float)Mover.Heading, 0f);
		h._velocityInKnots = along / Util.Kn;
	}

	private float _pitch, _along = float.NaN;

	private void OverDeck()
	{
		if (NewOrders())
		{
			Say("Boarding of " + Util.Name(Target) + " called off: the helicopter has other orders.");
			End("new orders", 0);
			return;
		}
		if (Now - _phaseStart > 900.0)
		{
			Say("Boarding of " + Util.Name(Target) + " called off: the helicopter cannot keep over her deck.");
			End("no hover", 0);
			return;
		}
		Text("Over " + Util.Name(Target));
		if (Mover.Dist < 5.0 && Mover.RelSpeed < 1.5 && Math.Abs(Mover.Y - Deck.Spot.Hover) < 1.5)
		{
			bool winch = Deck.Spot.Rope > 27.5;
			Say($"{CarrierName} hovers over {Util.Name(Target)}: {Waiting} men go down {(winch ? "by winch" : "the rope")}.", both: true);
			_nextMan = Now + 5.0;
			Go(TeamPhase.Transfer);
			TeamVisuals.Start(this);
		}
	}

	private void Text(string s)
	{
		try
		{
			if (Carrier.CurrentOrderText.Value != s)
			{
				Carrier.CurrentOrderText.Value = s;
			}
		}
		catch
		{
		}
	}

	// ---------------------------------------------------------------- ship and boat

	private void CloseIn()
	{
		if (_mine != null && NewOrders())
		{
			Say("Boarding of " + Util.Name(Target) + " called off: new course ordered.");
			End("new orders", 0);
			return;
		}
		if (Now - _start > 10800.0)
		{
			Say("Boarding of " + Util.Name(Target) + " called off: we cannot come up with her.");
			End("timeout", 0);
			return;
		}
		if (Gap > RunM)
		{
			Station();
			Text("Closing " + Util.Name(Target) + (Direct ? " to board her" : " to send the boat"));
			return;
		}
		string no = Teams.Refuse(Carrier, Target, final: true);
		if (no != null)
		{
			Station();
			if (Now >= _nextNote)
			{
				_nextNote = Now + 120.0;
				Say((Direct ? CarrierName : "The boat") + " waits: " + no + ".");
			}
			return;
		}
		if (!Direct && Carrier._velocityInKnots > 15f)
		{
			Station();
			return;
		}
		Deck = Decks.Of(Target);
		Vector3 d = (Carrier.transform.position - Target.transform.position) * Util.U2M;
		d.y = 0f;
		if (Direct)
		{
			RunInHerself(d);
			return;
		}
		// she lowers it on the side towards the target
		Vector3 right = Carrier.transform.right;
		float side = Vector3.Dot(right, -d) >= 0f ? 1f : -1f;
		d += right * (side * (Util.SizeM(Carrier).y * 0.5f + 3f));
		Vector3 v = Util.Velocity(Carrier) * Util.U2M;
		Mover = new Mover(d.x, 0, d.z, v.x, v.z, Carrier.transform.eulerAngles.y) { Boat = true, MaxSpeed = 30f * Util.Kn, Accel = 2.0 };
		BoatSide = Vector3.Dot(Target.transform.right, d) >= 0f ? 1f : -1f;
		Boat = Boats.Launch(Carrier, Target, Mover, Waiting, Nation, Uniform);
		if (Boat == null)
		{
			Mover = null;
			Say("The boat cannot be lowered.");
			End("no boat", 0);
			return;
		}
		Say($"Boat away: {Waiting} men from {CarrierName} to {Util.Name(Target)}.", both: true);
		Go(TeamPhase.RunIn);
		TeamVisuals.Start(this);
	}

	private void RunInHerself(Vector3 d)
	{
		float max = 25f;
		try
		{
			max = Carrier.MaxForwardSpeedInKnots;
		}
		catch
		{
		}
		Vector3 v = Util.Velocity(Carrier) * Util.U2M;
		Mover = new Mover(d.x, 0, d.z, v.x, v.z, Carrier.transform.eulerAngles.y) { Boat = true, MaxSpeed = Mathf.Clamp(max, 10f, 40f) * Util.Kn, Accel = 2.0 };
		BoatSide = Vector3.Dot(Target.transform.right, d) >= 0f ? 1f : -1f;
		Carrier.RemoveWaypoints();
		_mine = null;
		Boat = Boats.Adopt((Vessel)Carrier, Target, Mover, Waiting);
		Text("Running in on " + Util.Name(Target));
		Say($"{CarrierName} runs in on {Util.Name(Target)} with {Waiting} men.", both: true);
		Go(TeamPhase.RunIn);
		TeamVisuals.Start(this);
	}

	/// <summary>The ship keeps about 450 m off the target's beam while her boat is away, unless she is given something else to do.</summary>
	private void Station()
	{
		if (ShipFree || !Util.Alive(Carrier) || Direct && Phase != TeamPhase.Transit)
		{
			return;
		}
		if (_mine != null && NewOrders())
		{
			ShipFree = true;
			Plugin.Log(CarrierName + " has other orders: the boat goes on alone");
			return;
		}
		if (Now < _nextRoute)
		{
			return;
		}
		_nextRoute = Now + 20.0;
		UnityEngine.Transform t = Target.transform;
		Vector3 fwd = t.forward, right = t.right;
		fwd.y = right.y = 0f;
		Vector3 off = Carrier.transform.position - t.position;
		float side = Vector3.Dot(off, right) >= 0f ? 1f : -1f;
		float tkn = Mathf.Max(0f, Target._velocityInKnots), max = 20f;
		try
		{
			max = Carrier.MaxForwardSpeedInKnots;
		}
		catch
		{
		}
		int tele;
		if (Direct && Gap > RunM)
		{
			// a chase: no slowing down before the last cable
			_nextRoute = Now + 10.0;
			Route(Lead(max * 0.9f));
			tele = 5;
		}
		else if (Gap > 1200f)
		{
			Route(Lead(max * 0.8f) + right * (side * StationM * Util.M2U));
			tele = Mathf.Clamp(Mathf.CeilToInt((tkn + 8f) / Mathf.Max(5f, max) * 5f), 2, 5);
		}
		else
		{
			Route(t.position + right * (side * StationM * Util.M2U) + fwd * ((300f + tkn * Util.Kn * 60f) * Util.M2U));
			tele = tkn < 1.5f ? (Gap > 700f ? 1 : 0) : Mathf.Clamp(Mathf.RoundToInt(tkn / Mathf.Max(5f, max) * 5f), 1, 5);
		}
		try
		{
			if (Carrier.getTelegraph() != tele)
			{
				Carrier.setTelegraph(tele);
			}
		}
		catch
		{
		}
	}

	private void RunBoat(float dt)
	{
		if (Mover == null)
		{
			return;
		}
		Vector3 sv = Util.Velocity(Target) * Util.U2M;
		float x = Util.SizeM(Target).y * 0.5f + 2.2f;
		if (Direct)
		{
			Vector3 ahead = Target.transform.forward;
			x += Util.SizeM(Carrier).y * 0.5f - 1.2f + (float)Mover.Wide(ahead.x * Mover.X + ahead.z * Mover.Z - Deck.LadderZ);
		}
		x *= BoatSide;
		Mover.Step(dt, sv.x, sv.z, Target.transform.eulerAngles.y, x, Deck.LadderZ, 0, 0);
		if (BoatLost() || Phase == TeamPhase.Aboard)
		{
			return;
		}
		if (Phase != TeamPhase.RunIn)
		{
			return;
		}
		if (Target._velocityInKnots > Plugin.BoatMaxKnots.Value + 3f)
		{
			Say(Util.Name(Target) + (Direct ? $" is too fast: {CarrierName} gives up." : " is too fast for the boat: it turns back."));
			End("too fast", 0);
		}
		else if (Now - _phaseStart > (Pirates && !Direct ? 2700.0 : 1200.0))
		{
			Say((Direct ? CarrierName : "The boat") + " cannot come alongside " + Util.Name(Target) + (Direct ? "." : ": it turns back."));
			End("boat timeout", 0);
		}
		else if (Mover.Dist < 3.0 && Mover.RelSpeed < 1.5)
		{
			Say($"{(Direct ? CarrierName : "The boat")} is alongside {Util.Name(Target)}: {Waiting} men go up the ladder.", both: true);
			_nextMan = Now + 8.0;
			Go(TeamPhase.Transfer);
		}
	}

	/// <summary>The boat is a unit like any other: whoever sinks it (the target, her escort, an aircraft) drowns the men still in it.</summary>
	private bool BoatLost()
	{
		if (Boat == null || Boat.Alive)
		{
			return false;
		}
		Boat = null;
		int lost = Waiting;
		Waiting = 0;
		if (lost > 0)
		{
			Say(Direct ? $"{CarrierName} is lost with the {lost} men still in her." : $"The boat of {CarrierName} is sunk with {lost} men.", both: true);
		}
		else
		{
			Say(Direct ? $"{CarrierName} is lost alongside {Util.Name(Target)}." : $"The boat of {CarrierName} is sunk alongside {Util.Name(Target)}.");
		}
		if (Phase == TeamPhase.Aboard)
		{
			return true;
		}
		if (Landed <= 0)
		{
			End("boat destroyed", 0);
			return true;
		}
		StartWork();
		return true;
	}

	// ---------------------------------------------------------------- men going aboard

	private void TransferMen()
	{
		if (Phase != TeamPhase.Transfer)
		{
			return;
		}
		if (ByAir)
		{
			if (NewOrders())
			{
				Say($"The helicopter is ordered away with {Waiting} men still in it.");
				Leave(false);
				if (Landed > 0)
				{
					StartWork();
				}
				else
				{
					End("new orders", 0);
				}
				return;
			}
			if (Mover.Dist > 12.0)
			{
				_nextMan = Math.Max(_nextMan, Now + 3.0);
			}
		}
		if (Target._velocityInKnots > (ByAir ? Plugin.HeloMaxKnots.Value : Plugin.BoatMaxKnots.Value) + 4f && Landed == 0)
		{
			Say(Util.Name(Target) + " gathers way: nobody can go aboard.");
			End("too fast", 0);
			return;
		}
		double every = !ByAir ? 10.0 : Deck.Spot.Rope > 27.5 ? 15.0 : 4.0;
		while (Waiting > 0 && Now >= _nextMan)
		{
			_nextMan += every;
			Waiting--;
			bool shot = Util.Unarmed(Target) && !Held ? MissionLink.MoodOf(Target) == Mood.Resists && Rnd.NextDouble() < 0.06 : Rnd.NextDouble() < 0.15;
			if (shot)
			{
				Plugin.Log("One man hit going aboard " + Util.Name(Target));
			}
			else
			{
				Landed++;
			}
		}
		if (Boat != null)
		{
			Boats.Aboard(Boat, Waiting);
		}
		if (Waiting > 0)
		{
			return;
		}
		if (Landed <= 0)
		{
			Say("The boarding team of " + CarrierName + " is lost before it sets foot on " + Util.Name(Target) + ".", both: true);
			End("lost on the way aboard", 0);
			return;
		}
		if (ByAir)
		{
			Leave(true);
		}
		StandOff();
		StartWork();
	}

	/// <summary>The helicopter climbs away to wait half a mile off the beam, free for other orders.</summary>
	private void Leave(bool route)
	{
		Helicopter h = Helo;
		Settle();
		Mover = null;
		if (!Util.Alive(h))
		{
			return;
		}
		try
		{
			h.transform.eulerAngles = new Vector3(0f, h.transform.eulerAngles.y, 0f);
			h.DesiredAltitude.Value = 60f * Util.M2U;
			Text("");
			if (route)
			{
				if (!h.IsPlayerObject && h.getHomeBase() != null)
				{
					h.setOrder(Order.Type.ReturnToBase, h.getHomeBase(), displayOrderText: false);
				}
				else
				{
					Route(h.transform.position + Target.transform.right * (900f * Util.M2U));
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log("Leave: " + ex.Message);
		}
	}

	/// <summary>The men who are not in the helicopter or the boat any more are off the carrier's strength.</summary>
	private void Settle()
	{
		if (!_settled)
		{
			_settled = true;
			Teams.Spend(Carrier, _sent - Waiting);
		}
	}

	private void StartWork()
	{
		Settle();
		int crew;
		Mood mood;
		Party party = Parties.Of(Target);
		if (party.Prize && party.Men > 0)
		{
			mood = Mood.Garrison;
			crew = party.Men;
		}
		else if (MissionLink.Pirates(Target) > 0 && Teams.Aboard(Target) > 0)
		{
			mood = Mood.Garrison;
			crew = Teams.Aboard(Target);
		}
		else
		{
			crew = Parties.Crew(Target) + (party.Declared && !party.Sail && !party.Prize ? party.Men : 0);
			mood = Util.Unarmed(Target) ? MissionLink.MoodOf(Target) : Mood.Warship;
		}
		Fight = new TeamFight(mood, Landed, crew, Weight, Rnd.NextDouble, Plugin.TeamWeight.Value * (party.Prize ? party.Worth : MissionLink.Pirates(Target) > 0 ? 0.6 : 1.0));
		Go(TeamPhase.Aboard);
		_nextReport = Now + 120.0;
		Plugin.Log($"Team aboard {Util.Name(Target)}: {Landed} men, {mood}, crew {crew}; bridge {Fight.BridgeAt:0} s, ship {Fight.ShipAt:0} s");
		Say(string.Format("BOARDING: {0} men are aboard {1}{2}", Landed, Util.Name(Target), mood switch
		{
			Mood.Compliant => ": her crew offers no resistance.",
			Mood.Obstructs => ": her crew has locked itself in the engine room.",
			Mood.Resists => ": part of her crew fights back!",
			Mood.Garrison => $", held by {crew} men.",
			_ => $", a warship with {crew} people: they have only minutes before the alarm is answered."
		}), both: true);
	}

	private void Work(float dt)
	{
		if (Fight.Mood == Mood.Garrison && Parties.Of(Target).Prize)
		{
			Parties.Of(Target).Men = Math.Max(0, Fight.Crew - Fight.Down);
		}
		FightEnd end = Fight.Step(dt, Rnd.NextDouble);
		Landed = Fight.Team;
		string name = Util.Name(Target);
		if (end == FightEnd.Lost)
		{
			Say($"BOARDING REPULSED: the team from {CarrierName} is overwhelmed aboard {name}.", both: true);
			Plugin.Log($"Team lost aboard {name} after {Fight.Time:0} s, {Fight.Down} of the crew down");
			if (!Parties.Of(Target).Prize && MissionLink.Pirates(Target) > 0)
			{
				Teams.Spend(Target, Fight.Down);
			}
			End("repulsed", 0);
			return;
		}
		if (Fight.BridgeTaken && !_bridgeSaid)
		{
			_bridgeSaid = true;
			Say($"The bridge of {name} is ours: {Landed} men go on to the engine room.", both: true);
			_nextHelm = 0.0;
		}
		if (end == FightEnd.Taken)
		{
			int men = Landed;
			if (Prize.Take(Target, Side, Nation, men, Pirates ? "Pirates" : "Boarding team", Pirates ? 0.6f : 1f))
			{
				bool back = !ByAir && Util.Alive(Carrier);
				Say($"FREED: {name} is back in the hands of her crew, under her own flag{(back ? $"; the {men} men return to {CarrierName}" : "")}.", both: true);
				End("freed", 0);
				if (back)
				{
					Teams.Rejoin(Carrier, men);
				}
				return;
			}
			Say($"CAPTURED: {name} has been taken by the team from {CarrierName}; {men} men stay aboard.", both: false);
			Util.Alert(Target, Pirates ? $"{name} is in the hands of pirates: she stops and hauls her flag down." : $"{name} is taken: she stops and hoists our colours.");
			End("captured", men);
			return;
		}
		if (Now >= _nextReport)
		{
			_nextReport = Now + 120.0;
			if (Fight.Mood >= Mood.Resists)
			{
				Say($"Aboard {name}: {Landed} of our men against {Fight.Armed} armed.");
			}
		}
	}

	// ---------------------------------------------------------------- the end

	private void TargetGone()
	{
		if (Phase == TeamPhase.Aboard || Landed > 0)
		{
			Say($"The boarding team from {CarrierName} is lost with the ship it was on.");
		}
		End("target lost", 0);
	}

	private void CarrierGone()
	{
		Plugin.Log("Carrier lost: " + CarrierName);
		Waiting = 0;
		if (Landed > 0)
		{
			Say($"{CarrierName} is lost: {Landed} men are alone aboard {Util.Name(Target)}.", both: true);
			Settle();
			Mover = null;
			StartWork();
			return;
		}
		End("carrier lost", 0);
	}

	private void Go(TeamPhase p)
	{
		Phase = p;
		_phaseStart = Now;
	}

	/// <summary>stay: men that remain aboard the target (or are lost there); the others are back with the ship.</summary>
	public void End(string why, int stay)
	{
		if (Phase == TeamPhase.Done)
		{
			return;
		}
		TeamPhase was = Phase;
		Phase = TeamPhase.Done;
		TeamVisuals.Stop(this);
		Boats.SendHome(Boat, Carrier);
		Boat = null;
		Settle();
		if (_warned && Util.Alive(Target) && Target._taskforce != Side && !Target.IsPlayerObject)
		{
			// left alone, she goes on her way
			Helm(3);
		}
		try
		{
			if (Util.Alive(Carrier) && (ByAir ? was != TeamPhase.Aboard : !ShipFree))
			{
				Text("");
				if (ByAir)
				{
					Carrier.DesiredAltitude.Value = 60f * Util.M2U;
				}
				if (why != "new orders")
				{
					Carrier.RemoveWaypoints();
				}
			}
		}
		catch
		{
		}
		Mover = null;
		Plugin.Log($"Team of {CarrierName} -> {Util.Name(Target)} ended in {was}: {why} (aboard {stay}, not landed {Waiting})");
	}
}
