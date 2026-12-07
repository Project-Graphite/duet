Duet 2.13.0 cuts how much Wi-Fi data Duet uses for sound and for PC screen.

## Changes

- **Compressed sound over Wi-Fi.** Phone audio on the PC and PC sound on the phone are now sent as
  AAC at 128 kbit/s instead of uncompressed sound. An hour of sound uses about 60 MB instead of
  about 700 MB. Over Away, PC sound stays at 96 kbit/s. If the other device still runs an older
  Duet, the two agree on the old format and keep working.
- **Lighter PC screen defaults.** A new install starts PC screen at **Saver** quality and **30**
  frames a second, about a quarter of the data of Balanced at 60. If you already chose a quality or
  frame rate, Duet keeps it. You can change both on the Screens page or from the PC screen menu.

## Fixes

- Phone audio no longer runs forever when nothing plays. After 5 minutes of silence it stops, and
  the PC says "Nothing played on the phone for 5 minutes."

## How much data Duet uses

Android counts traffic between your phone and PC on your Wi-Fi as Wi-Fi data, even though it never
leaves your home network and does not count toward your internet plan. Only Away goes over the
internet. Video is the largest part: PC screen at High quality and 120 frames a second can reach
about 14 GB an hour, and Saver at 30 about 0.9 GB.

## Upgrading

Update both apps to keep them on the same release. Duet for Windows checks automatically when
updates are enabled. To check immediately, open **Settings → About and updates → Check now**. Duet
offers the signed Android update when your phone connects locally.

See the [full changelog](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).