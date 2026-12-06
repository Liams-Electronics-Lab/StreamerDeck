<p align="center">
  <img width="1431" height="799" alt="autumn-splash" src="https://github.com/user-attachments/assets/c9d0ccc9-a4de-4ad4-a126-393f995d397d" />
</p>




# StreamerDeck
Leanback front end for Moonlight game streaming software, fully controller compatible.

<img width="360" height="240" alt="StreamerDeck_hero_2M" src="https://github.com/user-attachments/assets/7285c8f0-968f-468b-9e4e-c0ded980a8a1" />


---

## Contents

1. Welcome
2. What You Need
3. Installing
4. Adding a Host
5. Starting a Stream
6. The Bar
7. Managing Hosts
8. Settings
9. Switching Off
10. If Something Goes Wrong

---

## 1. Welcome

StreamerDeck lets you play the games on your gaming computer from the comfort of your living room, using only a controller.

Two computers are involved:

* **HTPC (Local).** The computer connected to your television. StreamerDeck runs here.
* **Gaming PC (Remote Host).** The computer that runs your games.

## 2. What You Need

**HTPC (Local)**
* Windows 10 version 2004 or later, 64 bit
* An Xbox, PlayStation or generic controller, or a keyboard and mouse
* ViGEmBus driver, installed by Setup, for the Guide button on the bar

**Gaming PC (Remote Host)**
* Apollo or Sunshine game streaming host (StreamerDeck was tested with Apollo v.0.4.6)
* ViGEmBus driver, for controller input in games. Setup does not install it here, so install it yourself (bundled under redist)

Both computers must be on the same local network.

## 3. Installing

1. Run the StreamerDeck Setup program on the HTPC (Local).
2. Accept the licence and choose a folder.
3. Tick **Create a desktop icon** or **Start StreamerDeck with Windows** if you wish. Both are off to begin with.
4. Follow the wizard. Moonlight 6.2.0 and the ViGEmBus driver are installed for you.
5. Restart the computer if asked.

StreamerDeck appears in your Start menu.

NOTE: On first start, StreamerDeck stops the Xbox button from opening the Windows Game Bar.

## 4. Adding a Host

A new installation shows a single **Add host** tile. Select it.

<img width="1920" height="1080" alt="01-home-no-hosts" src="https://github.com/user-attachments/assets/39820a95-bef1-466a-b1de-8fab28a786f6" />

Choose **Auto find** to search your network, or **Manual** to type the address.

<img width="1920" height="1080" alt="02-add-host" src="https://github.com/user-attachments/assets/37a7cbe0-5189-479c-9b5b-0fa2721206e1" />

<img width="1920" height="1080" alt="03-add-host-find" src="https://github.com/user-attachments/assets/3726f489-39dc-4843-8e67-d43fddd35998" />

A four digit PIN is shown. On the Gaming PC (Remote Host), open the Apollo or Sunshine web page and enter the PIN on the **PIN** tab.

<img width="1920" height="1080" alt="04-add-host-pair" src="https://github.com/user-attachments/assets/a120e846-ddbc-4495-9f1a-41e4721216aa" />

When pairing succeeds, give the host a name if you wish.

<img width="1920" height="1080" alt="05-add-host-name" src="https://github.com/user-attachments/assets/5a19762e-e115-4dab-9985-3ab5d864b5ed" />

<img width="1920" height="1080" alt="06-add-host-done" src="https://github.com/user-attachments/assets/9ef285e9-d980-4d81-8d02-8fce3d9a7f50" />

## 5. Starting a Stream

Select your host on the home screen.

<img width="1920" height="1080" alt="07-home-hosts" src="https://github.com/user-attachments/assets/44ee0e98-8dd4-4f2e-91e3-b42ceb0e0244" />

Select a game or application.

<img width="1920" height="1080" alt="08-home-apps" src="https://github.com/user-attachments/assets/89b67bd4-3b6c-488e-9cfb-6174723cbc8d" />

The connecting screen appears. Press **B** to cancel.

<img width="1920" height="1080" alt="09-splash" src="https://github.com/user-attachments/assets/8a3e7cfa-8a36-4bfa-a1f7-7cb7dbe8dd13" />

### Basic Controls

| To | Controller | Keyboard |
|---|---|---|
| Move | D pad or left stick | Arrow keys |
| Select | A | Enter |
| Go back | B | Escape or Backspace |
| Open StreamerDeck or the bar | Hold Xbox button, or View and Menu | Shift and Home |

## 6. The Bar

During a stream, hold the **Xbox button**, or hold **View** and **Menu** together. Press **B** to close the bar.

<img width="1920" height="1080" alt="13-bar" src="https://github.com/user-attachments/assets/0eb0c004-0bd6-4598-a3fd-45cad8ebe2a5" />

| Button | What it does |
|---|---|
| Mouse mode | Shows how to use the controller as a mouse |
| On screen keyboard | Types on the Gaming PC (Remote Host) |
| Guide button | Sends the Guide button to the Gaming PC (Remote Host) |
| Stream stats | Shows Moonlight's performance figures |
| Power | Exit stream, Shut down host, Sleep host |

### Mouse Mode

Select **Mouse mode**, then hold **Start** for one second. The left stick moves the pointer, **A** is the left button and **B** is the right button. Hold **Start** again to finish. Hold **Y** and **X** for five seconds to open the keyboard.

NOTE: Moonlight's own setting for mouse control by holding Start must be on.

### Keyboard

Shift, Ctrl and Alt apply to the next key. Caps stays on until pressed again.

<img width="1920" height="1080" alt="14-bar-keyboard" src="https://github.com/user-attachments/assets/e967f706-ab8c-4438-be30-73412a7a0063" />

Hold **A** on the keyboard button and choose **Options** to set size, transparency, Close on Enter, and a quick opening shortcut (hold Y and Back).

<img width="1920" height="1080" alt="16-bar-menu" src="https://github.com/user-attachments/assets/de56d6fe-4c25-455c-8809-00a01f7e0fac" />

<img width="1920" height="1080" alt="15-bar-keyboard-options" src="https://github.com/user-attachments/assets/1b3eceac-39cc-459a-84c3-a7f21da32fc8" />

### Guide and Task Manager

Hold **A** on the Guide button for **Task Manager on host**.

<img width="1920" height="1080" alt="17-bar-guide-menu" src="https://github.com/user-attachments/assets/9ae08829-efbc-43a0-bc7b-899446af1d30" />

### Power

Each choice must be pressed twice. This guards against accidents.

<img width="1920" height="1080" alt="18-bar-power" src="https://github.com/user-attachments/assets/b519339f-da1e-4e63-a0ff-1f963ebe9b7c" />

NOTE: Shut down host and Sleep host use SSH. Key based login must be set up first.

## 7. Managing Hosts

Hold **A** on a host tile to open its menu.

<img width="1920" height="1080" alt="10-host-menu" src="https://github.com/user-attachments/assets/a6cc94d2-d199-43a0-93a1-11bf7ed3248e" />

* **Connect** opens the host.
* **Edit machine** changes the name or address.
* **Pair** pairs again with a PIN.
* **Delete** removes the host after a short countdown.

<img width="1920" height="1080" alt="11-host-edit" src="https://github.com/user-attachments/assets/bba95751-7f8d-4716-b686-8787ac36eadf" />

<img width="1920" height="1080" alt="12-host-delete" src="https://github.com/user-attachments/assets/d6887111-5cdd-4e38-a967-8f5e0816b03d" />

## 8. Settings

Move up from the home screen to reach the tabs, then choose **Settings**.

<img width="1920" height="1080" alt="19-home-tabs" src="https://github.com/user-attachments/assets/8e8615f4-6cad-43c5-833a-664f80251509" />

<img width="1920" height="1080" alt="20-settings" src="https://github.com/user-attachments/assets/0a00cc49-c3c2-46bc-9f37-c9b9113785d6" />

### Streaming

Choose the streaming client, resolution, frame rate, bitrate and video codec. Decide where system keys go, and whether to close the application or sleep the host when a stream ends.

<img width="1920" height="1080" alt="21-settings-stream-end" src="https://github.com/user-attachments/assets/e0538cc7-5d88-4ff3-9db0-93c0039c1fc1" />

NOTE: A Windows host needs hibernation off to sleep. Run `powercfg /h off` on it.

### App

Choose what happens at start up and after waking, set **Kiosk mode** to bring the home screen back, adjust button hold times, rumble and idle time.

<img width="1920" height="1080" alt="22-settings-app" src="https://github.com/user-attachments/assets/6a623a7d-b560-4bba-a422-ec273082ae8c" />

### Audio

Choose the output device, turn UI sounds and background music on or off, and set the UI volume.

<img width="1920" height="1080" alt="23-settings-audio-page" src="https://github.com/user-attachments/assets/5328e22c-0157-4d44-81e9-00858178d71a" />

### Appearance

Choose a background (Drift, Silk, Aurora, Facets or Static), a colour scheme (Winter, Autumn, Spring, Summer or Custom) and the mouse cursor.

<img width="1920" height="1080" alt="24-settings-appearance-page" src="https://github.com/user-attachments/assets/93ce2211-2e8e-483e-aaab-9a4fbd5b6be4" />

<img width="1956" height="2220" alt="contact-sheet-screenshots" src="https://github.com/user-attachments/assets/8a67f9d7-b281-4bde-bde5-5b74a6e7a972" />


With **Custom**, pick your own colours.

<img width="1920" height="1080" alt="25-picker" src="https://github.com/user-attachments/assets/e1dff3d7-96c0-4809-afc4-56d0511696cb" />

### Host Management

Add a host, or manage the ones listed.

<img width="1920" height="1080" alt="26-settings-hosts" src="https://github.com/user-attachments/assets/b8e826ec-ffab-4791-9a36-52a442e38c92" />

### Typing

Text boxes open the on screen keyboard.

<img width="1920" height="1080" alt="27-keyboard" src="https://github.com/user-attachments/assets/f84c5caa-8b3a-4378-b670-e7abd1430ee4" />

### Health and About

**Health** checks that everything is in order. **About** shows the version, credits and licence.

<img width="1920" height="1080" alt="28-health" src="https://github.com/user-attachments/assets/baa2afaf-bfa9-47e3-ac0f-d233a3aead9b" />

<img width="1920" height="1080" alt="29-about" src="https://github.com/user-attachments/assets/f22c16c9-60d8-45d1-9e01-c07c7257cc40" />

## 9. Switching Off

Select the power button above the home screen. Choose **Exit app** or **Shut down this PC**, and press twice.

<img width="1920" height="1080" alt="30-power" src="https://github.com/user-attachments/assets/d48daf52-e43b-46a2-b5fe-a3ae90fd1548" />

## 10. If Something Goes Wrong

| Trouble | Remedy |
|---|---|
| Host not found by Auto find | Check that Apollo or Sunshine is running, or use Manual |
| Guide button does nothing | Check **Health**. The ViGEmBus driver may be missing |
| Xbox button opens Windows Game Bar | Check **Health**, then run first run setup |
| No Task Manager on host | Set **Send system keys to the host** to Always or Fullscreen only |
| Host will not sleep or shut down | Check SSH key login |

To run first run setup again, open Command Prompt in the StreamerDeck folder and type:

```
StreamerDeck.exe first-run
```

To restore the Game Bar setting before removing StreamerDeck, type:

```
StreamerDeck.exe first-run undo
```

## Building from source

### Requirements

* Windows 10 version 2004 (build 19041) or newer, 64 bit
* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
* Windows PowerShell 5.1 or newer

### Get the dependency installers

The portable package bundles two installers that StreamerDeck runs on first start. Put them in a `redist\` folder in the project root:

* `MoonlightSetup-6.2.0.exe`
* `ViGEmBus*.exe` (version 1.22.0) and its licence file

Copy both from the `redist\` folder of the latest release zip, or download Moonlight directly:

```powershell
New-Item -ItemType Directory -Force redist | Out-Null
Invoke-WebRequest https://github.com/moonlight-stream/moonlight-qt/releases/download/v6.2.0/MoonlightSetup-6.2.0.exe -OutFile redist\MoonlightSetup-6.2.0.exe
```

The ViGEmBus installer is on the [ViGEmBus releases page](https://github.com/nefarius/ViGEmBus/releases).

### Build and run

From the project root:

```powershell
dotnet build src -c Release
```

The build output is in `src\StreamerDeck.App\bin\Release\net8.0-windows10.0.19041.0\`. Start `StreamerDeck.exe` from there to try it. Settings and logs are written to a `data\` folder beside the exe.

### Build the portable version

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package.ps1
```

`package.ps1` publishes a self contained, single file win-x64 build (no .NET install needed on the target PC) into `dist\`:

```
dist\
  StreamerDeck.exe
  redist\
    MoonlightSetup-6.2.0.exe
    ViGEmBus*.exe, ViGEmBus_LICENSE.txt
  LICENSE, LICENSE-MIT.txt, NOTICES.txt, README.md
```

The script stops with `missing in redist: ...` if either installer is absent.

On first start StreamerDeck turns off "controller opens Game Bar" for the current user and installs ViGEmBus and Moonlight from `redist\` when they are missing (one Windows prompt). `StreamerDeck.exe first-run undo` reverts the Game Bar change.

### Licence

StreamerDeck is GNU GPLv3. It is based on [Stream Machine](https://github.com/JMS1717/stream-machine) by JMS1717 (MIT); the original notice is kept in `LICENSE-MIT.txt`. Third party licences are listed in `NOTICES.txt`.

---
