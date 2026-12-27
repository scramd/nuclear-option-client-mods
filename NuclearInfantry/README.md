<img src="docs/assets/icon.png" alt="NuclearInfantry" width="96" height="96">

# NuclearInfantry

NuclearInfantry animates the UH-90 Ibis's passengers during base captures in Nuclear Option 0.35. Land with infantry in range of a neutral or hostile capturable base and come to a stop. Once the wheels bear weight and the aircraft contributes to capture, the passengers stand, run out in pairs and kneel facing outwards.

The stock **Troops** preset seats eight soldiers in the rear bay, four on each bench, with a launcher up front. The pair nearest the ramp moves first. All four pairs form a tight horseshoe behind the engines, leaving a clear lane back to the ramp. Fitting a second infantry mount in place of the launcher adds a separate team that uses the side doors and guards the flanks. The mod reads the people and equipment from each loaded bay and moves those same passengers. Empty bays and cargo stay as they are.

The squad keeps watch through the neutral phase of a hostile takeover. When the base is yours, pairs retrace their routes under cover. Each exit's last pair waits for the others to sit down, then boards and lets the door close. A very quick capture still gives the passengers time to reach their positions.

- Passengers take shorter steps in the aisle, step across the ramp edge and settle into a kneel. Their legs absorb the slope while the upper body stays upright. On recall they look toward the aircraft, shift onto the trailing boot and take their first stride while still rising. The game’s pilot run supplies the rhythm and hip, shoulder and boot motion when available.
- Lifting off early restores the seated pose immediately. Normal flight and friendly landings keep the game's original cabin.
- This is a local visual effect on your aircraft, or the aircraft you follow when you have no live aircraft. The game still owns the crew, capture strength, base ownership, damage, weapons and networking. The guards do not shoot.
- The routes use short ground and obstacle checks. They can stop short near walls and ledges. Small intersections with the aircraft or uneven ground are possible. Unsupported passenger layouts and renderers with another vertex override keep their stock appearance.

## Installation

Install BepInEx 5. Extract the `NuclearInfantry` folder from `NuclearInfantry.zip` into `BepInEx/plugins/`. The repository's all-mod installer and both NOMM modpacks also include NuclearInfantry.

The game generates `BepInEx/config/com.scramd.nuclearinfantry.cfg`. Turn off **General / Enabled** to restore the normal cabin, including during a capture.

## Build and checks

Use the repository's normal game and BepInEx references. From the repository root with `NO_MANAGED_DIR` and `NO_BEPINEX_CORE_DIR` set, build the plugin and its separate timing and stride checks.

```sh
dotnet build NuclearInfantry/NuclearInfantry.csproj -c Release
dotnet build NuclearInfantry/tests/InfantryChecks.csproj -c Release
dotnet NuclearInfantry/tests/bin/Release/net10.0/InfantryChecks.dll
```

The only runtime file is `NuclearInfantry/bin/Release/NuclearInfantry.dll`. The plugin bundles no models, animations or textures. It leaves the game’s camera, capture HUD and audio alone.

[ClientApiCheck](../tests/ClientApiCheck/README.md) includes NuclearInfantry by default. To check just this plugin after building the checker, pass its name as the fourth argument.

```sh
dotnet tests/ClientApiCheck/bin/Release/net10.0/ClientApiCheck.dll . "$NO_MANAGED_DIR" tests/api-contract.json NuclearInfantry
```

For an authorized [isolated client run](../tests/SMOKE-TESTS.md), use a rear troop bay with other cargo forward, the front bay alone, both bays and no troops. Compare the occupants before landing with the deployed group and inspect the empty benches. Watch the last step off the ramp from the side. Check that the first returning step flows out of the kneel without a standing pause and the last pair covers the others until they sit. Check a low hover, taxiing, a friendly landing, a contested base, the change to friendly ownership, an early takeoff, disabling mid-run, a change of aircraft and a scene exit. Check that the ordinary cabin returns and the unmodified game still controls capture.
