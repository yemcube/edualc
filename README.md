# Edualc: run two Claude accounts at the same time on Windows

Edualc opens a **second Claude desktop app, signed in to a second Claude account**, next to the one you already
use. Work and personal, side by side, with no signing out. The second one gets its own name, icon, taskbar button
and a faint navy header, so you always know which account you're typing into.

It's Claude, backwards. Free, open source, and small enough to read before you run it.

**Page:** [yemcube.tech/edualc](https://yemcube.tech/edualc)

> Unofficial. Edualc is not made by, endorsed by or connected to Anthropic. "Claude" is Anthropic's trademark.

## Install

You need 64-bit Windows and the Claude desktop app from [claude.ai/download](https://claude.ai/download). Open PowerShell and paste:

```powershell
irm https://raw.githubusercontent.com/yemcube/edualc/main/install.ps1 | iex
```

Then:

1. A second Claude window opens. Sign in to your other account there, **with your email** ([why](#google-or-sso-sign-in-opens-the-wrong-claude)).
2. From now on, open it with the **Edualc** shortcut on your desktop or in the Start menu.
3. To keep it on the taskbar, right-click its button and pin it.

The installer builds Edualc on your PC from the two files in [`src/`](src), using the C# compiler that ships with
Windows. There's no ready-made `.exe` to trust, and no admin rights are needed.

## Which Claude installs work?

Both kinds, and Edualc finds yours by itself:

- **Packaged (MSIX)**: what the download from claude.ai installs today.
- **Classic**: what older installs use, in `%LOCALAPPDATA%\AnthropicClaude`.

The packaged one is [tested automatically](.github/workflows/test.yml) on a clean Windows Server 2025 machine with the
real Claude app: opening, reopening, separate taskbar buttons and uninstalling. The classic one is tested on my own
Windows 11 PC. Both were checked with Claude desktop 20.3155.2. Not tested: Windows 10, ARM PCs, and signing in on a
packaged install. If one of those gives you trouble, [tell me](https://github.com/yemcube/edualc/issues).

## What's separate and what's shared

| Separate for each account | Shared by both |
|---|---|
| Sign-in | Claude Code settings, plugins, hooks and your global `CLAUDE.md` (in `%USERPROFILE%\.claude`) |
| Chats, projects and connectors, which belong to the account | The installed Claude app and its updates |
| App settings and local app data | `claude://` links, which open in only one of them |

## How it works

- It starts the Claude you already have with `--user-data-dir`, a standard Chromium option that Electron apps
  understand. A different data folder means a separate sign-in and a separate running app.
- A small helper gives the second window its own taskbar identity (Windows calls it an AppUserModelID), so the two
  stop sharing one taskbar button.
- Newer Claude installs are Windows packages (MSIX), which get a private copy of `AppData`. For those, the second
  account's data goes in `%USERPROFILE%\Edualc`. If Claude moves your PC from the old kind of install to the new one,
  Edualc brings the second account's data along the next time you open it.
- The navy header is a see-through window laid on top. Clicks go straight through it.
- Claude's own files are never changed. The helper makes no network requests and doesn't read your chats.

The helper used about 40 MB of memory on my PC. The second Claude uses as much as any Claude does.

## Questions

### Can I be signed in to two Claude accounts at once?

Yes. Each app keeps its own sign-in, so both stay signed in and run at the same time.

### Am I allowed to have two Claude accounts?

That's between you and Anthropic. Check their current terms and help pages. Edualc only opens a second window for an
account you already have. It doesn't share accounts, and each account keeps its own plan and limits.

### Google or SSO sign-in opens the wrong Claude

After you sign in, your browser hands a `claude://` link back to Windows, and Windows gives it to only one app,
usually your first Claude. Sign in to the second one with your email instead.

### The name, icon or header went back to normal

Open the Edualc shortcut again. It puts all three back. Opening the plain Claude shortcut always opens your first
account.

### Can I run two Claude Code accounts in parallel?

In the desktop app, yes: the Code tab in the second app runs on the account you signed in to there. In the terminal you
don't need Edualc. Claude Code has [a setting for it](https://code.claude.com/docs/en/env-vars):

```powershell
$env:CLAUDE_CONFIG_DIR = "$env:USERPROFILE\.claude-second"; claude
```

### What are the other ways to use a second Claude account?

Switching inside Claude (same email only), logging out and in, a second browser profile, or a second Windows user.
[The page compares them](https://yemcube.tech/edualc#ways).

### Can I run three accounts?

Not with Edualc. It handles one extra account.

### Is there a Mac version?

No, Windows only.

### Will a Claude update break it?

It could. `--user-data-dir` isn't something Anthropic documents for Claude, so it may stop working one day. If it
does, please [open an issue](https://github.com/yemcube/edualc/issues).

### How do I change the header or icon?

The colours and stars are in `Render` in [`src/Header.cs`](src/Header.cs), and the icon is `MakeIcon` in
[`src/Edualc.cs`](src/Edualc.cs). Change them, then run `install.ps1` from your copy.

## Uninstall

```powershell
irm https://raw.githubusercontent.com/yemcube/edualc/main/uninstall.ps1 | iex
```

This keeps the second account's data and prints the folder it's in. Close the second Claude and delete that folder if
you want it gone too.

## License

[Apache 2.0](LICENSE). Made by [Yemcube (@yem.cube)](https://www.instagram.com/yem.cube).
