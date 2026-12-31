namespace GarageStack.Api.Reference;

/// <summary>
/// The words the API reference shows beside the endpoints: its introduction, and what each group
/// of endpoints (an OpenAPI tag) is for. Markdown, rendered by the reference page.
/// </summary>
internal static class ApiReferenceText
{
    public const string Introduction = """
        GarageStack's own API: everything the web app shows and does, for scripts, Home Assistant and
        anything else you connect.

        ## Signing in

        - **On this page**, *Test Request* sends the request as you, with the session of the browser
          you signed in with. It is the real thing: a command goes to the car, a delete deletes.
        - **From a script**, make a read-only token under *Settings, API tokens* and send it as
          `Authorization: Bearer gs_...`. A token only reads (GET), and never the export, the logs,
          the webhooks or the tokens themselves: every endpoint it can call carries a *Read-only token* badge.
          One made to send commands, where the deployment allows it, may call the endpoint with
          the *Command token* badge too, but never to unlock or open the car.
        - **The Homepage widget** sends the `X-Widget-Key` header (WIDGET_API_KEY) instead.

        ## Answers

        - Times are UTC, in ISO 8601. Distances are km, speeds km/h, temperatures °C, tyre pressures
          bar, energy kWh and power kW, whatever units the web app is set to show.
        - A refusal is a problem details body (RFC 9457) with a `code`, such as `trip.changed`, that
          stays the same between releases; `detail` says it in English.
        - Each address may make 120 requests a minute (RATE_LIMIT_GLOBAL_PER_MINUTE), and some
          endpoints allow fewer. Past that the answer is 429.
        - A command's outcome arrives later, over the SignalR hub at `/hubs/telemetry`, as the car
          answers it. The command endpoint only says it was sent.
        - `GET /api/health` reports the database, the MQTT broker and the Worker, without signing in.
        """;

    /// <summary>
    /// The badges beside an endpoint's name. OpenApiSetup gives every endpoint an API token may call
    /// <see cref="TokenBadge"/>; an endpoint declares the others itself with <c>.WithBadge(...)</c>.
    /// </summary>
    public const string TokenBadge = "Read-only token";

    /// <summary>The endpoint a token made to send commands may call besides.</summary>
    public const string CommandTokenBadge = "Command token";

    /// <inheritdoc cref="TokenBadge"/>
    public const string SendsToCarBadge = "Sends to the car";

    /// <inheritdoc cref="TokenBadge"/>
    public const string DemoOnlyBadge = "Demo only";

    /// <summary>
    /// The block for Homepage's services.yaml, shown with the widget endpoint. documentation/WIDGET.md
    /// shows the same block, and a test holds the two to each other.
    /// </summary>
    public const string HomepageWidgetSample = """
        - GarageStack:
            href: https://YOUR_GARAGESTACK_URL
            description: MG Vehicle Status
            widget:
              type: customapi
              url: https://YOUR_GARAGESTACK_URL/api/widget/YOUR_VIN/status
              headers:
                X-Widget-Key: "YOUR_WIDGET_API_KEY"
              mappings:
                - field: evSocPercent
                  label: Battery
                  format: percent
                - field: isCharging
                  label: Charging
                  format: text
                - field: exteriorTemperature
                  label: Ext. Temp
                  format: float
                  suffix: "°C"
                - field: isLocked
                  label: Locked
                  format: text
        """;

    /// <summary>Every tag an endpoint uses, with what its endpoints are for. A test holds the two to each other.</summary>
    public static readonly IReadOnlyDictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Authentication"] = "Signing in and out, and which sign-in methods this install offers.",
        ["Vehicles"] = "The cars: their latest telemetry, statistics, charge sessions and tyre pressures, their own settings, and the commands sent to them.",
        ["Trips"] = "Trips as recorded, and the trip log: purposes, notes, hiding, joining and editing a route.",
        ["Maintenance"] = "Service items with their intervals and when they are due, and each item's service history.",
        ["Reminders"] = "The driver's own reminders for a car: a day, a note, and how many months later it comes back once done.",
        ["Climate schedules"] = "Climate the Worker switches on at set times on set days.",
        ["Climate runs"] = "Climate kept on longer than the car's own 10 minutes: the Worker starts it again each time a cycle runs out.",
        ["Walk-away locking"] = "Locking a car left unlocked: the Worker locks it once its polls, or the phone moving away from it, say the driver has gone.",
        ["Drivers"] = "The people who drive a car, each known by the phones they carry. A trip one driver's phone travelled in was driven by them; with two drivers' phones on board, the trip log asks who drove.",
        ["Tyre sets"] = "Which tyres are on a car, summer, winter or all-season, for the reminder to swap them when the coming week's weather turns. Saying a set was fitted logs the swap under the maintenance item chosen for it.",
        ["Live trip links"] = "Addresses that show one drive of a car on a map to anyone who has them, and end with the drive. Made and stopped while signed in; the page reads them without signing in, by the token in a header.",
        ["Commute places"] = "Home, work and other places, each other place with a purpose. Trips between home and work are labelled as commutes, and trips to and from other places take their purpose, unless someone chose one.",
        ["Favourite routes"] = "Drives the driver makes again and again, saved by their two ends. Every trip between them is a run of the route, and the runs are compared.",
        ["RDW"] = "The Dutch registration: APK, insurance and recalls. Answers 404 `rdw.disabled` unless RDW_ENABLED is set.",
        ["Dawarich"] = "Phone GPS from Dawarich, merged into trips. Answers 404 `dawarich.disabled` unless Dawarich is configured.",
        ["Phone GPS"] = "Positions the installed app records on a phone in the car while it is open on screen, merged into trips like Dawarich's. Kept 30 days. Needs a signed-in session.",
        ["Map"] = "Charging stations (Open Charge Map), points of interest, addresses and map matching (OpenStreetMap services), all cached.",
        ["Notifications"] = "The alerts the Worker raised, as the bell lists them.",
        ["Push Notifications"] = "Browser push subscriptions (Web Push).",
        ["Settings"] = "The signed-in account's settings, kept per section so they follow it to every device.",
        ["API tokens"] = "Tokens for scripts: read-only, or with commands to the car where API_TOKEN_COMMANDS_ENABLED is on. Made and revoked from a signed-in session only.",
        ["Webhooks"] = "The addresses every notification is sent to, for Home Assistant, Node-RED or a script. One list for the whole installation, managed from a signed-in session only.",
        ["Export"] = "Everything GarageStack keeps, as one zip.",
        ["Logs"] = "The API's and the Worker's log entries, as the log viewer pages through them.",
        ["Updates"] = "Whether a newer GarageStack release is out, and what changed in it. Asked of GitHub once a day, unless UPDATE_CHECK_ENABLED is false.",
        ["Features"] = "Which optional parts this deployment has switched on.",
        ["Weather"] = "The weather forecast for where the car is parked: whether it is fetched (WEATHER_ENABLED), and the coming week's.",
        ["Gateway"] = "Whether the SAIC gateway is signed in to the MG account: when it is not, no car sends data, whatever the car itself is doing.",
        ["Diagnostics"] = "Errors the web app ran into in the browser, for the API's log, and an anonymized zip to attach to a bug report.",
        ["Widget"] = "The car's status in one call, for a Homepage dashboard widget.",
        ["Calendar"] = "A calendar feed (iCalendar) of the APK, maintenance due dates, reminders and climate schedules, opened by the token in its address. The link is made and stopped from a signed-in session.",
        ["Demo"] = "Demo mode only: change the demo car's state, as the Demo Controls panel does.",
    };
}
