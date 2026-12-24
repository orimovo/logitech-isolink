# MX Isolink

Use Isolink Connect on a Logitech MX Creative Keypad with macOS or Windows.

**Version 0.2.2 requires Isolink desktop 0.26.77 or later for compact windows, active filters and keypad Send.** Isolink 0.26.76 supports ordinary drafts, recent chats and image copy. An older desktop without direct sending can still open a draft for manual review.

[Download the plugin and profiles](https://github.com/orimovo/logitech-isolink/releases/download/v0.2.2/MXIsolink-0.2.2.zip) · [Recommended layout](recommended/SETUP.md)

## Set up

1. Open and unlock Isolink. From the download folder run `logiplugintool install MXIsolink.lplug4` and approve the plugin in Logi Options+.
2. Import the matching `Isolink-Recommended-macOS.lp5` or `Isolink-Recommended-Windows.lp5` for Isolink, or assign a single **Isolink** folder to your current profile.
3. Press **Connect** on a live page or open a folder. Approve the MX Isolink request only if you started it. Connected apps report their own names.
4. To send from the keypad, explicitly allow clipboard sending, recent chats and drafts. This lets the paired software confirm a visible draft without a second click. Isolink cannot verify physical button presses. Leave it off to confirm manually in Isolink.

![The four recommended hardware pages](recommended/Isolink-Recommended.png)

## Keys

- **Home** has eight shortcuts and **← Back**. Use the hardware arrows for **Recent**, **My devices** and **Quick grab**. Back returns one level, then to Home and the general keypad. Live pages clear after five minutes of inactivity.
- **Recent** shows chat actions when you select a person. Tap their portrait again to open the chat and collapse the controls. A mint outline follows the portrait of each open chat. Photos follow Isolink’s avatar shape and story outline settings. Pin and Mute take effect immediately. Add file opens a separate drop window for that person.
- **My devices** opens the timeline, linked device list and filters. The checkmark follows the active filter. The image keys are recent sent pictures from Quick grab.
- **Quick grab** copies a recent sent picture. With keypad sending enabled, it then opens the destination menu.
- **Clipboard** uses the item already copied. **Capture** asks you to select a region. Choose a frequent contact or open Devices and toggle the destinations. Selected devices must be connected and running the updated app.
- Check the preview before pressing **Send**. Press **Add note** to type a caption, or **Paste again** or **Retake** to replace the item. Cancel discards the draft. If delivery is uncertain, check Isolink before trying again.

Keep Isolink running and unlocked. Its main window can stay hidden. For **Offline**, start Isolink and press Retry. For **Access**, check Settings › Privacy › Connected apps.

## Components and privacy

The plugin sends [its layout](src/shortcut-components.json) with the connection. Version 1 orders the eight filters and the existing controls for chat, timeline, draft and clipboard windows. The desktop validates each layout and supplies content, permissions, native frames and actions. Changes to the supported slot order or spacing take effect in newly opened windows after a plugin update.

Only one text item (64 KiB), image or file (64 MiB) can be staged at once. The clipboard contents and captions stay inside Isolink. A Quick grab picture can also appear on the keypad via its separate media permission. Drafts expire after two minutes.

The pairing token is stored under the user's local application data in `Orimovo/MXIsolink/connect.token`, separately from the keypad profile. Windows uses per-user DPAPI and file permissions. On macOS only the owner can read and write the file.

## Build and test

Use a .NET 10 SDK, Python 3 and a Logi Plugin Service compatible with LogiPluginApi 6.4.2.3567. From the repository root run

```sh
dotnet tool install LogiPluginTool --tool-path .tools --version 6.5.0.3944
python3 build.py
dotnet run --project tests
```

The build packs and verifies `dist/MXIsolink.lplug4` and exports both recommended profiles alongside it. Run `python3 -B -m unittest recommended.test_profile` to check the profiles. Installation is a separate step. The key PNGs are already included. To regenerate them run `dotnet run --file tools/Artwork.cs`.

For interoperability tests, use a Dart SDK on PATH and run `dart pub get` in the updated Isolink checkout's `packages/isolink_connect`. Then run

```sh
dotnet run --project tests -- /path/to/Isolink/packages/isolink_connect
```

This starts a temporary Connect host with fictional contacts and images on a random port. It exercises pairing, desktop commands, permission changes and disconnects. Native windows, the system clipboard and hardware still need a separate smoke test.
