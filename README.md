# TargetPortalController

Controller support for the map-based portal mods:
[Rusty Heathens Target Portal](https://thunderstore.io/c/valheim/p/RustyLaserGaming/RustyHeathensTargetPortal/)
by RustyLaserGaming, and Smoothbrain's TargetPortal. It works with whichever one you have installed.

Those mods open the map when you walk into a portal, and you click the portal you want to travel to. With a
controller there's no mouse pointer to click with, so this add-on lets you pick with the map's crosshair instead:

- Move the map with the left stick and put the crosshair on a portal. Its icon grows and its name appears under the
  crosshair.
- Press the **right stick (RS)** to travel there.

Everything else is the portal mod's own: the portal list, the travel checks, the teleport itself. Mouse and keyboard
work exactly as before.

**With Rusty Heathens Target Portal**, the game's own loading screen is shown while you travel, in place of the
mod's custom travel screen. Turn **Rusty Heathens travel screen** on in the settings to keep it.

**Requires one of the two portal mods.** This add-on contains none of their code; it uses the portal mod's own travel
code. It's only needed on players' games (not the server).

This add-on exists only until the portal mods get controller support of their own. If they add it, this add-on will
be taken down. All credit for the portal mods goes to their authors.

## Settings

In the configuration manager:

- **Controller / Travel button**: the button that travels (default `JoyRStick`, pressing the right stick).
- **Controller / Aim radius**: how close to a portal the crosshair has to be (default 1.5).
- **Controller / Show portal name**: the name and button hint under the crosshair (default on).
- **Rusty Heathens / Rusty Heathens travel screen**: keep Rusty Heathens' custom travel screen (default off).
