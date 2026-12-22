# PC Health Assistant (PC Sağlık Asistanı)

**[Türkçe](README.md)**

A light Windows 10/11 system tray app that helps you use your computer efficiently and healthily.
**All data stays on your computer; nothing is sent to the internet.**

## What it does

- **Sleep when done:** pick an AI task, render, download or folder. The computer stays awake while the job runs, then the app warns you and
  puts it to sleep.
- **System health:** live CPU, memory, disk, GPU and temperatures, 24-hour and 7-day charts, plain "Why?" explanations and a Health Score.
- **Break reminders:** 20-20-20 eye breaks, posture, movement and water. Detects real breaks and stays quiet in full screen and meetings.
- **Usage reports:** time per app and category, daily goals and limits, weekly summary. Window titles are never recorded.
- **Safe auto shutdown:** warns first, can be canceled with one click and never force-closes open work. Off by default, starts in test mode.
- **Maintenance tips:** what, why, how and risk for each suggestion. Nothing is deleted without your approval.

The interface is available in English, Türkçe, 简体中文, हिन्दी, Español, العربية, Français, Português (Brasil), Русский, Deutsch and 日本語.
It follows your Windows language; change it in **Settings → General → Language**. The translations have not been reviewed by native
speakers yet: corrections to `src/PcSaglik.Core/Localization/Strings/<code>.json` are welcome.

## Download

Get the installer or the portable exe from **Releases**. Requires Windows 10 (version 2004 or later) or Windows 11, 64-bit; no .NET
installation needed. The files are not code-signed, so SmartScreen may warn: **More info → Run anyway**.

## Build

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/PcSaglik.App            # run
dotnet test --project tests/PcSaglik.Core.Tests  # tests
.\build.ps1                                      # tests + publish + installer (Inno Setup 6)
```

The code comments and the detailed documentation are in Turkish: [README.md](README.md).

License: [MIT](LICENSE) · Third-party components: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
