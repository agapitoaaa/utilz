# Key Macro

A small Windows app that sends keystrokes to one app you choose, even while you use other apps.
Runs on Windows 10 and 11 with nothing to install.

## Download

**[Download KeyMacro.exe](https://github.com/agapitoaaa/utilz/raw/main/key-macro/download/KeyMacro.exe)**

Windows may warn that the app is unsigned. Click "More info", then "Run anyway".

## Use it

1. Open the app you want to control and click where the keys should go (a text box, the game view).
2. Start `KeyMacro.exe` and choose the app under **Send keys to**.
3. Set up one or more macros. Ticked macros run at the same time.
   - **Spam** presses a key over and over at the interval you set.
   - **Hold** keeps a key down until you stop.
   - **Sequence** presses a list of keys in order, each with its own hold and wait time, then starts again.
4. Press **Start** or the hotkey (F8 unless you change it). The same hotkey stops it from any app.

To set a key, click the key box and press it. Combinations such as Ctrl+Shift+A or W+D work too.
Your macros are saved in `%AppData%\KeyMacro\settings.json`.

## Background or Focused only

- **Background** posts key messages to the chosen window only. Other apps never see them.
  Some games read the keyboard directly and ignore these messages.
- **Focused only** presses real keys, which those games accept. Windows sends real keys to whichever
  app is in front, so this mode pauses when you switch away and resumes when you return.

If the chosen app runs as administrator, run Key Macro as administrator too.
Many online games forbid automated input, so check a game's rules first.

## Build and test

    dotnet build src -c Release
    copy src\bin\Release\net48\KeyMacro.exe download\
    dotnet build tests -c Release
    tests\bin\Release\net48\KeyMacro.Tests.exe

The tests open real windows and press keys, so they need a Windows desktop. Leave the keyboard alone while they run.
