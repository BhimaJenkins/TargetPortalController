using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace TargetPortalController
{
	/// <summary>
	/// Controller support for Smoothbrain's TargetPortal. TargetPortal picks the portal under the mouse pointer; with a
	/// controller the map aims with its crosshair (the screen center) instead. This finds the portal nearest the
	/// crosshair, makes its icon bigger and names it, and travels there when you press the right stick (RS). The travel
	/// itself is TargetPortal's own code (its item checks and teleport), reached by reflection: none of TargetPortal is
	/// copied here.
	/// </summary>
	[BepInPlugin(Guid, Name, Version)]
	[BepInDependency(TargetPortalGuid)]
	public class Plugin : BaseUnityPlugin
	{
		public const string Guid = "BhimaJenkins.TargetPortalController", Name = "TargetPortalController", Version = "1.0.0";
		private const string TargetPortalGuid = "org.bepinex.plugins.targetportal";

		internal static ManualLogSource Log;
		internal static ConfigEntry<string> TravelButton;
		internal static ConfigEntry<float> AimRadius;
		internal static ConfigEntry<bool> ShowName;

		private static FieldInfo _teleporting, _activePins;
		private static MethodInfo _handleClick;
		private static Delegate _pick;

		private void Awake()
		{
			Log = Logger;
			TravelButton = Config.Bind("Controller", "Travel button", "JoyRStick",
				"The controller button that travels to the portal under the map crosshair. JoyRStick is pressing the right stick (RS).");
			AimRadius = Config.Bind("Controller", "Aim radius", 1.5f,
				new ConfigDescription("How far from the crosshair a portal still counts as aimed at (1 = the same as a mouse click).",
					new AcceptableValueRange<float>(0.5f, 4f)));
			ShowName = Config.Bind("Controller", "Show portal name", true,
				"Show the aimed portal's name and the button to press under the crosshair.");

			Type map = AccessTools.TypeByName("TargetPortal.Map");
			if (map != null)
			{
				_teleporting = AccessTools.Field(map, "Teleporting");
				_activePins = AccessTools.Field(map, "activePins");
				_handleClick = AccessTools.Method(map, "HandlePortalClick");
				Type getPortal = map.GetNestedType("GetPortal", BindingFlags.Public | BindingFlags.NonPublic);
				MethodInfo ours = typeof(Aim).GetMethod(nameof(Aim.Picked), BindingFlags.Public | BindingFlags.Static);
				if (getPortal != null && ours != null)
					try { _pick = Delegate.CreateDelegate(getPortal, ours); }
					catch (Exception e) { Log.LogWarning($"TargetPortal's portal picker has changed: {e.Message}"); }
			}
			if (_teleporting == null || _activePins == null || _handleClick == null || _pick == null)
			{
				Log.LogWarning("This version of TargetPortal isn't one TargetPortalController knows; controller travel is off.");
				return;
			}
			new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
		}

		/// <summary>True while TargetPortal's travel map is open (you walked into a portal).</summary>
		internal static bool Teleporting => _teleporting.GetValue(null) is bool b && b;

		/// <summary>TargetPortal's portal icons on the map, each with its portal.</summary>
		internal static IDictionary<Minimap.PinData, ZDO> Pins => _activePins.GetValue(null) as IDictionary<Minimap.PinData, ZDO>;

		/// <summary>TargetPortal's own travel code, with our crosshair pick in place of its mouse pick.</summary>
		internal static void Travel() => _handleClick.Invoke(null, new object[] { _pick });
	}

	internal static class Aim
	{
		private static Minimap.PinData _aimed;
		private static ZDO _aimedPortal;
		private static bool _wasDouble;
		private static TMP_Text _label;

		/// <summary>Given to TargetPortal as its "which portal" question: the one under the crosshair.</summary>
		public static bool Picked(out Minimap.PinData pin, out ZDO portal)
		{
			pin = _aimed;
			portal = _aimedPortal;
			return pin != null && portal != null;
		}

		[HarmonyPatch(typeof(Minimap), nameof(Minimap.Update))]
		private static class Patch_Update
		{
			private static void Postfix(Minimap __instance)
			{
				try { Tick(__instance); }
				catch (Exception e) { Plugin.Log.LogWarning($"Aim: {e.Message}"); Clear(); }
			}
		}

		private static void Tick(Minimap m)
		{
			if (m.m_mode != Minimap.MapMode.Large || !ZInput.IsGamepadActive() || !Plugin.Teleporting) { Clear(); return; }

			Minimap.PinData pin = Nearest(m, out ZDO portal);
			if (pin != _aimed) { Clear(); Set(pin, portal); }
			Label(m);

			if (_aimed != null && m.inputDelay <= 0f && ZInput.GetButtonDown(Plugin.TravelButton.Value))
			{
				Plugin.Travel();   // TargetPortal checks your items, closes the map and teleports you
				Clear();
			}
		}

		private static Minimap.PinData Nearest(Minimap m, out ZDO portal)
		{
			portal = null;
			IDictionary<Minimap.PinData, ZDO> pins = Plugin.Pins;
			if (pins == null || pins.Count == 0) return null;
			Vector3 at = m.ScreenToWorldPoint(new Vector3(Screen.width / 2f, Screen.height / 2f));
			float radius = m.m_removeRadius * (m.m_largeZoom * 2f) * Plugin.AimRadius.Value;
			float best = radius * radius;
			Minimap.PinData found = null;
			foreach (KeyValuePair<Minimap.PinData, ZDO> kv in pins)
			{
				if (kv.Key == null || kv.Value == null) continue;
				Vector3 d = kv.Key.m_pos - at;
				d.y = 0f;
				if (d.sqrMagnitude >= best) continue;
				best = d.sqrMagnitude;
				found = kv.Key;
				portal = kv.Value;
			}
			return found;
		}

		/// <summary>The aimed portal's icon is shown double size (the game's own big-pin look) until you aim away.</summary>
		private static void Set(Minimap.PinData pin, ZDO portal)
		{
			_aimed = pin;
			_aimedPortal = portal;
			if (pin == null) return;
			_wasDouble = pin.m_doubleSize;
			pin.m_doubleSize = true;
		}

		private static void Clear()
		{
			if (_aimed != null) _aimed.m_doubleSize = _wasDouble;
			_aimed = null;
			_aimedPortal = null;
			if (_label != null) _label.gameObject.SetActive(false);
		}

		/// <summary>The portal's name and "[RS] Travel", just under the map crosshair.</summary>
		private static void Label(Minimap m)
		{
			if (!Plugin.ShowName.Value || m.m_gamepadCrosshair == null) { if (_label != null) _label.gameObject.SetActive(false); return; }
			if (_label == null)
			{
				var go = new GameObject("TargetPortalController_Label", typeof(RectTransform));
				go.transform.SetParent(m.m_gamepadCrosshair, false);
				var text = go.AddComponent<TextMeshProUGUI>();
				if (m.m_biomeNameLarge != null)
				{
					text.font = m.m_biomeNameLarge.font;
					text.fontSharedMaterial = m.m_biomeNameLarge.fontSharedMaterial;
				}
				text.fontSize = 22f;
				text.alignment = TextAlignmentOptions.Top;
				text.enableWordWrapping = false;
				text.raycastTarget = false;
				var rt = (RectTransform)go.transform;
				rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
				rt.pivot = new Vector2(0.5f, 1f);
				rt.sizeDelta = new Vector2(400f, 60f);
				rt.anchoredPosition = new Vector2(0f, -28f);
				_label = text;
			}
			if (_aimed == null) { _label.gameObject.SetActive(false); return; }
			string name = string.IsNullOrEmpty(_aimed.m_name) ? "Portal" : _aimed.m_name;
			_label.text = $"{name}\n<size=80%><color=#FFD27F>[RS]</color> Travel</size>";
			_label.gameObject.SetActive(true);
		}
	}
}
