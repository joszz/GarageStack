# The API

The web app does everything through GarageStack's own REST API, and anything else can use the same API: a script, Home Assistant, a dashboard.

- **Using it:** [read-only API tokens](#read-only-api-tokens), [tokens that send commands](#tokens-that-send-commands), [the reference](#the-reference), [signing in](#signing-in) and [answers](#answers)
- **Working on GarageStack:** [changing the API](#changing-the-api)

## Read-only API tokens

A token lets a script, a dashboard or a watch read what the app shows, without signing in.

1. Make one under **Settings > Data & API > API tokens**. It is shown once, so copy it then.
2. Send it with every request:

   ```bash
   curl -H "Authorization: Bearer gs_..." https://garagestack.example.com/api/vehicles
   ```

**It can only read.** A request that would change something, send a command or make another token is refused with `403`. So are the full data export, the logs, the diagnostics and the [webhooks](WEBHOOKS.md), which need a signed-in session.

**It works until you revoke it.** A read-only token does not expire, and nothing that ends a session ends a token: not logging out, not **Sign out other devices**, not changing `AUTH_USERNAME`, and not taking someone out of the group that may sign in. Revoke the tokens first, in the same list, which also shows when each was last used. For someone who can no longer sign in, see [Removing another account's tokens](AUTHENTICATION.md#removing-another-accounts-tokens).

Good to know:

- An account can hold 20 tokens. GarageStack keeps only a hash of each, so a lost one cannot be shown again: revoke it and make a new one.
- Requests count against the same limit as the app, 120 a minute per address (`RATE_LIMIT_GLOBAL_PER_MINUTE`).
- Live updates (`/hubs/telemetry`) do not take a token. Ask the REST endpoints again instead.
- For ready-made uses, see [Home Assistant](HOME_ASSISTANT.md#reading-garagestack-with-an-api-token) and [AI assistants](MCP.md).

## Tokens that send commands

For a button by the door or an automation that starts the climate, a token can send commands as well. This is off until the deployment sets `API_TOKEN_COMMANDS_ENABLED=true` (on in [demo mode](DEMO.md)). Then **Settings > Data & API > API tokens** offers **With commands**, with how long the token works: 30, 90 or 365 days.

```bash
curl -X POST https://garagestack.example.com/api/vehicles/YOUR_VIN/commands/climate \
  -H "Authorization: Bearer gs_..." -H "Content-Type: application/json" -d '{"value": "on"}'
```

The [reference](#the-reference) lists the commands under `POST /api/vehicles/{vin}/commands/{command}`.

| Such a token | |
| --- | --- |
| Can | Read what a read-only token reads, and send commands: lock, climate, seats, charging, find my car, refresh |
| Cannot open the car | Unlocking, the boot and opening the tailgate are refused with `403` and `token.cannotOpen` |
| Cannot do anything else | Settings, schedules, tokens, webhooks, the export and the logs stay closed |
| Ends | By itself, after the time you chose. There is no renewing it: make a new one |
| Is held back | 10 commands a minute per address. The car takes about half a minute for each |

> [!WARNING]
> Whoever has the token can send these commands without signing in. Releasing the charging cable is one of them, and a script that keeps refreshing the car drains its 12V battery. Give every device a token of its own, so you can revoke one without the others.

Each command is in the API's log with the token's name and first characters. Set the variable back to `false` and every such token stops sending at once; it still reads until it ends. An [AI assistant](MCP.md) only reads, whichever token it has.

## The reference

Open `/api/reference/` on the address you use for GarageStack, or follow **API reference** under **Settings > Data & API > API tokens**. It lists every endpoint with what it takes and what it answers, and asks you to sign in first if you have not.

A deployment serves the page once `API_REFERENCE_ENABLED=true` is set; [demo mode](DEMO.md) and development serve it unless that says `false`. It is off by default because it runs a third-party library, Scalar, on GarageStack's own address with your session, and most installs never need it. Off, `/api/reference/` answers 404 and the settings show no link. The OpenAPI document below is served either way.

*Test Request* on any endpoint sends the request with your own session: nothing to fill in, and it is the real thing. A command goes to the car, a delete deletes. In [demo mode](DEMO.md) it goes to the demo car.

The page is [Scalar](https://scalar.com), served by the API itself. It loads nothing from elsewhere: no fonts or scripts from a CDN, no telemetry, and Scalar's AI and hosted-client features are switched off.

The same description is an OpenAPI 3.1 document:

- `/api/openapi/v1.json` on a running GarageStack, for a signed-in session or an [API token](#read-only-api-tokens). Code generators and other OpenAPI tools take it as it is:

  ```bash
  curl -H "Authorization: Bearer gs_..." https://garagestack.example.com/api/openapi/v1.json -o garagestack-openapi.json
  ```

- [`openapi.json`](openapi.json) in this folder, as of the commit you are looking at. It is the quickest way to learn the API without running anything, for people and coding agents alike.

### Behind your own reverse proxy

The reference page comes with a Content-Security-Policy of its own, built around a new nonce on every request. The nginx in the GarageStack images leaves its own policy off that page for that reason. A proxy in front that adds or replaces a Content-Security-Policy on every response (a Traefik headers middleware, for one) has to leave `/api/reference` alone as well, or the page stays blank.

## Signing in

| Who | How | What it may do |
| --- | --- | --- |
| The browser, and the reference page | The session cookie that signing in sets | Everything |
| A script | `Authorization: Bearer gs_...`, a read-only token from Settings | GET only, and not the export, the logs, the webhooks or the tokens. See [read-only API tokens](#read-only-api-tokens) |
| A script that sends commands | The same header, with a token made for it | Reading as above, and the command endpoint, but not to open the car. See [tokens that send commands](#tokens-that-send-commands) |
| The Homepage widget | `X-Widget-Key: <WIDGET_API_KEY>` | `/api/widget` only. See [`WIDGET.md`](WIDGET.md) |
| A calendar app | `?token=gs_...` in the address of the calendar link from Settings | `/api/calendar/feed.ics` only. See [calendar feed](features/PLANNER.md#calendar-feed) |
| An AI assistant | `Authorization: Bearer gs_...`, a read-only token, to `/api/mcp` | The MCP server's read-only tools, which are not in this reference. See [`MCP.md`](MCP.md) |

The reference marks each endpoint with the ways in it accepts, so an endpoint a token cannot call says so. Every endpoint a token can call also carries a **Read-only token** badge beside its name, the command endpoint **Sends to the car** and **Command token**, and the demo endpoint **Demo only**.

The code examples open on curl, Python, Node.js and PowerShell, with every other language under the same menu. The widget endpoint's menu also holds the **Homepage services.yaml** block from [`WIDGET.md`](WIDGET.md).

## Answers

- Times are UTC, in ISO 8601. Distances are km, speeds km/h, temperatures °C, tyre pressures bar, energy kWh and power kW, whatever units the app is set to show.
- A refusal is a [problem details](https://www.rfc-editor.org/rfc/rfc9457) body with a `code`, such as `trip.changed` or `token.readOnly`. The code stays the same between releases; `detail` says the same in English. The web app translates the code.
- A request from a page on another address than `CORS_ORIGIN` that would change something is refused with `403` and `csrf.originNotAllowed`. A script sends no `Origin` header and is not affected.
- Each address may make 120 requests a minute (`RATE_LIMIT_GLOBAL_PER_MINUTE`), and some endpoints allow fewer. Past that the answer is `429`.
- A command (`POST /api/vehicles/{vin}/commands/{command}`) answers once it is sent. The car's answer arrives later over the SignalR hub at `/hubs/telemetry`, or shows in the next telemetry.

## Changing the API

The document is generated from the endpoints themselves (ASP.NET Core's OpenAPI support), so describing an endpoint is part of writing it:

- **Its group** has `.WithTags("...")`, and a new tag gets a sentence in `ApiReferenceText.Tags` ([`src/GarageStack.Api/Reference/ApiReferenceText.cs`](../src/GarageStack.Api/Reference/ApiReferenceText.cs)). A group that takes `{vin}` uses `.ResolvesVehicle()`, which resolves the vehicle and documents the `404` for an unknown VIN.
- **Every endpoint** has a `.WithSummary("...")`, and says what it answers: `.Produces<T>()` for a body, `.Produces(StatusCodes.Status204NoContent)` (or another status) without one, and `.ProducesProblem(status)` for each refusal it makes through `ApiProblems`. A handler returns `IResult`, so the framework cannot see this for itself.
- **Records** that go in or out carry XML doc comments: a `<summary>` and `<param>`s become the descriptions in the reference.
- **A body read by hand** (a `JsonElement`) is described with an operation transformer on the endpoint, as the command endpoint does with `VehicleCommandRequest`.
- **A badge or a code sample** comes from Scalar's own endpoint extensions (`using Scalar.AspNetCore;`): `.WithBadge(...)` for something a caller should know at a glance, such as an endpoint that sends to the car, and `.CodeSample(...)` for an example that is not a plain HTTP call, such as the Homepage block. Badge texts live in `ApiReferenceText`. `Scalar.AspNetCore.Microsoft` writes them into the document.

What every endpoint shares is added in one place, [`OpenApiSetup`](../src/GarageStack.Api/Reference/OpenApiSetup.cs): which ways in an endpoint accepts and the **Read-only token** badge (both from the token rules in `ApiTokenAuthentication.Refusal`, the same ones the API enforces), and the `401`, `403` and `429` any request can meet.

These tests in `GarageStack.Tests` hold this up:

- `EveryEndpoint_DeclaresWhatItAnswers_AndItsGroupIsDescribed` fails for an endpoint without a summary, without a declared answer, or with a tag that has no description.
- `ApiDocument_BadgesEveryEndpointATokenCanCall_AndWhatSendsToTheCar` holds the **Read-only token** badge to the security each endpoint lists, and `ApiDocument_ShowsTheHomepageBlockWithTheWidgetEndpoint_AsWidgetMdDoes` holds the Homepage block to `WIDGET.md`.
- `ApiDocument_MatchesTheCommittedCopy` compares the document with [`openapi.json`](openapi.json). When they differ, it writes the new document there and fails: look at the change, and commit it with the code that made it. The diff shows a reviewer what the API change looks like from the outside.

The page itself is [`ApiReferencePage`](../src/GarageStack.Api/Reference/ApiReferencePage.cs): where it is served, the sign-in redirect, and its Content-Security-Policy. `frontend/nginx-app.conf` gives `/api/reference` its own location without the app's policy, and `frontend/e2e/api-reference.spec.ts` checks the page in the production image.
