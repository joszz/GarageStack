# AI assistants (MCP)

GarageStack is a [Model Context Protocol](https://modelcontextprotocol.io) server. An AI assistant that speaks MCP can read your car's data through it and answer questions such as:

- "How far did I drive in November, and what was my consumption?"
- "When is the APK due, and is there an open recall?"
- "Is one of the tyres losing air?"
- "Where did I park, and when did I last charge?"
- "List last week's business trips with where they started and ended."
- "How often did I go to the gym this autumn, and how long did I stay?"
- "When does the car warm up tomorrow?"

GarageStack never calls a model itself. You bring the assistant: [Open WebUI](https://openwebui.com) on a model you run at home, Claude Code, or any other MCP client that can send a token.

## What the assistant can read

The server only reads. It offers these tools, and nothing that sends a command, changes a setting or calls a service outside GarageStack:

| Tool | What it answers |
| --- | --- |
| `list_vehicles` | The cars: VIN, your own name for it, model, drivetrain (hev, phev, bev), battery size |
| `get_vehicle_status` | How the car stands now: charge or fuel and range, charging, locks, open doors and windows, climate, temperatures, 12 V battery, tyre pressures, position and where it parked, the APK, recalls, next maintenance and last trip |
| `get_trips` | The saved trips in a period: times, distance, start and end coordinates, the address where the trip log has looked it up, speeds, fuel (plain hybrids), purpose and notes |
| `get_trip_route` | One trip's GPS points with their times and speeds, thinned to 300 |
| `get_visited_places` | The places the car went to in a period, the most visited first: how often, when last, how long it usually stayed, the address where the trip log has looked it up, and your own name for a saved place |
| `get_place_visits` | Every visit to one of those places: when the car arrived, how long it stayed and how far the trip there was |
| `get_climate_schedules` | The climate schedules you set: their days and times, what they switch on, when each runs next and how its last run went |
| `get_charge_sessions` | The charges in a period: charge level before and after, kWh added, top power, AC or DC, and where |
| `get_period_summary` | A period added up: trips, distance, energy or fuel, consumption per 100 km, charges, kWh charged, climate use |
| `get_daily_stats` | One row per day: distance, energy or fuel, consumption, charge level, the 12 V battery's lowest voltage, outside temperature |
| `get_tyre_health` | 30 days of tyre pressures and which tyre is losing air, by the same rule as the slow-puncture alert |
| `get_maintenance` | The maintenance items with their due status, the services logged with a cost, and the reminders |
| `get_registration` | What the RDW last said about the plate (only with `RDW_ENABLED`) |
| `get_recent_alerts` | The newest notifications GarageStack sent |

Days and times are in the server's time zone (`TZ`), unless the assistant passes another one. With one car the assistant does not need to know the VIN.

### Privacy

The tools return trips with their routes and coordinates, the places the car goes to and when, where it is parked, and the plate. **Whatever the assistant reads goes to the model it uses.** With Open WebUI and a model on your own hardware, nothing leaves your network. With a cloud model (Claude, ChatGPT, Gemini and the like), your car's movements are sent to that company as part of the conversation. Decide which model gets a GarageStack token with that in mind.

## Setting it up

1. Make a token under **Settings > Data & API > API tokens**, named after the assistant (for example *Open WebUI*). The same section shows the MCP server address to copy. It is your GarageStack address followed by `/api/mcp`:

   ```text
   https://garagestack.example.com/api/mcp
   ```

2. Give the address and the token to the assistant, as below. It sends the token as the header `Authorization: Bearer gs_...`.

A token used here is an ordinary read-only API token: the list shows when it was last used, and revoking it cuts the assistant off at once. See [Read-only API tokens](API.md#read-only-api-tokens).

### Open WebUI

Open WebUI supports MCP from version 0.6.31. It calls the tools from its own server, not from your browser, so give it an address that the Open WebUI container can reach: with both on the same host, the host's LAN address and GarageStack's port work (`http://192.168.1.100:8080/api/mcp`) and skip the sign-in proxy.

1. In **Admin Panel > Settings > External Tools**, add a server.
2. Set **Type** to **MCP (Streamable HTTP)**, not OpenAPI.
3. Fill in the address, set authentication to **Bearer**, and paste the token as the key.
4. Save, then switch the GarageStack tools on for the model (in the model's settings, or with the tools button in a chat).

Tool calling works best with the model's function calling set to **Native** (the model's advanced parameters). Small local models do fine with these tools: each answers in compact JSON with the units in the field names, and `get_period_summary` does the adding up, so the model does not have to.

### Claude Code

```bash
claude mcp add --transport http garagestack https://garagestack.example.com/api/mcp \
  --header "Authorization: Bearer gs_..."
```

### Other clients

Any MCP client that connects over Streamable HTTP and can send its own `Authorization` header works. GarageStack does not offer an OAuth sign-in, so clients that only connect with OAuth cannot use it. That includes Home Assistant's *Model Context Protocol Client* integration and the custom connectors on claude.ai. For the car in Home Assistant, use its MQTT discovery or a REST sensor, see [`HOME_ASSISTANT.md`](HOME_ASSISTANT.md).

## Good to know

- **Behind a sign-in proxy** (Authelia, oauth2-proxy and the like), let `/api/mcp` through without it, as for the calendar feed: the assistant cannot sign in there. The token is what protects it.
- **Rate limit.** A model answering one question calls a few tools in a row. The server takes 60 calls a minute from one address, on top of the global limit (`RATE_LIMIT_GLOBAL_PER_MINUTE`, 120 by default).
- **A session does not work here**, only a token: the endpoint is for assistants, not for a browser.
- **A mistake comes back as a tool error that says what to send instead**, such as "pass vin, one of: ..." or "from must be a date as yyyy-MM-dd". Models usually correct themselves from it.
- **Each call writes one line to the API log**: the tool, the token's name, how it ended and how long it took. Never the arguments or the answer.

| Answer | Why |
| --- | --- |
| `401` | No token, a token that was revoked, or a calendar link's token. The endpoint does not take a signed-in session |
| `429` | Too many calls in a minute; wait a little |
| `406` | The request's `Accept` header names `application/json` or `text/event-stream` without the other. MCP clients send both by themselves; a hand-made request sends both or leaves `Accept` out |
