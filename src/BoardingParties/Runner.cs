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
				Teams.Reset();
				TeamAi.Reset();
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
				Ui.Refresh();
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
						if (party.Declared && (!party.Prize || party.Hooks))
						{
							Weapons.Sync(listOfAllUnit, party);
						}
					}
				}
			}
			Jobs.Tick(deltaTime);
			Visuals.Tick(deltaTime);
			Teams.Tick(deltaTime);
			Boats.Tick(deltaTime);
			TeamVisuals.Tick(deltaTime);
			TeamAi.Tick(deltaTime);
			Haven.Tick(deltaTime);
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
