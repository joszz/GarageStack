# HTTPS and reverse proxies

GarageStack serves plain HTTP. That is enough on your own network, except for three things browsers keep for secure pages:

- push notifications,
- installing it as an app,
- opening it without a connection.

Browsers count `http://localhost` as secure, but not `http://192.168.1.100:8080`. To use these on your phone, give GarageStack an `https://` address: put it behind a reverse proxy that handles the certificate (below), or reach it through a VPN that provides certificates. Over plain HTTP, **Settings > Notifications** says why push is not available.

## Setting up a proxy

1. Point the proxy at the web interface: `http://<host>:8080` by default, for Docker Compose and the all-in-one container alike.
2. Let WebSockets through. Live updates use one on `/hubs/`.
3. Set `CORS_ORIGIN` to the new address, for example `CORS_ORIGIN=https://garage.example.com`, and restart.

The session cookie needs nothing: it is marked `Secure` as soon as the browser uses HTTPS (`AUTH_COOKIE_SECURE=auto`, the default).

### Caddy

```caddy
garage.example.com {
    reverse_proxy 192.168.1.100:8080
}
```

### Traefik

File provider. WebSockets need no extra setting.

```yaml
http:
  routers:
    garagestack:
      rule: Host(`garage.example.com`)
      entryPoints: [websecure]
      tls:
        certResolver: letsencrypt
      service: garagestack
  services:
    garagestack:
      loadBalancer:
        servers:
          - url: http://192.168.1.100:8080
```

### Nginx Proxy Manager

Add a Proxy Host for `garage.example.com` that forwards to `http`, `192.168.1.100`, port `8080`. Switch on **Websockets Support**, and request a certificate on the SSL tab.

## Things a proxy can break

### Security headers

**Leave `Content-Security-Policy`, `X-Frame-Options` and `Permissions-Policy` to GarageStack.** A proxy that sets its own, with a Traefik headers middleware for example, replaces GarageStack's rather than adding to them. What goes wrong then:

- the page runs without its script restrictions;
- the [API reference](API.md#behind-your-own-reverse-proxy) stays blank;
- [phone GPS](PHONE_GPS.md#from-the-garagestack-app) never asks for the location, unless your `Permissions-Policy` has `geolocation=(self)`.

Transport headers such as HSTS are fine.

### Slow downloads

The data export and the diagnostics (**Settings > Data & API**) are built whole before the first byte goes out, which can take more than a minute with a long history. GarageStack's own nginx waits up to ten minutes for them. A proxy that gives up sooner answers `504`; nginx and Nginx Proxy Manager wait one minute by default.

Raise the read timeout for `/api/export` and `/api/diagnostics`: `proxy_read_timeout 600s;` in nginx, or in Nginx Proxy Manager's advanced tab.

### Cloudflare

Switch **Rocket Loader** off for this host (**Speed > Optimization**, or a Configuration Rule). It rewrites every script on the page, which GarageStack's policy blocks. Cloudflare's Web Analytics beacon and bot-detection script are blocked too: switch those off for the host if you would rather not see the console reports.

## Behind a sign-in proxy

With Authelia, oauth2-proxy or the like in front of GarageStack, some addresses are opened by something that cannot sign in there. Let these through without it, as far as you use them. Each is protected by a token or key of its own:

| Path | For |
| --- | --- |
| `/api/calendar/feed.ics` | The [calendar feed](features/PLANNER.md#calendar-feed) |
| `/live`, `/api/live`, `/assets/`, `/theme-init.js` and the icons | A [live drive link](features/DASHBOARD.md#live-drive-link) |
| `/api/mcp` | An [AI assistant](MCP.md) |

With GarageStack's own single sign-on (`OIDC_AUTHORITY`) there is nothing to let through.

## Which proxies are trusted

GarageStack tells visitors apart by the address your proxy passes on, so that one visitor's failed sign-ins do not lock out another. By default it believes every proxy with a private address, which needs no setup.

The catch: anything else on your LAN is believed the same way, and could claim to be a new visitor on every sign-in attempt. So with this default, sign-ins are also capped at 30 per 5 minutes per device in front of the frontend container. A household behind one proxy shares that cap.

To close the gap, list each proxy in `ForwardedHeaders__TrustedProxies__0`, `__1` and so on. Then only those are believed, and the extra cap is off.

- The frontend container is one of them.
- When your proxy reaches it over a Docker network, list that network as a range (`172.18.0.0/16`): single addresses change when a container is recreated.

See [Settings without a variable](CONFIGURATION.md#settings-without-a-variable) for where to put them.
