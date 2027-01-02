# Contributing to GarageStack

Thank you for your interest in contributing! This document explains how to get involved.

See [ARCHITECTURE.md](../documentation/ARCHITECTURE.md) for how the services (Worker, Api, Mosquitto, Postgres, frontend) fit together before diving into a change that spans more than one of them. [AGENTS.md](../AGENTS.md) is the short version of this page: the rules that are settled and what to run before you open a pull request.

## Getting Started

Don't have a real MG vehicle or SAIC account to test against? See [DEMO.md](../documentation/DEMO.md) -- demo mode runs the full app against realistic fake data with no MG credentials, database, or MQTT broker required, and is the fastest way to get the frontend running locally.

### In a dev container

The quickest setup is the dev container in `.devcontainer/`: .NET 11, Node 26, the pinned pnpm and a PostgreSQL for the backend tests, with nothing to install but Docker.

- **GitHub Codespaces:** on the repository page (or your fork's), **Code > Codespaces > Create codespace**.
- **VS Code on your own machine:** with Docker and the Dev Containers extension, open the folder and pick **Reopen in Container**.

The first start installs the frontend packages and restores the backend. Then **Terminal > Run Task > Demo** runs the app on sample data at port 5173 (sign in with demo / demo), and **Check** runs what CI runs. The same tasks work outside the container too, on any OS. New to dev containers or Codespaces? [DEV_CONTAINER.md](../documentation/DEV_CONTAINER.md) explains how they work, what a codespace costs, and what to do when one will not start.

### On your own machine

To work against the full stack (real or self-provided credentials):

1. Fork the repository and clone it locally.
2. Install prerequisites: .NET 11, Node.js 26 (what CI and the images build with), PNPM, PostgreSQL, Docker (optional). Use the PNPM version in the `packageManager` field of `frontend/package.json`: `pnpm self-update <version>` installs it. Node 25 and later no longer bundle corepack, so `corepack enable` only works after `npm install --global corepack`. PNPM does not switch to it by itself in this repo (see the note in `frontend/pnpm-workspace.yaml`).
3. Copy `.env.example` to `.env` and fill in your values.
4. Run `pnpm install` inside the `frontend/` directory.
5. Run `dotnet restore` from the repository root (the solution spans multiple projects under `src/`).

## Development Workflow

- Create a new branch from `main` for your change: `git checkout -b feature/my-change`.
- Keep changes focused -- one feature or fix per pull request.
- Run what CI runs before opening a PR:
  - Backend, from the repository root: `dotnet test --project src/GarageStack.Tests` and `dotnet format GarageStack.slnx --verify-no-changes`
  - Frontend, inside `frontend/`: `pnpm check`. It runs the linters (with `--fix`), the type check, the format check, the screenshot gallery check and the unit tests. `pnpm test:unit` on its own starts the tests in watch mode.
- The backend tests in `src/GarageStack.Tests/Postgres` run against a real PostgreSQL, for what the in-memory database cannot show (indexes, concurrency tokens, bulk updates, the SQL a query becomes). Without one they are skipped; CI always runs them. To run them, start a server and say where it is:

  ```bash
  docker run -d --name garagestack-test-db -p 5432:5432 -e POSTGRES_PASSWORD=postgres postgres:18-alpine
  GARAGESTACK_TEST_POSTGRES="Host=localhost;Username=postgres;Password=postgres" dotnet test --project src/GarageStack.Tests
  ```

  Each test gets a database of its own, copied from one the migrations build at the start of the run, and drops it afterwards.
- Trips exist twice: in the database (`TripRepository`) and in demo mode (`DemoTripRepository`). `TripRepositoryContractTests` takes the same steps on both and requires the same trip log, map, statistics and export from each. A change to what a trip can do needs a step there, and a new method on `ITripRepository` fails that suite until it has one or is listed as exempt with the reason the demo may differ. Logic both sides need, such as what a joined trip holds, goes in a Core helper (`TripJoin`, `TripEdit`) rather than into either repository.
- An endpoint describes itself for the API reference: a summary, what it answers (`.Produces<T>()`, `.ProducesProblem(...)`) and a described tag. Tests hold every endpoint to that, and keep [`documentation/openapi.json`](../documentation/openapi.json) up to date: when the API changes, the test run rewrites it, and the new copy goes in the same commit. See [API.md](../documentation/API.md#changing-the-api).
- Coverage, which CI reports on every run and holds to a floor: per assembly in `.github/workflows/ci.yml` for the backend, in `frontend/vitest.config.ts` for the frontend. Raise a floor as coverage grows.
  - Backend: add `--coverage --coverage-output-format cobertura --coverage-settings src/GarageStack.Tests/coverage.settings.xml` to the test command; the report lands in `TestResults/`.
  - Frontend: `pnpm test:coverage`, with an HTML report in `frontend/coverage/`.
- Touching the frontend, nginx config or the Content-Security-Policy? Run the browser smoke tests too. They drive the production bundle behind the production nginx config, which is the only place the policy applies:

  ```bash
  cp .env.demo.example .env.demo
  docker compose --env-file .env.demo -f docker-compose.demo.yml up -d --build   # repository root
  cd frontend && pnpm exec playwright install chromium && pnpm test:e2e
  docker compose --env-file .env.demo -f docker-compose.demo.yml down             # when you are done
  ```

- To fix what the checks find:
  - Backend: `dotnet build` (analyzers run as part of the build, warnings are errors) and `dotnet format GarageStack.slnx`
  - Frontend: `pnpm lint` (oxlint, ESLint and Stylelint, each with `--fix`) and `pnpm format`
- A few rules hold everywhere, and CI checks most of them. The full list is in [AGENTS.md](../AGENTS.md#rules-that-are-settled):
  - No em dashes, in code, comments, documentation or translations. Use a comma, colon, semicolon or full stop.
  - Every text a user sees goes through vue-i18n, and a new key goes into every language in `frontend/src/locales/`, in the file of its feature (`en/dashboard.json`, `nl/dashboard.json`, ...).
  - A new field or feature gets demo data in `src/GarageStack.Data/Demo/`, or nobody without a car ever sees it.
  - Test data never holds a real VIN or licence plate. Use synthetic ones such as `FAKEVN00000000001`.
- Changed an EF Core entity? Add a migration from the repository root (no Api configuration needed). `dotnet tool restore` installs the pinned `dotnet-ef` first:
  `dotnet ef migrations add <Name> --project src/GarageStack.Data --startup-project src/GarageStack.Data`

## Adding a language

GarageStack ships in English, Dutch, Spanish, French, Brazilian Portuguese (`pt`) and European Portuguese (`pt-PT`). A new language touches these places (use its code, here `de`):

- **Interface:** copy the folder `frontend/src/locales/en` to `de` and translate the values in its files; keys and `{placeholders}` stay as they are. English is the fallback for any key a language lacks.
- **Language list:** add `'de'` to the `Locale` type in `frontend/src/stores/settingsShared.ts` (and to its browser-language guess just below it), a loader to `loadMessages` in `frontend/src/i18n.ts` (each language is a chunk fetched when first chosen), and its number and date locale in `frontend/src/utils/format.ts`.
- **Language setting:** add the language to the choice in Settings > General > Language (`frontend/src/components/settings/SettingsModal.vue`).
- **Notifications:** copy `src/GarageStack.Worker/Resources/NotificationStrings.resx` to `NotificationStrings.de.resx`. `NOTIFICATION_LANGUAGE=de` then picks it; document the value in `documentation/CONFIGURATION.md`, `.env.example` and `unraid/garagestack.xml`.
- **Homepage widget and API:** copy `src/GarageStack.Api/Resources/WidgetStrings.resx` to `WidgetStrings.de.resx`, and add the culture to `SupportedCultures` and `SupportedUICultures` in `src/GarageStack.Api/Program.cs`.
- **Place names:** add the code to `GeocodeDefaults.SupportedLanguages` in `src/GarageStack.Core/Configuration` so addresses come back in that language.

Every language in `frontend/src/locales/` holds the same keys, and `pnpm type-check` fails when one lacks a key that English has. Keep that true for the new one.

### Where a text goes

Each language is a folder with one file per feature, so two pull requests that add texts to different features do not conflict. A key is the file's name and the path inside it: `t('dashboard.title')` is `title` in `dashboard.json`. For a new feature, add its file to every language and run `node scripts/locales.mjs index` in `frontend/`, which writes the `index.ts` that puts a language together.

### A branch from before the split

Up to v0.46.0 each language was a single file (`frontend/src/locales/en.json`). A branch that changed those conflicts when you merge `main` into it: git says they were deleted on `main` and modified by you. Leave your versions where they are, and carry your texts over from inside `frontend/`:

```bash
git merge main                      # stops on the locale files
node scripts/locales.mjs adopt      # puts your changes in the split files and removes the old ones
git add -A src/locales && git commit
```

## Adding a theme

A theme is one JSON file, and makes a good first pull request. Copy [`frontend/src/themes/racing-green.json`](../frontend/src/themes/racing-green.json) to a name of your own:

```json
{
  "id": "racing-green",
  "name": "Racing Green",
  "author": "Your name",
  "base": "dark",
  "tokens": {
    "--color-bg": "#0b1711",
    "--color-surface": "#13241b",
    "--color-primary": "#c9a227"
  }
}
```

- `id` is the file's name: lower-case letters, digits and dashes. It is saved in people's settings, so it never changes afterwards.
- `name` is what the settings show, the same in every language.
- `base` is `dark` or `light`: what your theme leaves out comes from there, and the maps follow it.
- `tokens` are the colours you change, as `#rrggbb`. The [style guide](../documentation/STYLE_GUIDE.md#themes) says what each one colours.
- `effect` is optional: `"fireworks"` puts the New Year theme's night sky and fireworks behind the page, in your colours.

It shows up under **Settings > General > Theme** at once; run demo mode to look around in it. `pnpm check` tests every theme: that its tokens exist, that text reads at 4.5:1 or better on what it lies on, and that lines in a chart stand out at 3:1. When it fails, it names the two colours and their contrast.

Look at least at the dashboard, a trip with its charts, the statistics and an open dialog, on a phone's width too, and put a screenshot in the pull request.

## Adding a dashboard card

A card is a component and an entry in a list. [`FavouriteRoutesCard.vue`](../frontend/src/components/FavouriteRoutesCard.vue) is a good one to copy.

1. **The component**, in `frontend/src/components/`. It takes no props: it reads the car from `useVehicleStore()` and anything else from a store of its own. Build it on `StatusCard`, which brings the icon, the coloured edge, the tooltip and the tap. Units go through `useUnits()`, dates and numbers through `utils/format.ts`.
2. **The entry** in [`cards/registry.ts`](../frontend/src/cards/registry.ts): an `id`, which is saved in people's layouts and so never changes afterwards, and an `icon`. Leave out `defaultVisible` to show the card on every car, or give it `() => false` when most people would not miss it. `hasData` hides it on a car that reports nothing for it.
3. **The component's line** in [`cards/components.ts`](../frontend/src/cards/components.ts), under the same `id`.
4. **Its name** under `cards` in `frontend/src/locales/en/settings.json`, for the list that shows and hides cards, and its other texts in the file of its feature. Then the other languages: see [Where a text goes](#where-a-text-goes).
5. **Demo data** in `src/GarageStack.Data/Demo/`, so the card shows without a car.
6. **A test** in `frontend/src/components/__tests__/`: what it shows with data, and without.
7. **A screenshot**, when the card adds something to see: see [Adding a shot](../documentation/screenshots/README.md#adding-a-shot).

Look at it in demo mode at 320 px wide as well as on a desktop, and in edit mode, where cards are moved and hidden.

A new reading from the car itself passes through the backend first: see [Adding a telemetry field](../documentation/ARCHITECTURE.md#adding-a-telemetry-field).

## Adding a data source

A data source is something outside the car: a forecast, a registry, a price. The weather forecast is the example to follow. It has every part below and little else.

GarageStack is self-hosted, and what leaves the network is the operator's choice. So a source is **off until switched on**, sends as little as it can, and the app works the same without it.

| Part | Weather's | What it does |
| --- | --- | --- |
| Options | [`WeatherOptions`](../src/GarageStack.Core/Configuration/WeatherOptions.cs) | Whether it is on, and its address. A self-hosted instance can take the public one's place |
| Interface | [`IWeatherClient`](../src/GarageStack.Core/Interfaces/IWeatherClient.cs) | What the rest of the app asks for, in the app's own words. It answers `null` when the source is off or down, and never throws for that |
| Client | [`OpenMeteoApiClient`](../src/GarageStack.Data/Services/OpenMeteoApiClient.cs) | The only place that knows the service's API. It caches, rounds a position before sending it, and has a timeout |
| Demo stand-in | [`DemoWeatherClient`](../src/GarageStack.Data/Demo/DemoWeatherClient.cs) | Made-up answers, so the feature shows in demo mode and nothing is sent |
| Registration | `AddGarageStackWeather` in [`ServiceCollectionExtensions`](../src/GarageStack.Data/Extensions/ServiceCollectionExtensions.cs) | One method for the options and the client. The stand-in goes in `AddDemoServices` |
| Endpoint | [`WeatherEndpoints`](../src/GarageStack.Api/Endpoints/WeatherEndpoints.cs) | What the browser reads. The browser never calls the service itself |
| Switch for the browser | [`FeatureEndpoints`](../src/GarageStack.Api/Endpoints/FeatureEndpoints.cs) | Lets the app leave out what this deployment does not offer. The diagnostics list it as well |

Then the places an operator reads:

- **The variable**: a line in `EnvironmentAliases.cs`, and the same name in `.env.example`, `docker-compose.yml`, `unraid/garagestack.xml` and `documentation/CONFIGURATION.md`. A test fails while the last one misses it.
- **Privacy**: a row under "What leaves your network" in [`PRIVACY_AND_SECURITY.md`](../documentation/PRIVACY_AND_SECURITY.md), saying exactly what is sent and how to switch it off.
- **Tests** for the client against saved answers, never the real service, and for what happens when it is down.

Check the service's terms first: that they allow this use without a key per user, and what they ask in credit. For something only one country has, open an issue before you start.

## The website

The project's website, [joszz.github.io/GarageStack](https://joszz.github.io/GarageStack/), is a few static pages in `site/` (home, features, screenshots, install, support and brand), and a docs page for every guide: plain HTML, plain CSS on the app's colour tokens, a small script that adds a Copy button to each code block, and a screenshot viewer (PhotoSwipe, from the frontend's packages so Dependabot keeps it current) that opens the pictures on the screenshots and features pages full size, with zoom, swiping, captions and a link to each picture. `site/assemble.sh` builds it into `_site/`: it puts the shared parts from `site/partials/` (the `<head>` lines, the top bar and the footer) into each page where it says `<!-- include header features -->`, the second word marking that page's link as the current one, and adds the screenshots from `documentation/screenshots/` and the logo and icons from `frontend/public/` and PhotoSwipe from `frontend/node_modules/`, so a retaken screenshot shows up on the site with the next deploy. The **Website** workflow (`.github/workflows/pages.yml`) runs it and publishes to GitHub Pages on every push to `main` that touches those files.

The docs pages are the Markdown guides themselves, so a guide is written once and reads both on GitHub and on the website. `site/assemble.sh` runs `frontend/scripts/site-guides.mjs`, which takes every guide in the tables of [`documentation/README.md`](../documentation/README.md) and puts it in the page of `site/templates/guide.html`; the headings and rows of those tables are the side menu. It also writes the text of the guides to `docs/search-index.js`, which the search box (`site/assets/search.js`) looks through in the browser. A guide that is not in the index, a link to a file or heading that does not exist, or a placeholder such as `<your-host>` outside backticks fails the build, and CI builds the website on every pull request. Between guides, and from the pages in `site/` to a guide (`docs/map.html#speed-limits`), link as usual: both are checked.

A new page beside the guides is a copy of one of the others with its own `<title>`, description, canonical and Open Graph lines, and a link in `site/partials/header.html` and `footer.html`.

To preview a change, with the frontend's packages installed (`pnpm install` in `frontend/`):

```bash
bash site/assemble.sh
cd _site && python -m http.server 8000   # then open http://localhost:8000
```

The icons are a sprite of Font Awesome Free icons in `site/assets/icons.svg`; a new one is a `<symbol>` with the icon's name as its `id`, taken from the same `@fortawesome` packages the app uses. CI lints the site with the frontend's Stylelint and Prettier settings; to fix what it finds, from `frontend/`:

```bash
pnpm exec stylelint --config stylelint.config.js "../site/**/*.css" --fix
pnpm exec prettier --write --config .prettierrc.json ../site/
```

## Commit Style

Commits follow [Conventional Commits](https://www.conventionalcommits.org/), with a short imperative description after the type: `feat: add trip heatmap filter`, `fix(frontend): round the battery percentage`. The type decides which heading of the release notes a change goes under; see [RELEASING.md](../documentation/RELEASING.md#commit-convention).

## Pull Requests

- Fill in the PR template fully.
- Link any related issues with `Closes #<number>`.
- PRs require at least one approving review before merge.
- A PR with no activity for 60 days gets the `stale` label and a note asking where it stands. It is never closed for it.
- A pull request that changes only the website (`site/`) or Markdown skips the builds, tests and images, and the `edge` images are not rebuilt for it once merged. Lint and the project rules still run, and so do the backend tests when a page in `documentation/` changed, since they read some of those pages.
- A change that needs someone else's car to prove it (charging, battery counters, a model the maintainer does not drive) can get a throwaway preview build: the maintainer adds the `test-build` label and the images are published as `pr-<number>`. A pull request from a fork is built by hand once the maintainer has read it, so a later push waits for a new build. See [PREVIEW_BUILDS.md](../documentation/PREVIEW_BUILDS.md).

## CI on a fork

A fork starts with Actions off; turn them on in its **Actions** tab. CI, CodeQL and the Trivy file scan then run on your pushes and need no setup.

What only makes sense for this repository is skipped on a fork: publishing images, scanning the published images, the dependency snapshot, marking issues stale and labelling pull requests. Those runs show as skipped, not failed.

To publish your own images to `ghcr.io/<your name, lowercase>`, set these under **Settings > Secrets and variables > Actions** in your fork:

- the variable **`PUBLISH_IMAGES`** to `true`. This also turns on the weekly scan of your published images.
- **Settings > Actions > General > Workflow permissions** to **Read and write**, or a secret **`GHCR_PAT`** with `write:packages`.
- optionally the secrets **`DOCKERHUB_USERNAME`** and **`DOCKERHUB_TOKEN`** (a Docker Hub access token), so the builds do not hit Docker Hub's anonymous pull limit. A free account is enough.

## Reporting Issues

Use the issue templates provided in the repository. Include reproduction steps, environment details, and relevant logs.

## License

By contributing you agree that your contributions will be licensed under the same [MIT License](../LICENSE) that covers the project.
