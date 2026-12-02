Duet 2.9.0 improves remote desktop and PC sound, adds multi-provider Beacon support, and puts
the full changelog in both apps.

## What's new

- **PC sound** silences the captured Windows output while sound plays on your phone. Duet restores
  your previous mute state when sharing ends and respects manual changes during playback.
- The remote desktop keeps the last picture visible while switching displays. Windows tries an
  alternate capture method sooner if the first one stalls. Android uses low-latency decoding on
  supported devices.
- Opening the phone keyboard keeps the picture in place. Pinch zoom transitions smoothly from
  scrolling, and Fit and Fill animate around the visible center.
- The **Agents** page supports Claude Code, Codex, Antigravity, GitHub Copilot and external agent
  sessions through Beacon. See requests first, sessions grouped by status, task progress, and
  Markdown formatting in plans and messages. Prompt controls follow Beacon's capabilities.
- Read every release in **Settings → About Duet → Changelog** on Android or **Settings → About
  and updates → Changelog** on Windows. The history works offline.

## Upgrading

Duet for Windows checks automatically when updates are enabled. To check immediately, open
**Settings → About and updates → Check now**. Duet offers the signed Android update when your
phone connects locally.

See the [full changelog](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
