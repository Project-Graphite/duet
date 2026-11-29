# Duet relay

The relay that Duet's Away mode uses when the phone and the PC are not on the same network. Duet
comes with no relay: you run this one yourself and enter its address in Duet for Windows.

It joins one `phone` socket and one `pc` socket at `/v1/room/<64-hex>?role=<phone|pc>`, sends
`{"ready":true}` to both once they are connected, and passes binary frames between them unchanged.
Duet runs its own end-to-end encrypted, pinned connection inside, so the relay cannot read what it
carries. It stores nothing and logs neither room names nor content.

## Run it on Cloudflare

`wrangler.toml` and `src\worker.js` are a Cloudflare Worker with one Durable Object class, which
fits the Workers Free plan. You need a Cloudflare account.

```powershell
cd relay
npx wrangler login
npx wrangler deploy
```

Wrangler prints the address, `https://duet-relay.<your-subdomain>.workers.dev`. In Duet for
Windows open Settings, Away, enter it as `wss://duet-relay.<your-subdomain>.workers.dev`, save, and
switch Away mode on. The phone learns the address the next time it connects to the PC.

## Limits

- The relay is open: anyone who knows its address can open rooms, though they cannot read anything
  carried through them. Keep the address to yourself.
- On the free plan a day's quota covers one person's use, including about two hours of PC screen.
  If the quota runs out, whether from use or from a stranger, the relay stops until 00:00 UTC.
  Nothing is charged.
- Each socket is limited to 64 KiB a frame and 2 MiB in any two seconds. A socket waiting alone
  closes after ten minutes, and an idle pair after 150 seconds.

## Tests

```powershell
node --test relay\test
```

## Run it on this PC

For development. It listens on `127.0.0.1` only:

```powershell
node relay\local.mjs <port>
```
