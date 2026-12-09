# Architecture

![Duet architecture: discovery by name on the Wi-Fi, then direct encrypted channels between the phone and the PC](images/architecture.png)

## Discovery

Duet for Windows sends a UDP probe (a `discover` message with the PC's id and name) to the network's broadcast addresses on port 47820, repeated every three seconds while it is looking. Duet for Android answers an `announce` message with its device name, model, manufacturer and a random Duet id. It answers only addresses on private or link-local networks. The PC lists phones by that name, so no static IP is needed. Phones paired with Windows over Bluetooth are announced to as well.

These discovery details are not encrypted. Everything after discovery is.

## Pairing and trust

You pair once by checking that both screens show the same six-digit code. After that every connection uses TLS. The PC accepts only the phone whose certificate it pinned at pairing, and the phone accepts only PCs that prove themselves with a secret token from pairing.

## Routes

A phone is reached by one of three routes: the local network, Bluetooth, or Away mode. Away mode connects the phone straight to the PC over the internet with no relay. It works only while the connection setting is Auto and is switched on only at the PC.

## Channels

- A session connection carries control messages, notifications, messages, calls, photos, clipboard and settings.
- A separate transfer service carries files.
- Streaming channels carry the phone's screen, phone audio, the PC's sound, the phone's camera and the PC's screen. Streams are packetised with a 4 MB packet limit.
- The phone's screen can also be shown by scrcpy over Wi-Fi or USB, using a pinned scrcpy release shipped with the Windows app.

## Settings shared between the apps

A setting both apps show has one owner. On Windows a feature declares it with `PhoneLink.Share` (owned by the PC) or `PhoneLink.SharePhone` (owned by the phone); on Android with `toggle` or `pick`.
