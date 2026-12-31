# Webhooks

A webhook sends every notification to an address of your choice as well, as JSON over HTTP: to Home Assistant, Node-RED, n8n or a script of your own. It works without [push notifications](features/NOTIFICATIONS.md#setting-up-push), and next to them.

- [Adding one](#adding-one)
- [What it receives](#what-it-receives)
- [Types](#types)
- [Checking the signature](#checking-the-signature)
- [Home Assistant](#home-assistant)
- [When it does not arrive](#when-it-does-not-arrive)

## Adding one

1. Go to **Settings > Data & API > Webhooks** and choose **Add webhook**.
2. Fill in a name and the address, and choose every type of notification or only some.
3. Copy the secret that appears. It is shown once. You only need it to [check the signature](#checking-the-signature).
4. Press **Test**. The line under the webhook says whether it arrived.

There can be 10. They belong to the installation: everyone who can sign in sees and changes the same list, and an API token cannot read it.

> [!NOTE]
> An address on your own network is fine, since that is where most receivers are. It does mean that whoever can sign in can make the server send a request to anything it can reach. The answer is not shown, only its status code.

## What it receives

A `POST` with this body:

```json
{
  "id": "5f0c8f5e-3f0b-4b57-9c0e-2f1a3b6f7d10",
  "category": "maintenance-overdue-3",
  "group": "maintenance",
  "title": "Maintenance overdue",
  "body": "Brake fluid was due on 12 December",
  "vin": "FAKEVN00000000001",
  "car": "MG4",
  "time": "2026-12-31T09:00:00+00:00"
}
```

| Field | What it is |
| --- | --- |
| `id` | The event's own id. Another try has the same one, so you can skip what you have already seen |
| `category` | The exact type. Some carry a number or a date of their own |
| `group` | The [type](#types), as the settings list it. Use this one in conditions. `null` for a test, whose category is `test` |
| `title`, `body` | The texts of the notification, in the [notification language](features/NOTIFICATIONS.md#language) |
| `vin`, `car` | The car it is about and its name in the app. `null` when it is about the account |
| `time` | When it was raised, in UTC |

Later versions can add fields. The ones here keep their names.

And these headers:

| Header | What it is |
| --- | --- |
| `X-GarageStack-Event` | The same id as in the body |
| `X-GarageStack-Timestamp` | When this try was sent, in seconds since 1970 |
| `X-GarageStack-Signature` | `sha256=` and the [signature](#checking-the-signature) |

Answer with any 2xx code within ten seconds. What you answer besides that is not read.

## Types

What `group` can be. [Every notification](features/NOTIFICATIONS.md#every-notification) explains when each one is sent.

| About | `group` |
| --- | --- |
| Locks, doors and the car itself | `unlocked-parked`, `auto-locked`, `doors-open-parked`, `windows-open-parked`, `engine-start`, `moved-parked`, `unknown-driver` |
| Tyres, battery and fuel | `low-tyre`, `high-tyre`, `slow-puncture`, `low-ev`, `low-12v`, `low-fuel` |
| Charging | `charging-complete`, `charging-interrupted`, `not-plugged-in`, `charge-for-departure` |
| Weather | `rain-windows-open`, `frost-warning`, `tyre-season` |
| Places and routes | `place-arrival`, `place-departure`, `favourite-route` |
| Climate | `climate-schedule`, `climate-schedule-soon`, `climate-run` |
| Maintenance and registration | `maintenance`, `reminder`, `rdw` |
| The connection to the car | `data-stale`, `gateway-login` |
| Summaries | `weekly-summary`, `monthly-summary` |
| Messages from the MG app | `vehicle-message` |

Which types a phone or computer shows is set per device, and changes nothing here.

## Checking the signature

With the secret you can tell that a message came from your GarageStack, and was not changed on the way or sent again later. The signature is an HMAC-SHA256, in hex, over the timestamp header, a dot and the body exactly as it arrived.

```python
import hashlib, hmac, time

def is_genuine(secret: str, headers, body: bytes) -> bool:
    sent = headers["X-GarageStack-Timestamp"]
    expected = hmac.new(secret.encode(), sent.encode() + b"." + body, hashlib.sha256).hexdigest()
    fresh = abs(time.time() - int(sent)) < 300
    return fresh and hmac.compare_digest("sha256=" + expected, headers["X-GarageStack-Signature"])
```

Lost the secret? Delete the webhook and add it again.

## Home Assistant

Home Assistant takes a webhook in an automation. Its id is part of the address and works as a password, so make it long and random.

```yaml
automation:
  - alias: Car left unlocked
    triggers:
      - trigger: webhook
        webhook_id: garagestack-REPLACE_WITH_SOMETHING_RANDOM
        allowed_methods: [POST]
        local_only: true
    conditions:
      - condition: template
        value_template: "{{ trigger.json.group == 'unlocked-parked' }}"
    actions:
      - action: light.turn_on
        target:
          entity_id: light.hallway
      - action: notify.persistent_notification
        data:
          title: "{{ trigger.json.title }}"
          message: "{{ trigger.json.body }}"
```

The address is then `http://homeassistant.local:8123/api/webhook/garagestack-REPLACE_WITH_SOMETHING_RANDOM`. From inside a container `homeassistant.local` often does not resolve: use the IP address. For the car's own values in Home Assistant, see [`HOME_ASSISTANT.md`](HOME_ASSISTANT.md).

## When it does not arrive

- **"No answer"**: the address could not be reached within ten seconds. Remember that the server sends it, not your browser: `localhost` is the container itself.
- **"Refused, with code 301, 302 or 308"**: redirects are not followed. Enter the address it ends up at, often the `https://` one.
- **"Refused, with code 401, 403 or 404"**: the receiver does not know the address or wants a login. Home Assistant answers 200 to any webhook id, even one it does not know.
- With a certificate you made yourself, the connection fails. Use `http://` inside your own network, or a certificate the server trusts.

A notification that did not arrive is tried again after 5 seconds, 30 seconds and 3 minutes, when the receiver did not answer, was busy or had a problem of its own (408, 429 and 5xx). After that it is given up, and it is still in the app's bell. A receiver that is down never holds up push notifications or other webhooks. What is still waiting when GarageStack restarts is not sent.

The log says which webhook failed and its host, never the whole address. The [diagnostics](TROUBLESHOOTING.md) you attach to an issue leave the host out as well.
