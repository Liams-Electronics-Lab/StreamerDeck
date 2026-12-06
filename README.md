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
10. Setting Up Host Sleep and Shut Down (SSH)
11. If Something Goes Wrong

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

NOTE: Shut down host and Sleep host use SSH. Key based login must be set up first. See section 10.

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

NOTE: A Windows host needs hibernation off to sleep. Run `powercfg /h off` on it. Sleeping the host also needs SSH key login (see section 10).

### App

Choose what happens at start up and after waking, set **Kiosk mode** to bring the home screen back, adjust button hold times, rumble and idle time.

<img width="1920" height="1080" alt="22-settings-app" src="https://github.com/user-attachments/assets/6a623a7d-b560-4bba-a422-ec273082ae8c" />

### Audio

Choose the output device, turn UI sounds and background music on or off, and set the UI volume.

<img width="1920" height="1080" alt="23-settings-audio-page" src="https://github.com/user-attachments/assets/5328e22c-0157-4d44-81e9-00858178d71a" />

### Appearance

Appearance sets the colours of StreamerDeck, the moving background and the mouse cursor. Changes show at once, so you can watch the screen behind the menu while you choose.

<img width="1920" height="1080" alt="24-settings-appearance-page" src="https://github.com/user-attachments/assets/93ce2211-2e8e-483e-aaab-9a4fbd5b6be4" />

#### Colour schemes

A colour scheme sets the look of the whole program. Pick one on the **Colour scheme** row with left and right.

| Scheme | Look |
|---|---|
| Winter | Violet with a teal glow. This is the default. |
| Autumn | Orange and red on a warm black. |
| Spring | Pink and turquoise. |
| Summer | Fresh green with a little yellow. |
| Custom | Your own colours (see below). |

A scheme colours the moving background, the logo on the start up screen, the selected tile and its glow, the bar that opens over a stream, the connecting screen and the mouse mode pill. Warning buttons stay red, and text stays grey and white in every scheme, so it is always easy to read.

<img width="1956" height="2220" alt="contact-sheet-screenshots" src="https://github.com/user-attachments/assets/8a67f9d7-b281-4bde-bde5-5b74a6e7a972" />

#### Backgrounds

The **Background** row sets what moves behind the menus.

| Background | Look |
|---|---|
| Drift | Soft slanting beams of light with fine dust. This is the default. |
| Silk | Slow, see through ribbons. |
| Aurora | Broad veils of light. |
| Facets | A shimmering mesh of small triangles. |
| Static | A still picture. Use this if the animation is too busy or your HTPC is slow. |

Backgrounds use the colours of the scheme you picked. The animation only runs while the StreamerDeck screen is open. It stops while you stream, so it never slows a game.

#### Custom colours

Choose **Custom** on the Colour scheme row. Three buttons appear below it:

* **Main colour** sets the main glow and the dark tone of the background.
* **Second glow** sets the glow in the opposite corner.
* **Accent** sets the selected tile, labels and the bar.

Press **A** on a button to open the colour picker. The new colour is used when you press **Save**.

<img width="1920" height="1080" alt="25-picker" src="https://github.com/user-attachments/assets/e1dff3d7-96c0-4809-afc4-56d0511696cb" />

| Do this | To |
|---|---|
| Left stick, or click and drag with the mouse | Move over the colour wheel |
| Left and right, or the scroll wheel | Make the colour lighter or darker |
| Up and down | Move between the wheel, the hex code and Save |
| A on the hex code | Type a six digit code with the on screen keyboard |
| A on Save | Keep the colour |
| B | Cancel and leave the colour as it was |

#### Mouse cursor

If you use a mouse, StreamerDeck draws its own arrow over its screens.

* **Mouse cursor** chooses StreamerDeck or System. System uses your normal Windows cursor.
* **Size** is Small, Medium, Large (the default) or Extra large.
* **Cursor colour** follows the scheme: yellow for Winter, turquoise for Autumn, green for Spring and orange for Summer. With Custom you pick it yourself.

With System selected, the size and colour rows are hidden. On the home screen the cursor hides after 3 seconds without mouse movement, or as soon as you use the controller or keyboard, and comes back when you move the mouse.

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

## 10. Setting Up Host Sleep and Shut Down (SSH)

StreamerDeck puts the Gaming PC (Remote Host) to sleep or shuts it down by sending it a command over SSH. This is used by:

* **Sleep the host** (Settings, Streaming), which sleeps the Gaming PC 10 seconds after a stream ends
* **Shut down host** and **Sleep host** in the Power menu of the bar over a stream

Nothing else in StreamerDeck needs SSH. If you do not use these features, skip this section.

SSH has to log in without asking for a password, because StreamerDeck runs it in the background. That means setting up a key once, on both the HTPC (Local) and the Gaming PC (Remote Host).

### Before you start

* The Gaming PC must be on and reachable from the HTPC.
* Use the same name or address in the steps below as the host shows in StreamerDeck (Settings, Host management). StreamerDeck connects to that exact name.
* "As administrator" means right click PowerShell and choose Run as administrator.

### Step 1. Check SSH on the HTPC

Windows 10 and 11 include the SSH client. In PowerShell on the HTPC, type:

```powershell
ssh -V
```

If it says the command is not found, open Settings, Apps, Optional features, choose Add a feature and install OpenSSH Client. Once these features are in use, **Health** shows an SSH client row, which turns red when `ssh.exe` is missing.

### Step 2. Make a key on the HTPC

In PowerShell on the HTPC:

```powershell
ssh-keygen -t ed25519
```

Press Enter at each question, including the two that ask for a passphrase. Leave the passphrase empty, because StreamerDeck cannot type one. This creates two files in `C:\Users\YOU\.ssh\`: `id_ed25519` (private, keep it on this PC) and `id_ed25519.pub` (public, goes to the Gaming PC).

Show the public key so you can copy it:

```powershell
Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub
```

### Step 3. Turn on SSH on the Gaming PC (Windows)

In PowerShell on the Gaming PC, as administrator:

```powershell
Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0
Start-Service sshd
Set-Service -Name sshd -StartupType Automatic
powercfg /h off
```

The last line turns off hibernation. Without it, Windows may hibernate when StreamerDeck asks it to sleep.

### Step 4. Give the Gaming PC your key

Which file gets the key depends on the Windows account you will log in as.

**If the account is an administrator** (most home PCs), in PowerShell as administrator on the Gaming PC. Replace the text in quotes with the whole line you copied in step 2:

```powershell
Add-Content -Path C:\ProgramData\ssh\administrators_authorized_keys -Value "ssh-ed25519 AAAA... you@htpc"
icacls C:\ProgramData\ssh\administrators_authorized_keys /inheritance:r /grant "Administrators:F" /grant "SYSTEM:F"
```

**If the account is a standard user**, in PowerShell as that user:

```powershell
New-Item -ItemType Directory -Force $env:USERPROFILE\.ssh | Out-Null
Add-Content -Path $env:USERPROFILE\.ssh\authorized_keys -Value "ssh-ed25519 AAAA... you@htpc"
```

### Step 5. Log in once by hand from the HTPC

In PowerShell on the HTPC, use the host name or address StreamerDeck uses:

```powershell
ssh GAMINGPC hostname
```

The first time, SSH asks whether to trust the host. Type `yes`. It then prints the Gaming PC's name without asking for a password. If it asks for one, the key is not in the right place (see the table at the end of this section).

NOTE: This step matters. StreamerDeck cannot answer the trust question, so the connection fails until you have accepted it once.

If your user names differ, SSH still logs in with the HTPC's Windows user name. Create the file `C:\Users\YOU\.ssh\config` on the HTPC with these lines, using your own names:

```
Host GAMINGPC
    User gamer
    IdentityFile ~/.ssh/id_ed25519
```

`Host` must match the name in StreamerDeck exactly.

### Step 6. Turn the features on in StreamerDeck

1. Open Settings, then Streaming.
2. Set **Host system** to Windows or Linux. This picks the right commands.
3. Turn on **Sleep the host** if you want the Gaming PC to sleep after each stream.

The Power menu in the bar needs no setting. Start a stream, open the bar and use Sleep host or Shut down host.

Test sleep from the HTPC before you rely on it. This puts the Gaming PC to sleep straight away:

```powershell
ssh GAMINGPC "rundll32.exe powrprof.dll,SetSuspendState 0,1,0"
```

### If the Gaming PC runs Linux

On the Gaming PC, install the SSH server (for example `sudo apt install openssh-server` on Ubuntu). Then on the HTPC, send your key with:

```powershell
type $env:USERPROFILE\.ssh\id_ed25519.pub | ssh USER@GAMINGPC "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
```

Do step 5 and set Host system to Linux. StreamerDeck then runs `systemctl suspend` and `systemctl poweroff`. If Linux asks for a password for these, either allow them without a password for your user, or enter your own command in the **Sleep command** row, for example `ssh GAMINGPC "sudo systemctl suspend"` with a matching sudo rule.

### SSH troubleshooting

| Problem | What to do |
|---|---|
| Health shows SSH client in red | Install OpenSSH Client on the HTPC (step 1). |
| `ssh GAMINGPC hostname` asks for a password | The key is in the wrong place or the file permissions are wrong. For an administrator account, use `administrators_authorized_keys` and run the `icacls` line again. Then restart the service: `Restart-Service sshd`. |
| It works by hand but not from StreamerDeck | You have not accepted the host trust question (step 5), or the name in StreamerDeck differs from the name you typed. Use the same name in both. |
| The Gaming PC hibernates instead of sleeping | Run `powercfg /h off` on it (step 3). |
| The command is refused or times out | Check that the Gaming PC is on, that the `sshd` service is running, and that Windows Firewall allows port 22. |
| Sleep works but Shut down host does not | The account you log in as needs the right to shut the PC down. Try it with an administrator account. |

To use a different command, such as a script on the Gaming PC, type it in the **Sleep command** row. It runs on the HTPC, so start it with `ssh GAMINGPC "..."` if it must run on the Gaming PC.

## 11. If Something Goes Wrong

| Trouble | Remedy |
|---|---|
| Host not found by Auto find | Check that Apollo or Sunshine is running, or use Manual |
| Guide button does nothing | Check **Health**. The ViGEmBus driver may be missing |
| Xbox button opens Windows Game Bar | Check **Health**, then run first run setup |
| No Task Manager on host | Set **Send system keys to the host** to Always or Fullscreen only |
| Host will not sleep or shut down | Check SSH key login (section 10) |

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

---
### Licence

StreamerDeck is GNU GPLv3. It is based on [Stream Machine](https://github.com/JMS1717/stream-machine) by JMS1717 (MIT); the original notice is kept in `LICENSE-MIT.txt`. Third party licences are listed in `NOTICES.txt`.

---
