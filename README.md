# Isolink Logitech Plugin

**Isolink Connect** lets you open chats, find files and send clipboard items from a Logitech MX Creative Keypad on macOS or Windows. Version 0.2.5 requires **Isolink desktop 0.26.79 or later**.

[Download the plugin and profiles](https://github.com/orimovo/logitech-isolink/releases/download/v0.2.5/IsolinkConnect-0.2.5.zip) · [Recommended layout](recommended/SETUP.md)

## Set up

1. Open and unlock Isolink. Unzip the download, run `logiplugintool install IsolinkConnect_0_2_5.lplug4` from that folder and approve the plugin in Logi Options+.
2. Import the matching `Isolink-Recommended-macOS.lp5` or `Isolink-Recommended-Windows.lp5` for Isolink, or assign a single **Isolink** folder to your current profile.
   If upgrading the previous layout, replace **Back** on Home with the **Isolink** folder.
3. Press **Connect** on a live page or open a folder. Approve the **Isolink Connect** request from Orimovo only if you started it. Connected apps report their own names.
4. To send from the keypad, explicitly allow clipboard sending, recent chats and drafts. This lets the paired software confirm a visible draft without a second click. Isolink cannot verify physical button presses. Leave it off to confirm manually in Isolink.

![The four recommended hardware pages](recommended/Isolink-Recommended.png)

## Keys

- **Home** starts with the **Isolink** folder. It shows contact controls and sharing shortcuts without bringing the desktop window forward. Press **Open app** inside the folder to show Isolink. Use the hardware arrows for **Recent**, **My devices** and **Quick grab**. **← Back** returns to the parent menu, closes a folder or returns to Home. Live pages clear after five minutes of inactivity. The physical arrows also work inside folders. Page away and back to resume a contact, filter or draft.
- **Recent** shows chat actions when you select a person. Press the portrait in those controls to fold an open bubble or open a folded or closed one. The keypad returns to the list. **Chat** always opens the conversation. With popups off, Isolink uses the visible app or opens the chat in its own window. A mint outline follows the portrait of each open chat. Photos follow Isolink’s avatar shape and story outline settings. Pin and Mute take effect immediately. Add file opens a separate drop window for that person.
- **My devices** shows the current filter on **Timeline**. Press it to open the timeline in Isolink or its own window if the app is hidden. The keypad switches to All, Photos, Documents, Notes, Videos, Audio, Links and Archives. A checkmark follows the active filter. **Linked** opens the linked devices list in Isolink. Choose **Quick grab** to see pictures in the current chat or timeline.
- **Quick grab** copies a photo you sent in the active chat or My devices. When no chat is active, it shows recently sent photos across chats. With keypad sending enabled, it then opens the destination menu.
- **Clipboard** uses the item already copied. **Capture** asks you to select a region. Choose a frequent contact or open Devices and toggle the destinations. Selected devices must be connected and running the updated app.
- Check the preview before pressing **Send**. Press **Add note** to type a caption, or **Paste again** or **Retake** to replace the item. Cancel discards the draft. If delivery is uncertain, check Isolink before trying again.

Keep Isolink running and unlocked. Its main window can stay hidden while you chat, browse the timeline or prepare a draft. For **Offline**, start Isolink and press Retry. For **Access**, check Settings › Privacy › Connected apps.

## Components and privacy

[End-user licence](EULA.txt) · [Orimovo terms](https://orimovo.co.uk/terms/) · [Isolink privacy policy](https://orimovo.co.uk/privacy/isolink/)

The plugin sends [its layout](src/shortcut-components.json) with the connection. Isolink validates the layout and uses it for send previews, including the controls for attachments, captions and the clipboard. Chats and My devices use Isolink’s regular windows.

Only one text item (64 KiB), image or file (64 MiB) can be staged at once. The clipboard contents and captions stay inside Isolink. A Quick grab picture can also appear on the keypad via its separate media permission. Drafts expire after two minutes.

The pairing token is stored under the user's local application data in `Orimovo/MXIsolink/connect.token`, separately from the keypad profile. Windows uses per-user DPAPI and file permissions. On macOS only the owner can read and write the file.

## Build and test

Use a .NET 10 SDK, Python 3 and a Logi Plugin Service compatible with LogiPluginApi 6.4.2.3567. From the repository root run

```sh
dotnet tool install LogiPluginTool --tool-path .tools --version 6.5.0.3944
python3 build.py
dotnet run --project tests
```

The build packs and verifies `dist/IsolinkConnect_0_2_5.lplug4` and bundles it with both recommended profiles in `dist/IsolinkConnect-0.2.5.zip`. Run `python3 -B -m unittest recommended.test_profile` to check the profiles. Installation is a separate step. The key PNGs are already included. To regenerate them run `dotnet run --file tools/Artwork.cs`.

For interoperability tests, use a Dart SDK on PATH and run `dart pub get` in the updated Isolink checkout's `packages/isolink_connect`. Then run

```sh
dotnet run --project tests -- /path/to/Isolink/packages/isolink_connect
```

This starts a temporary Connect host with fictional contacts and images on a random port. It exercises pairing, desktop commands, permission changes and disconnects. Native windows, the system clipboard and hardware still need a separate smoke test.
