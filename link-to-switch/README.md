# Link to Switch

Links an Android phone to the PC over your own Wi-Fi: notifications, texts, calls, photos, the phone's screen, and the phone as a controller, touchpad, keyboard or microphone. There's no account and no cloud.

| Folder | What's in it |
|---|---|
| `pc/LinkToSwitch/` | the Windows program (C#, .NET 8, Windows Forms) |
| `pc/LinkCore/` | the connection: pairing, encryption, messages |
| `pc/LinkTest/` | a pretend PC, for testing the phone side without Windows |
| `phone/app/` | the Android app (Kotlin, Jetpack Compose) |
| `phone/core/` | the phone's side of the connection |
| `phone/pretend/` | a pretend phone, for testing the PC side without a phone |
| `tools/` | makes the icon, the picture fonts and the page behind the QR code |

The connection uses TLS 1.3, pinned to the PC's key by the QR code. Without a camera, both sides show the same six numbers to compare. The PC listens on port 47811, and on 47812 for the download page while a phone is being added.

## Build it

**PC:** Microsoft's .NET 8 SDK, then `dotnet publish pc/LinkToSwitch -c Release`.

**Phone:** JDK 17 or newer, the Android SDK (platform 36) and Gradle 8.14, then in `phone/`:

```
dotnet build ../pc/LinkTest                 # the tests link up with this pretend PC
gradle :core:test :app:testDebugUnitTest
gradle :app:assembleDebug
```

Android only updates an app with one signed by the same key. An app you build yourself can't be installed over the released one, so remove that first. To sign a release build, set `LTS_KEYSTORE` to your own keystore (key name `link`) and `LTS_KEYPASS` to its password.

The software by others inside both apps is listed in [NOTICES.txt](NOTICES.txt).
