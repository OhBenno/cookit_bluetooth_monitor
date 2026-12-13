# CookIt Bluetooth Monitor

**Windows binary:** grab the latest `CookItMonitor-win-x64.zip` from the [Releases](../../releases) page (push a `v*` tag to publish a new one).


![CookIt Bluetooth Monitor](docs/screenshot.png)

A Windows desktop monitor for **MW2 / iCooker-style Bluetooth cooking
temperature probes** (the "Apple Store style" BLE meat probe).

Built with **C# / WinForms (.NET 10)** on top of the Windows Bluetooth LE
API — no third-party dependencies, published as a single self-contained
`.exe`.

## Features

- **Auto-connect** — remembers the last probe (MW2_*) and reconnects on
  startup; falls back to a short scan for any device named `MW2`
- **Live readouts** — big current temperature, raw ADC, ambient, probe
  body, battery, plus MIN / MAX / AVG / reading count (calibrated against
  the official iCooker app)
- **Live chart** — rolling temperature graph with 5 min / 30 min / 2 h /
  All windows, target line and current-value badge
- **Analog gauge** — colour-zoned dial with target marker
- **Alarm** — arm a target temperature; beeps and flashes the status LED
  when reached
- **°C / °F** toggle throughout
- **CSV logging** — optional per-reading export, one click to the log folder
- **Event log** — connection state, retries and errors, always visible

## Build

```powershell
dotnet publish -c Release -r win-x64 --self-contained `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o bin/single
```

Output: `bin/single/CookItBluetoothMonitor.exe` (self-contained, no runtime
install needed).

## Notes

- The probe allows **one** BLE connection at a time — disconnect the phone
  app before connecting this monitor.
- Saved state lives in `%APPDATA%\MW2Monitor` (last device, crash log).
