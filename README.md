# CookIt Monitor

**Android app** for MW2 / iCooker-style Bluetooth cooking temperature probes
(the "Apple Store style" BLE meat probe — e.g. the Masterbuilt MW2 probe).

![CookIt Monitor on Pixel](docs/screenshot-android.png)

Native **Kotlin + Jetpack Compose** app: smoky-brown / burnt-orange theme,
live chart with target line, cook-plan presets and a time-to-target estimator.

## Features

- **Live readouts** — big current temperature, raw ADC, battery %, MIN / MAX /
  AVG (calibrated against the official iCooker app: `°C = -0.087976 × raw + 133.465`)
- **Live chart** — rolling temperature graph (5 min / 30 min / 2 h / All) with a
  red dashed "remove at" line at the target
- **Cook plan** — pick the meat (ribs, pork butt, brisket, prime rib, steak,
  chops, chicken, turkey, lamb, fish, potato/veg) and the desired finish;
  each preset arms the alarm and shows the remove-at target
- **Estimator** — live time-to-target from the actual 10-minute ramp rate,
  with stall detection ("Est. – stalled") and a DONE banner at target
- **Alarm** — vibration + high-priority notification when the target is reached
- **Auto-connect** — remembers the last probe (`MW2_*`) and reconnects with
  backoff; one BLE connection at a time, like the probe firmware expects
- **CSV export** — share the full reading log (time, raw, battery, aux, status, °C, °F)
- **°C / °F** toggle throughout

## Build

Requires JDK 17+ and the Android SDK (platform 34, build-tools 34).

```bash
cd android
# local.properties: sdk.dir=/path/to/Android/sdk  (forward slashes!)
./gradlew assembleDebug
# -> app/build/outputs/apk/debug/app-debug.apk
```

## Sideload (no Play Store needed)

1. Enable **Developer options** (Settings → About phone → tap Build number 7×)
2. Enable **USB debugging**, plug in, tap **Allow** on the prompt
3. `adb install -r app-debug.apk`

Or copy the APK to the phone and tap it (allow "install unknown apps").

Permissions on first launch: **nearby devices** (BLE scan) and optionally
notifications (target alarm).

## Protocol notes (reverse-engineered)

- Probe advertises as `MW2_8D4F`-style name on BLE; notify characteristic
  `0000ae02-…` carries 14-byte frames: `0A 34 | u16 raw | u16 aux/100 | u16 batt×25.6 | … | status`
- Battery % = `raw/25.6`, clipped to 0–100
- The probe **stops advertising while on its charging dock** — undock it to connect

## Windows version (legacy)

![CookIt Bluetooth Monitor desktop](docs/screenshot.png)

A WinForms desktop version (`Program.cs`, .NET 10 single-file exe) lives in this
repo for PC use — same protocol, same theme, same cook plan. Build with:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o bin/single
```
