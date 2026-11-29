# Duet relay

Stateless WebSocket relay for Duet Away mode. It pairs one `phone` socket and one `pc` socket at `/v1/room/<64-hex>?role=<phone|pc>`, sends `{"ready":true}` to both once connected, and forwards binary frames unchanged between them without storing state or logging room names or payloads.

## Tests

```powershell
node --test relay\test
```

## Run locally

Listens on `127.0.0.1` only:

```powershell
node relay\local.mjs <port>
```

## Deployment

`wrangler.toml` and `src\worker.js` target Cloudflare Workers with a Durable Object using the WebSocket Hibernation API. Do not deploy the relay without the owner's approval.

## Limits

The relay is open: anyone who knows its address can open rooms, though they cannot read anything carried through them because Duet runs end-to-end pinned TLS inside the pipe. On the Cloudflare Workers free plan, a stranger could use up the day's quota; if that happens, the relay stops serving until 00:00 UTC with no charge.
