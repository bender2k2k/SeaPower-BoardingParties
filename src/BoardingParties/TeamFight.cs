using System;

namespace BoardingParties;

internal enum Mood
{
	/// <summary>stops and lets the team aboard</summary>
	Compliant,
	/// <summary>runs on, barricades herself: no shots, but it takes long</summary>
	Obstructs,
	/// <summary>part of the crew fights with what it has</summary>
	Resists,
	/// <summary>a warship: the whole crew, a few armed at first and more every minute</summary>
	Warship,
	/// <summary>marines or a prize crew aboard</summary>
	Garrison
}

internal enum FightEnd
{
	None,
	Taken,
	Lost
}

/// <summary>A modern boarding team against the people of a ship, in steps of game time. No game types: shared with the bench.</summary>
internal sealed class TeamFight
{
	public const double ExchangeSeconds = 10.0;

	public readonly Mood Mood;

	public readonly int Crew;

	public int Team;

	/// <summary>defenders fallen or taken</summary>
	public int Down;

	public double Time;

	/// <summary>seconds of work left to hold the bridge, then the whole ship</summary>
	public readonly double BridgeAt, ShipAt;

	public bool BridgeTaken;

	private readonly double _teamWeight;

	private readonly double _menShare, _manWeight;

	private double _clock, _work;

	public TeamFight(Mood mood, int team, int crew, double teamWeight, Func<double> rnd, double garrisonWeight = -1)
	{
		Mood = mood;
		Team = team;
		Crew = Math.Max(0, crew);
		_teamWeight = teamWeight;
		switch (mood)
		{
		case Mood.Compliant:
			BridgeAt = 60 + 60 * rnd();
			ShipAt = BridgeAt + 60 + 90 * rnd();
			break;
		case Mood.Obstructs:
			BridgeAt = 180 + 180 * rnd();
			ShipAt = BridgeAt + 420 + 600 * rnd();
			break;
		case Mood.Resists:
			BridgeAt = 120 + 120 * rnd();
			ShipAt = BridgeAt + 180 + 240 * rnd();
			_menShare = 0.4;
			_manWeight = 0.35;
			break;
		case Mood.Warship:
			BridgeAt = 300 + 120 * rnd();
			ShipAt = BridgeAt + 900;
			_menShare = 1.0;
			_manWeight = 0.6;
			break;
		default:
			BridgeAt = 120;
			ShipAt = 300;
			_menShare = 1.0;
			_manWeight = garrisonWeight > 0 ? garrisonWeight : teamWeight;
			break;
		}
	}

	/// <summary>Defenders with a weapon in their hands now.</summary>
	public int Armed
	{
		get
		{
			int left = Math.Max(0, (int)Math.Round(Crew * _menShare) - Down);
			if (Mood != Mood.Warship)
			{
				return left;
			}
			// the watch on deck first, then the small-arms lockers are opened
			double share = 0.05 + 0.40 * (1.0 - Math.Exp(-Time / 180.0));
			return Math.Min(left, Math.Max(8, (int)Math.Ceiling(left * share)));
		}
	}

	/// <summary>The defenders give up when so many of them are down.</summary>
	private bool Broken => Down >= Math.Max(1.0, Math.Round(Crew * _menShare) * (Mood == Mood.Garrison ? 0.8 : 0.5));

	public FightEnd Step(double dt, Func<double> rnd)
	{
		if (Team <= 0)
		{
			return FightEnd.Lost;
		}
		Time += dt;
		_clock += dt;
		// a team that is fighting moves slowly through the ship
		double push = _teamWeight * Team, hold = _manWeight * Armed;
		bool fighting = _manWeight > 0.0 && Armed > 0 && !Broken;
		_work += dt * (fighting ? push / (push + 2.0 * hold) : 1.0);
		BridgeTaken |= _work >= BridgeAt;
		while (_clock >= ExchangeSeconds)
		{
			_clock -= ExchangeSeconds;
			if (_manWeight <= 0.0 || Armed <= 0 || Broken)
			{
				continue;
			}
			hold = _manWeight * Armed;
			push = _teamWeight * Team;
			if (rnd() < push / (push + hold))
			{
				Down++;
			}
			else if (--Team <= 0)
			{
				return FightEnd.Lost;
			}
		}
		// against a warship the ship is only hers when the crew gives up
		if (_manWeight > 0.0 && !Broken && (Mood == Mood.Warship || Mood == Mood.Garrison) && Armed > 0)
		{
			return FightEnd.None;
		}
		return _work >= ShipAt || (_manWeight > 0.0 && Broken && BridgeTaken) ? FightEnd.Taken : FightEnd.None;
	}
}
