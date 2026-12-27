# Duet relay

A small server that connects your PC and phone when they are on different networks. You run it, and only people you invite can use it.

Both devices open an outgoing connection to the relay, and the relay passes their bytes along. No port has to be opened on anyone's router. Inside, the phone and PC use the same encrypted, pinned connection as at home, so the relay can't read or change what they send.

## Run it

You need a server with Docker and a domain name that points to it.

```sh
git clone https://github.com/Project-Graphite/duet
cd duet/relay
echo "HOST=duet.example.com" > .env
docker compose up -d
docker compose logs relay
```

The log prints an invite link. Open it on your PC, choose **Open in Duet**, then **Join**. You are now the owner, and your paired phone joins automatically.

`compose.yaml` includes Caddy to obtain the HTTPS certificate automatically. If you already run a reverse proxy, omit the `https` service and forward traffic for the host to port 8080 of `relay` with WebSockets enabled.

## Invite people

In Duet on your PC, open **Settings**, then **Use Duet anywhere**. Under **Invite someone**, enter their name and choose **Create link**. Send the link to that person. It works once, for one day. The same page shows who has joined, their monthly usage, and lets you remove them.

If you lose access to the PC that owns the relay, generate a new owner link on the server. It links your new PC as owner while keeping existing users:

```sh
docker compose exec relay npm run owner-link
```

## Settings

| Variable | Default | Meaning |
| :--- | :--- | :--- |
| `HOST` | required | Public name of the relay, with the port if it isn't 443 |
| `PORT` | `8080` | Port the relay listens on inside its container |
| `DATA` | `/data` | Folder for the database |
| `MONTHLY_GB` | `100` | Data each person can send through the relay per month. `0` means no limit |
| `SPEED_MBPS` | `50` | Highest speed per person. `0` means no limit |
| `PROXIES` | `1` | Reverse proxies in front of the relay that add to `X-Forwarded-For`. Used to limit attempts per address |

## What the relay stores

For each user: the name you assigned, their devices' names and public keys, each device's last-seen time, and monthly byte usage. Invites are stored as hashes. No traffic content or IP addresses are stored.

## How it works

The relay speaks WebSocket at `/duet`, so it works behind any proxy that supports it.

1. Each device has its own P-256 key. The relay sends a random challenge on every connection, and the device signs it together with the relay's name and what it wants to do.
2. The PC keeps one connection open and listens on it.
3. The phone calls its PC. The relay tells the PC, which opens a second connection to answer, and the relay joins the two.
4. A device can only call devices of the same person.

## Develop

Node 22.24 or newer, no packages to install.

```sh
npm test
HOST=127.0.0.1:8080 DATA=. PROXIES=0 npm start
```
