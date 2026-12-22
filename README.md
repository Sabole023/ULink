<p align="center"><img src="docs/hero.jpg" alt="ULink panel in light and dark mode above the Windows taskbar"></p>

<h1 align="center">🎮 ULink</h1>

<p align="center">See your PS5 DualSense battery on the Windows 11 taskbar, with time left, temperature and your other devices one click away.</p>

<p align="center">
  <a href="https://github.com/Sabole023/ULink/actions/workflows/build.yml"><img src="https://github.com/Sabole023/ULink/actions/workflows/build.yml/badge.svg" alt="Build status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0f6dff" alt="MIT license"></a>
</p>

## ✨ Features

| | |
|---|---|
| 🔋 **Live battery** | The percentage glides up and down instead of jumping in 10% steps |
| ⏱️ **Time left** | Hours and minutes, learned from how you actually play |
| ⚡ **Charging while playing** | Time to full, plus how long you would get if you unplugged now |
| 🌡️ **Temperature** | Read from the sensor inside the controller |
| 🎧 **Other devices** | Headphones, watches, mice and anything else that reports a battery to Windows, grouped by Bluetooth, wireless and wired |
| 📌 **Pin one** | Choose which device sits on the taskbar |
| 🏁 **Runs at startup** | On by default, with a switch in Settings |
| 🖥️ **Every display** | Appears on the taskbar of each monitor, with a switch in Settings |
| 🔄 **Updates itself** | New versions install automatically; the refresh button checks right away |
| 🌗 **Light and dark** | Follows your Windows theme |
| 🌐 **Two languages** | English and Vietnamese |

Works with DualSense and DualSense Edge, over USB or Bluetooth. One small `.exe`: nothing to install. It only goes online to check this page for updates.

## 📸 Screenshots

| Light | Dark | Settings |
|:---:|:---:|:---:|
| <img src="docs/light.png" width="270" alt="Main panel, light"> | <img src="docs/dark.png" width="270" alt="Main panel, dark"> | <img src="docs/settings.png" width="270" alt="Settings page"> |

<sub>Shown with sample data.</sub>

## 🚀 Get started

1. Download `ULink.exe` from [Releases](../../releases), or build it yourself (below).
2. Run it and connect your controller.
3. **Click** the percentage to open the panel, **drag** it sideways to move it, **right-click** for the menu.

The file isn't code-signed, so Windows SmartScreen may show a warning. To look around without a controller, run `ULink.exe --demo`.

Keep `ULink.exe` in a permanent folder, because Windows starts it from there. If you move it, open it once and the startup entry is corrected.

ULink checks GitHub for a new release shortly after it starts and every three hours. Downloads are compared with the checksum GitHub publishes before they replace the app. You can turn this off with *Update automatically* in Settings.

## 🛠️ Build

Run `build.bat`. It uses the C# compiler that ships with Windows, so there is nothing to install.

## 💡 Good to know

- **The percentage is an estimate.** The controller only reports 10% steps. ULink corrects itself at every step and shows the margin, from about ±5% at first to ±1% right after a step.
- **Time left gets better with use.** It starts from a typical value and switches to your own numbers after one full step.
- **Temperature needs one setup.** Sony doesn't publish the sensor's unit. Click *Temperature* and enter the room temperature once.
- **"No battery info"** means the device doesn't tell Windows its level. This is common for watches and headsets that only charge over USB.
- **Older games over Bluetooth** may mix up buttons while the battery is being read. Turn off *Read battery over Bluetooth* in Settings, then reconnect the controller.
- **DS4Windows or HidHide** can hide the controller from ULink.

<details>
<summary>🔍 How the estimate works</summary>

The exact level is known at the moment the controller changes step. From there, `src/PadBattery.cs` moves the level using measured rates for four situations: playing or idle, on battery or charging. Each step also has its own learned length, because batteries don't drain evenly. The first three minutes after plugging or unplugging are never used for learning.

The report layout comes from the Linux driver [hid-playstation.c](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) and the [Game Controller Collective Wiki](https://controllers.fandom.com/wiki/Sony_DualSense/Data_Structures). Settings are stored in `%APPDATA%\ULink`.

</details>

## 📄 License

[MIT](LICENSE). ULink is not affiliated with Sony. The controller artwork and logo were drawn for this project.
