using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace TargetPortalController
{
	/// <summary>
	/// Controller support for the map-based portal mods: Smoothbrain's TargetPortal and RustyLaserGaming's Rusty Heathens
	/// Target Portal (whichever is installed). Those pick the portal under the mouse pointer; with a controller the map
	/// aims with its crosshair (the screen center) instead. This finds the portal nearest the crosshair, makes its icon
	/// bigger and names it, and travels there when you press the right stick (RS). The travel itself is the portal mod's
	/// own code (its checks and teleport), reached by reflection: none of its code is copied here.
	/// </summary>
	[BepInPlugin(Guid, Name, Version)]
	[BepInDependency(TargetPortalBackend.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(RustyBackend.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	public class Plugin : BaseUnityPlugin
	{
		public const string Guid = "BhimaJenkins.TargetPortalController", Name = "TargetPortalController", Version = "1.1.0";

		internal static ManualLogSource Log;
		internal static ConfigEntry<string> TravelButton;
		internal static ConfigEntry<float> AimRadius;
		internal static ConfigEntry<bool> ShowName;
		internal static ConfigEntry<bool> RustyTravelScreen;
		internal static IPortalBackend Backend;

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
			RustyTravelScreen = Config.Bind("Rusty Heathens", "Rusty Heathens travel screen", false,
				"Rusty Heathens Target Portal only: keep its custom travel screen (logo, vortex and lightning). Off shows the game's own loading screen. Takes effect on restart.");

			if (Chainloader.PluginInfos.ContainsKey(RustyBackend.Guid)) Backend = RustyBackend.TryCreate();
			else if (Chainloader.PluginInfos.ContainsKey(TargetPortalBackend.Guid)) Backend = TargetPortalBackend.TryCreate();
			if (Backend == null)
			{
				Log.LogWarning("Neither TargetPortal nor Rusty Heathens Target Portal (in a version this knows) is installed; controller travel is off.");
				return;
			}
			Log.LogInfo($"Controller travel for {Backend.Name}.");
			if (Backend is RustyBackend && !RustyTravelScreen.Value) RustyBackend.RemoveTravelScreen();
			new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
		}
	}

	/// <summary>What the crosshair code needs from a portal mod.</summary>
	internal interface IPortalBackend
	{
		string Name { get; }
		/// <summary>True while the mod's travel map is open (you walked into a portal).</summary>
		bool Picking { get; }
		/// <summary>The mod's portal icons on the map, each with the mod's own record of its portal.</summary>
		IEnumerable<KeyValuePair<Minimap.PinData, object>> Pins();
		/// <summary>Travel there with the mod's own code (its checks, closing the map, the teleport).</summary>
		void Travel(Minimap.PinData pin, object portal);
	}

	/// <summary>Smoothbrain's TargetPortal (Hexium).</summary>
	internal sealed class TargetPortalBackend : IPortalBackend
	{
		public const string Guid = "org.bepinex.plugins.targetportal";
		public string Name => "TargetPortal";

		private FieldInfo _teleporting, _activePins;
		private MethodInfo _handleClick;
		private Delegate _pick;
		private static Minimap.PinData _pin;
		private static ZDO _zdo;

		public static IPortalBackend TryCreate()
		{
			Type map = AccessTools.TypeByName("TargetPortal.Map");
			if (map == null) return null;
			var b = new TargetPortalBackend
			{
				_teleporting = AccessTools.Field(map, "Teleporting"),
				_activePins = AccessTools.Field(map, "activePins"),
				_handleClick = AccessTools.Method(map, "HandlePortalClick"),
			};
			Type getPortal = map.GetNestedType("GetPortal", BindingFlags.Public | BindingFlags.NonPublic);
			MethodInfo ours = typeof(TargetPortalBackend).GetMethod(nameof(Picked), BindingFlags.Public | BindingFlags.Static);
			try { if (getPortal != null) b._pick = Delegate.CreateDelegate(getPortal, ours); }
			catch (Exception e) { Plugin.Log.LogWarning($"TargetPortal's portal picker has changed: {e.Message}"); }
			return b._teleporting != null && b._activePins != null && b._handleClick != null && b._pick != null ? b : null;
		}

		/// <summary>Given to TargetPortal as its "which portal" question: the one under the crosshair.</summary>
		public static bool Picked(out Minimap.PinData pin, out ZDO portal)
		{
			pin = _pin;
			portal = _zdo;
			return pin != null && portal != null;
		}

		public bool Picking => _teleporting.GetValue(null) is bool b && b;

		public IEnumerable<KeyValuePair<Minimap.PinData, object>> Pins()
		{
			if (_activePins.GetValue(null) is IDictionary<Minimap.PinData, ZDO> pins)
				foreach (KeyValuePair<Minimap.PinData, ZDO> kv in pins)
					yield return new KeyValuePair<Minimap.PinData, object>(kv.Key, kv.Value);
		}

		public void Travel(Minimap.PinData pin, object portal)
		{
			_pin = pin;
			_zdo = portal as ZDO;
			try { _handleClick.Invoke(null, new object[] { _pick }); }
			finally { _pin = null; _zdo = null; }
		}
	}

	/// <summary>RustyLaserGaming's Rusty Heathens Target Portal (Thunderstore).</summary>
	internal sealed class RustyBackend : IPortalBackend
	{
		public const string Guid = "com.rustylasergaming.targetportal";
		public string Name => "Rusty Heathens Target Portal";

		private FieldInfo _current, _pickerSource, _pickerPins, _pinToPortal;
		private MethodInfo _travel;

		public static IPortalBackend TryCreate()
		{
			Type f = AccessTools.TypeByName("RustyHeathensTargetPortal.Features.PortalFeature");
			if (f == null) return null;
			var b = new RustyBackend
			{
				_current = AccessTools.Field(f, "current"),
				_pickerSource = AccessTools.Field(f, "pickerSource"),
				_pickerPins = AccessTools.Field(f, "pickerPins"),
				_pinToPortal = AccessTools.Field(f, "pinToPortal"),
				_travel = AccessTools.Method(f, "Travel"),
			};
			return b._current != null && b._pickerSource != null && b._pickerPins != null && b._pinToPortal != null && b._travel != null ? b : null;
		}

		private object Current => _current.GetValue(null);

		public bool Picking
		{
			get
			{
				object cur = Current;
				if (cur == null) return false;
				return _pickerSource.GetValue(cur) is UnityEngine.Object source && source != null
				       && _pickerPins.GetValue(cur) is ICollection pins && pins.Count > 0;
			}
		}

		public IEnumerable<KeyValuePair<Minimap.PinData, object>> Pins()
		{
			object cur = Current;
			if (cur != null && _pinToPortal.GetValue(cur) is IDictionary map)
				foreach (DictionaryEntry e in map)
					if (e.Key is Minimap.PinData pin) yield return new KeyValuePair<Minimap.PinData, object>(pin, e.Value);
		}

		public void Travel(Minimap.PinData pin, object portal)
		{
			object cur = Current;
			if (cur != null && portal != null) _travel.Invoke(cur, new[] { portal });
		}

		/// <summary>
		/// Takes out the mod's custom travel screen (its hooks on the HUD), so portal travel shows the game's own
		/// loading screen. Portals, the map and travel are untouched.
		/// </summary>
		public static void RemoveTravelScreen()
		{
			int removed = 0;
			foreach (string method in new[] { "Awake", "Update", "OnDestroy" })
			{
				MethodBase target = AccessTools.Method(typeof(Hud), method);
				Patches info = target != null ? Harmony.GetPatchInfo(target) : null;
				if (info == null) continue;
				var mine = new List<MethodInfo>();
				foreach (Patch p in info.Prefixes) if (Theirs(p)) mine.Add(p.PatchMethod);
				foreach (Patch p in info.Postfixes) if (Theirs(p)) mine.Add(p.PatchMethod);
				foreach (Patch p in info.Transpilers) if (Theirs(p)) mine.Add(p.PatchMethod);
				foreach (MethodInfo m in mine) { new Harmony(Owner(info, m)).Unpatch(target, m); removed++; }
			}
			Plugin.Log.LogInfo(removed > 0 ? "Rusty Heathens travel screen off: the game's own loading screen is used."
				: "Rusty Heathens travel screen hooks not found; nothing removed.");
		}

		private static bool Theirs(Patch p) => p.PatchMethod?.DeclaringType?.FullName == "RustyHeathensTargetPortal.PortalPresentation";

		private static string Owner(Patches info, MethodInfo m)
		{
			foreach (Patch p in info.Prefixes) if (p.PatchMethod == m) return p.owner;
			foreach (Patch p in info.Postfixes) if (p.PatchMethod == m) return p.owner;
			foreach (Patch p in info.Transpilers) if (p.PatchMethod == m) return p.owner;
			return Guid;
		}
	}

	internal static class Aim
	{
		private static Minimap.PinData _aimed;
		private static object _aimedPortal;
		private static bool _wasDouble;
		private static TMP_Text _label;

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
			if (m.m_mode != Minimap.MapMode.Large || !ZInput.IsGamepadActive() || !Plugin.Backend.Picking) { Clear(); return; }

			Minimap.PinData pin = Nearest(m, out object portal);
			if (pin != _aimed) { Clear(); Set(pin, portal); }
			Label(m);

			if (_aimed != null && m.inputDelay <= 0f && ZInput.GetButtonDown(Plugin.TravelButton.Value))
			{
				Minimap.PinData go = _aimed;
				object to = _aimedPortal;
				Clear();
				Plugin.Backend.Travel(go, to);   // the portal mod checks, closes the map and teleports you
			}
		}

		private static Minimap.PinData Nearest(Minimap m, out object portal)
		{
			portal = null;
			Vector3 at = m.ScreenToWorldPoint(new Vector3(Screen.width / 2f, Screen.height / 2f));
			float radius = m.m_removeRadius * (m.m_largeZoom * 2f) * Plugin.AimRadius.Value;
			float best = radius * radius;
			Minimap.PinData found = null;
			foreach (KeyValuePair<Minimap.PinData, object> kv in Plugin.Backend.Pins())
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
		private static void Set(Minimap.PinData pin, object portal)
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
			string name = _aimed.m_name;
			if (string.IsNullOrEmpty(name) && _aimedPortal != null)   // Rusty Heathens keeps the name on its own record
				name = AccessTools.Field(_aimedPortal.GetType(), "Tag")?.GetValue(_aimedPortal) as string;
			if (string.IsNullOrEmpty(name)) name = "Portal";
			_label.text = $"{name}\n<size=80%><color=#FFD27F>[RS]</color> Travel</size>";
			_label.gameObject.SetActive(true);
		}
	}
}
