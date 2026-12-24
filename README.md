# MX Isolink

An Isolink Connect folder for the Logitech MX Creative Keypad on macOS and Windows.

**Requires Isolink desktop 0.26.76 or later.** The plugin uses new desktop permissions. On 0.26.75 and earlier, the keypad can show Access even after pairing.

[Download MX Isolink 0.1.0](https://github.com/orimovo/logitech-isolink/releases/download/v0.1.0/MXIsolink.lplug4) · [Release notes](https://github.com/orimovo/logitech-isolink/releases/tag/v0.1.0)

## Set up

1. Open Isolink on this computer and unlock it. Keep its window in front for the first connection.
2. From the download folder run `logiplugintool install MXIsolink.lplug4`. Approve it in Logi Options+ and assign the **Isolink** folder to one key. No personal profile is included.
3. Open the folder and check the **MX Isolink** prompt in Isolink. Allow the features you want. Only approve a request you just initiated. Desktop app names are self-reported.

If you see **Offline**, make sure the desktop app is running and press **Retry**. For **Access**, check **Settings › Privacy › Connected apps** in Isolink. You can turn permissions off individually or disconnect the plugin.

## Keys

The 0.1.2 build includes these standalone shortcuts in addition to the full Isolink folder. The public 0.1.0 download above contains only the full folder.

- **Recent**, **My devices** and **Quick grab** open individual keypad pages. Exit returns to the calling profile.
- **Add file** and **Clipboard** request a My devices draft without opening the timeline. Isolink must be running and unlocked. Review the draft before saving.
- **Files** and **Photos** open the matching filter in My devices.

Use the two hardware arrows for Home, Recent, My devices and Quick grab. The same views are available from Home. **Back** returns to the previous view and **Exit** closes the folder.

- **Home** shows three recent contacts. Press a portrait to open their chat and show their controls. A floating chat opens when available. Otherwise Isolink opens the conversation in its main window. A blue count shows unread messages and a green dot means reachable.
- **Recent** shows up to eight saved contacts with one-to-one chats. The selected conversation stays fixed if the order changes. Pin and Mute apply immediately.
- **Add file** inside a contact’s controls opens a dedicated drop window alongside the conversation. Drop files or browse, check the recipient and press Send in Isolink. Clipboard and Capture also open drafts for review. Home's standalone Capture starts the system snipping tool instead.
- **My devices** opens your shared timeline. Files, Photos and Notes filter that timeline. Linked shows the computers and phones on your account. Add file, Clipboard and Capture prepare items for you to save to the timeline.
- **Quick grab** shows up to eight recent pictures you sent that are still available locally. Tap a picture to copy it to the computer's clipboard. **Copy last** uses the latest picture across eligible conversations on Home, or just the selected chat on its controls page.

## Access and storage

The folder connects to Isolink on IPv4 loopback port 47231. It asks for `chats` (recent contacts and opening chats), `presence` (reachability), `chatActions` (pin and mute), `compose` (reviewable drafts) and `media` (sent image previews and copy). Features with missing permissions show a lock. The plugin does not request message history or send files in the background.

Pictures are held in memory during the session. The pairing token is stored under the user's local application data in `Orimovo/MXIsolink/connect.token`, separately from the keypad profile. Windows uses per-user DPAPI and file permissions. On macOS only the owner can read and write the file.

## Build and test

Use a .NET 10 SDK, Python 3 and a Logi Plugin Service compatible with LogiPluginApi 6.4.2.3567. From the repository root run

```sh
dotnet tool install LogiPluginTool --tool-path .tools --version 6.5.0.3944
python3 build.py
dotnet run --project tests
```

The build packs and verifies one portable `dist/MXIsolink.lplug4`. Installation is a separate step. The key PNGs are already included. To regenerate them run `dotnet run --file tools/Artwork.cs`.

For interoperability tests, use a Dart SDK on PATH and run `dart pub get` in the updated Isolink checkout's `packages/isolink_connect`. Then run

```sh
dotnet run --project tests -- /path/to/Isolink/packages/isolink_connect
```

This starts a temporary Connect host with fictional contacts and images on a random port. It exercises pairing, desktop commands, permission changes and disconnects. Native windows, the system clipboard and hardware still need a separate smoke test.
